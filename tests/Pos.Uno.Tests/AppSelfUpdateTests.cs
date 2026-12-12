using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using Pos.Uno.Presentation;
using Pos.Uno.Services;

namespace Pos.Uno.Tests;

public sealed class AppSelfUpdateTests : IDisposable
{
    private readonly string _root;

    public AppSelfUpdateTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "pos-self-update-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public void FeedUrl_normalization_and_version_comparison_behave_safely()
    {
        Assert.Equal("https://pos.example.test/releases/latest.json",
            AppSelfUpdateService.NormalizeFeedUrl("https://pos.example.test"));
        Assert.Equal("https://pos.example.test/custom/feed.json",
            AppSelfUpdateService.NormalizeFeedUrl("https://pos.example.test/custom/feed.json"));
        Assert.Equal(string.Empty, AppSelfUpdateService.NormalizeFeedUrl("   "));
        Assert.Throws<InvalidOperationException>(() =>
            AppSelfUpdateService.NormalizeFeedUrl("http://pos.example.test/releases/latest.json"));

        Assert.True(AppSelfUpdateService.IsNewerRelease("1.0.0", 2, "1.0.0", 1));
        Assert.True(AppSelfUpdateService.IsNewerRelease("1.1.0", 1, "1.0.0", 99));
        Assert.False(AppSelfUpdateService.IsNewerRelease("1.0.0", 1, "1.0.0", 1));
        Assert.False(AppSelfUpdateService.IsNewerRelease("0.9.0", 50, "1.0.0", 1));
    }

    [Fact]
    public async Task Check_download_sha256_verification_and_unresolved_payment_guard_work()
    {
        var env = new TestEnv(_root);
        var storage = new PosSecureStorage(env);
        var zipBytes = CreateFakeUpdateZip("Pos.Uno.exe", "binary-v2");
        var sha = Convert.ToHexStringLower(SHA256.HashData(zipBytes));

        var feedJson = JsonSerializer.Serialize(new PortalLatestFeedResponse(
            DateTimeOffset.UtcNow,
            [
                new PortalReleaseItem(
                    "windows", "local", "Máy đơn (Local)", "1.0.0", 5, "Fix thermal printer",
                    DateTimeOffset.UtcNow,
                    "https://pos.example.test/releases/download/windows/local", "setup.exe", 100, new string('0', 64),
                    "https://pos.example.test/releases/download/windows/local?kind=update", "update.zip", zipBytes.Length, sha),
                new PortalReleaseItem(
                    "android", "lan-client", "Máy phụ", "1.0.0", 99, "Android only",
                    DateTimeOffset.UtcNow,
                    "https://pos.example.test/releases/download/android/lan-client", "app.apk", 100, new string('1', 64),
                    "https://pos.example.test/releases/download/android/lan-client", "app.apk", 100, new string('1', 64))
            ]));

        var guard = new FakePaymentGuard { Unresolved = false };
        var launcher = new FakeLauncher();
        var http = new HttpClient(new FakeReleaseHttpHandler(feedJson, zipBytes));
        var service = new AppSelfUpdateService(env, storage, http, guard, launcher);
        await service.SetFeedUrlAsync("https://pos.example.test");

        var check = await service.CheckForUpdateAsync();
        Assert.True(check.HasUpdate);
        Assert.True(check.CanInstallNow);
        Assert.Equal("windows", check.LatestRelease?.Platform);
        Assert.Equal("local", check.LatestRelease?.Role);
        Assert.Equal(5, check.LatestRelease?.Build);

        // Unresolved payment blocks immediate install.
        guard.Unresolved = true;
        var blocked = await service.CheckForUpdateAsync();
        Assert.True(blocked.HasUpdate);
        Assert.False(blocked.CanInstallNow);
        Assert.True(blocked.HasUnresolvedPayments);

        // Download & SHA-256 verification succeeds, and launcher is gated on unresolved payment.
        var downloaded = await service.DownloadUpdateAsync(check.LatestRelease!);
        Assert.Equal(sha, downloaded.Sha256);
        Assert.True(File.Exists(downloaded.FilePath));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.LaunchInstallAsync(downloaded));

