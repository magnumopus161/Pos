using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Portal.Web;

namespace Pos.Portal.Web.Tests;

public sealed class PortalReleaseTests
{
    [Fact]
    public void QrCode_generates_valid_svg_and_finder_patterns()
    {
        var matrix = PortalQrCode.Encode("https://pos.example.com/releases/download/android/lan-client");
        var size = matrix.GetLength(0);
        Assert.Equal(size, matrix.GetLength(1));
        Assert.InRange(size, 21, 49);

        // Top-left 7x7 finder pattern outer ring is dark.
        for (var i = 0; i < 7; i++)
        {
            Assert.True(matrix[0, i]);
            Assert.True(matrix[6, i]);
            Assert.True(matrix[i, 0]);
            Assert.True(matrix[i, 6]);
        }

        var svg = PortalQrCode.RenderSvg("https://pos.example.com/releases/download/android/lan-client", "QR test");
        Assert.Contains("<svg", svg, StringComparison.Ordinal);
        Assert.Contains("role=\"img\"", svg, StringComparison.Ordinal);
        Assert.Contains("aria-label=\"QR test\"", svg, StringComparison.Ordinal);
        Assert.Contains("<path d=\"M", svg, StringComparison.Ordinal);

        Assert.Throws<ArgumentException>(() => PortalQrCode.Encode(""));
        Assert.Throws<ArgumentException>(() => PortalQrCode.Encode(new string('a', 250)));
    }

    [Fact]
    public async Task ReleaseStore_saves_prunes_old_files_and_rejects_invalid_inputs()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pos-release-store", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var store = new PortalReleaseStore(new PortalOptions { DataDirectory = dir });

            var exeBytes = "MZ-fake-windows-installer"u8.ToArray();
            var zipBytes = "PK-fake-windows-update-zip"u8.ToArray();
            var apkBytes = "PK-fake-android-apk"u8.ToArray();

            await store.SaveUploadAsync("windows", "local", "1.0.0", 1, "Initial release",
                "setup.exe", new MemoryStream(exeBytes));
            await store.SaveUploadAsync("windows", "local", "1.0.0", 1, "Initial release",
                "update.zip", new MemoryStream(zipBytes));
            await store.SaveUploadAsync("android", "lan-client", "1.0.0", 12, "Android build",
                "app-Signed.apk", new MemoryStream(apkBytes));

            var winExe = await store.ResolveDownloadAsync("windows", "local", "installer");
            var winZip = await store.ResolveDownloadAsync("windows", "local", "update");
            var apk = await store.ResolveDownloadAsync("android", "lan-client");