        guard.Unresolved = false;
        var launchMessage = await service.LaunchInstallAsync(downloaded);
        Assert.Equal("Launched", launchMessage);
        Assert.Equal(downloaded.FilePath, launcher.LaunchedPath);

        // Tampered checksum fails closed and cleans up .partial.
        var badRelease = check.LatestRelease! with { UpdateSha256 = new string('f', 64) };
        await Assert.ThrowsAsync<InvalidDataException>(() => service.DownloadUpdateAsync(badRelease));
    }

    [Fact]
    public async Task Windows_zip_launcher_stages_files_and_writes_restart_script()
    {
        if (!OperatingSystem.IsWindows()) return;

        var env = new TestEnv(_root);
        var zipBytes = CreateFakeUpdateZip("Pos.Uno.exe", "updated-binary-payload");
        var zipPath = Path.Combine(_root, "update.zip");
        await File.WriteAllBytesAsync(zipPath, zipBytes);

        ProcessStartInfo? capturedStart = null;
        int? exitCode = null;
        var launcher = new DefaultAppUpdatePackageLauncher(
            env,
            code => exitCode = code,
            start =>
            {
                capturedStart = start;
                return true;
            });

        var release = new PortalReleaseItem(
            "windows", "local", "Máy đơn", "1.0.1", 8, "", DateTimeOffset.UtcNow,
            "https://pos.example.test/a", "a.exe", 1, new string('a', 64),
            "https://pos.example.test/u", "u.zip", zipBytes.Length, new string('b', 64));

        var result = await launcher.LaunchInstallAsync(
            new AppUpdateDownloadResult(zipPath, new string('b', 64), zipBytes.Length, release));

        Assert.Contains("khởi động lại", result, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, exitCode);
        Assert.NotNull(capturedStart);
        Assert.Equal("powershell.exe", capturedStart!.FileName);
        Assert.True(File.Exists(Path.Combine(_root, "updates", "staged-1.0.1-8", "Pos.Uno.exe")));
        Assert.True(File.Exists(Path.Combine(_root, "updates", "apply-windows-update.ps1")));
    }

    [Fact]
    public async Task LanClient_role_composition_still_passes_with_self_update_service()
    {
        var services = new ServiceCollection();
        services.AddPosUnoServices(new PosUnoRuntimeOptions(
            DataDirectoryOverride: Path.Combine(_root, "lan-client"),
            AcquireAuthorityLease: false,
            Role: PosAppRole.LanClient));
        await using var provider = services.BuildServiceProvider();
        var selfUpdate = provider.GetRequiredService<IAppSelfUpdateService>();
        Assert.Equal("lan-client", selfUpdate.CurrentRole);
        Assert.NotNull(provider.GetRequiredService<IAppUpdatePackageLauncher>());
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    private static byte[] CreateFakeUpdateZip(string entryName, string content)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry(entryName);
            using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
            writer.Write(content);
        }
        return ms.ToArray();
    }

    private sealed class TestEnv(string dir) : IPosAppEnvironment
    {
        public string AppDataDirectory { get; } = dir;
        public string VersionString => "1.0.0";
        public int BuildNumber => 1;
        public string DeviceName => "test-pc";
        public string PackageName => "com.beansandbills.pos";
    }

    private sealed class FakePaymentGuard : IAppUpdatePaymentGuard
    {
        public bool Unresolved { get; set; }
        public Task<bool> HasUnresolvedPaymentsAsync(CancellationToken cancellationToken = default) => Task.FromResult(Unresolved);
    }

    private sealed class FakeLauncher : IAppUpdatePackageLauncher
    {
        public string? LaunchedPath { get; private set; }
        public Task<string> LaunchInstallAsync(AppUpdateDownloadResult package, CancellationToken cancellationToken = default)
        {
            LaunchedPath = package.FilePath;
            return Task.FromResult("Launched");
        }
    }

    private sealed class FakeReleaseHttpHandler(string feedJson, byte[] packageBytes) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("latest.json", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(feedJson, Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(packageBytes)
            });
        }
    }
}