            Assert.NotNull(winExe);
            Assert.NotNull(winZip);
            Assert.NotNull(apk);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(exeBytes)), winExe!.Sha256);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(zipBytes)), winZip!.Sha256);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(apkBytes)), apk!.Sha256);

            // Uploading build 2 prunes build 1 files from disk.
            var newExeBytes = "MZ-new-installer-v2"u8.ToArray();
            await store.SaveUploadAsync("windows", "local", "1.0.1", 2, "Bug fixes",
                "setup-v2.exe", new MemoryStream(newExeBytes));
            Assert.False(File.Exists(winExe.FilePath));
            Assert.False(File.Exists(winZip.FilePath));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.SaveUploadAsync("macos", "local", "1.0.0", 1, null, "app.dmg", new MemoryStream(exeBytes)));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.SaveUploadAsync("android", "local", "1.0.0", 1, null, "bad.exe", new MemoryStream(exeBytes)));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.SaveUploadAsync("windows", "local", "1.0", 1, null, "setup.exe", new MemoryStream(exeBytes)));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.SaveUploadAsync("windows", "local", "1.0.0", 1, null, "empty.exe", new MemoryStream([])));
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    [Fact]
    public async Task Live_portal_serves_upload_latest_json_direct_download_qr_and_download_page()
    {
        var root = FindRoot();
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var portalDll = Path.Combine(root, "src", "Pos.Portal.Web", "bin", configuration, "net11.0", "Pos.Portal.Web.dll");
        if (!File.Exists(portalDll))
        {
            portalDll = Path.Combine(root, "src", "Pos.Portal.Web", "bin", "Debug", "net11.0", "Pos.Portal.Web.dll");
        }
        Assert.True(File.Exists(portalDll), $"Portal assembly not found at {portalDll}.");

        var dataDir = Path.Combine(Path.GetTempPath(), "pos-portal-release-http", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        var port = FreePort();
        var baseUrl = $"http://127.0.0.1:{port}";

        var psi = new ProcessStartInfo("dotnet", $"\"{portalDll}\"")
        {
            WorkingDirectory = Path.Combine(root, "src", "Pos.Portal.Web"),
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        psi.Environment["ASPNETCORE_URLS"] = baseUrl;
        psi.Environment["POS_PORTAL_DATA_DIR"] = dataDir;
        psi.Environment["POS_PORTAL_ADMIN_TOKEN"] = "super-secret-release-token";
        psi.Environment["POS_PORTAL_PUBLIC_BASE_URL"] = "https://pos.example.test";

        using var process = Process.Start(psi)!;
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(baseUrl),
            Timeout = TimeSpan.FromSeconds(15)
        };
        // Simulate Coolify reverse proxy forwarding HTTPS traffic to port 8080 inside the container.
        client.DefaultRequestHeaders.Add("X-Forwarded-Proto", "https");
        client.DefaultRequestHeaders.Add("X-Forwarded-Host", "pos.example.test");

        try
        {
            await WaitUntilHealthyAsync(client);

            // Empty /download page renders HTTP 200 (not 307 HTTPS redirect loop behind Coolify proxy).
            var emptyDownload = await client.GetAsync("/download");
            Assert.Equal(HttpStatusCode.OK, emptyDownload.StatusCode);
            var emptyHtml = await emptyDownload.Content.ReadAsStringAsync();
            Assert.Contains("Chưa có bản phát hành nào", emptyHtml, StringComparison.Ordinal);

            // Unauthorized upload is rejected.
            using var badForm = CreateUploadForm("windows", "local", "1.0.0", "5", "test", "setup.exe", "MZ-test"u8.ToArray());
            var unauth = await client.PostAsync("/api/releases/upload", badForm);
            Assert.Equal(HttpStatusCode.Unauthorized, unauth.StatusCode);

            // Authorized uploads for Windows (.exe + .zip) and Android (.apk).
            var winExeBytes = Encoding.UTF8.GetBytes("MZ-orkoi-windows-setup-v1.0.0.5");
            var winZipBytes = Encoding.UTF8.GetBytes("PK-orkoi-windows-update-v1.0.0.5");
            var apkBytes = Encoding.UTF8.GetBytes("PK-orkoi-android-apk-v1.0.0.52");

            await UploadAsync(client, "super-secret-release-token", "windows", "local", "1.0.0", "5",
                "Sửa lỗi in bill 80mm", "orkoi-setup.exe", winExeBytes);
            await UploadAsync(client, "super-secret-release-token", "windows", "local", "1.0.0", "5",
                "Sửa lỗi in bill 80mm", "orkoi-update.zip", winZipBytes);
            await UploadAsync(client, "super-secret-release-token", "android", "lan-client", "1.0.0", "52",
                "Thêm cập nhật nhanh APK", "orkoi-client.apk", apkBytes);

            // Verify latest.json feed
            var latestResp = await client.GetAsync("/releases/latest.json");
            Assert.Equal(HttpStatusCode.OK, latestResp.StatusCode);
            using var latestDoc = JsonDocument.Parse(await latestResp.Content.ReadAsStringAsync());
            var releases = latestDoc.RootElement.GetProperty("releases");
            Assert.Equal(2, releases.GetArrayLength());

            // Verify direct downloads + range/sha headers
            var exeDownload = await client.GetAsync("/releases/download/windows/local");
            Assert.Equal(HttpStatusCode.OK, exeDownload.StatusCode);
            Assert.Equal(winExeBytes, await exeDownload.Content.ReadAsByteArrayAsync());
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(winExeBytes)),
                exeDownload.Headers.GetValues("X-Release-Sha256").Single());

            var zipDownload = await client.GetAsync("/releases/download/windows/local?kind=update");
            Assert.Equal(HttpStatusCode.OK, zipDownload.StatusCode);
            Assert.Equal(winZipBytes, await zipDownload.Content.ReadAsByteArrayAsync());

            var apkDownload = await client.GetAsync("/releases/download/android/lan-client");
            Assert.Equal(HttpStatusCode.OK, apkDownload.StatusCode);
            Assert.Equal(apkBytes, await apkDownload.Content.ReadAsByteArrayAsync());

            // Verify QR SVG endpoint
            var qrResp = await client.GetAsync("/releases/qr/android/lan-client.svg");
            Assert.Equal(HttpStatusCode.OK, qrResp.StatusCode);
            Assert.Equal("image/svg+xml", qrResp.Content.Headers.ContentType?.MediaType);
            var qrSvg = await qrResp.Content.ReadAsStringAsync();
            Assert.Contains("<svg", qrSvg, StringComparison.Ordinal);

            // Verify populated /download page shows buttons, versions, notes, and inline QR SVG
            var populatedHtml = await client.GetStringAsync("/download");
            Assert.Contains("Cài đặt Windows (.exe)", populatedHtml, StringComparison.Ordinal);
            Assert.Contains("Tải về &amp; cài đặt (.apk)", populatedHtml, StringComparison.Ordinal);
            Assert.Contains("/releases/download/windows/local", populatedHtml, StringComparison.Ordinal);
            Assert.Contains("/releases/download/android/lan-client", populatedHtml, StringComparison.Ordinal);
            Assert.Contains("Sửa lỗi in bill 80mm", populatedHtml, StringComparison.Ordinal);
            Assert.Contains("portal-qr", populatedHtml, StringComparison.Ordinal);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
            try { Directory.Delete(dataDir, true); } catch { }
        }
    }

    private static async Task UploadAsync(HttpClient client, string token, string platform, string role,
        string version, string build, string notes, string fileName, byte[] payload)
    {
        using var form = CreateUploadForm(platform, role, version, build, notes, fileName, payload);
        using var req = new HttpRequestMessage(HttpMethod.Post, "/api/releases/upload") { Content = form };
        req.Headers.Add("X-Admin-Token", token);
        var response = await client.SendAsync(req);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"Expected upload success, got {response.StatusCode}: {body}");
    }

    private static MultipartFormDataContent CreateUploadForm(string platform, string role, string version,
        string build, string notes, string fileName, byte[] payload)
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(platform), "platform");
        form.Add(new StringContent(role), "role");
        form.Add(new StringContent(version), "version");
        form.Add(new StringContent(build), "build");
        form.Add(new StringContent(notes), "releaseNotes");
        var file = new ByteArrayContent(payload);
        file.Headers.ContentType = MediaTypeHeaderValue.Parse("application/octet-stream");
        form.Add(file, "file", fileName);
        return form;
    }

    private static async Task WaitUntilHealthyAsync(HttpClient client)
    {
        for (var i = 0; i < 40; i++)
        {
            try
            {
                var resp = await client.GetAsync("/health/live");
                if (resp.StatusCode == HttpStatusCode.OK) return;
            }
            catch { }
            await Task.Delay(150);
        }
        throw new TimeoutException("Pos.Portal.Web failed to start in test.");
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx")))
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
