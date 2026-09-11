using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Deque.AxeCore.Playwright;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewCloudSyncTests : WebViewFeatureFixture
{
    private const string SecretName = "POS_CLOUD_INGEST_SECRET";
    private const string Secret = "e2e-cloud-secret-strong";

    [Test]
    public async Task Disabled_or_unreachable_cloud_never_blocks_sale_and_pending_retry_survives_restart()
    {
        await StartWithEnvironment("/settings", new Dictionary<string, string> { [SecretName] = Secret, ["POS_ENABLE_LEGACY_CLOUD_SETTINGS"] = "1" });
        await Expect(Page.GetByText("Dashboard từ xa & cloud sync (legacy/internal)")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-slot='badge']").Filter(new() { HasText = "Đang tắt" })).ToBeVisibleAsync();

        await Navigate("/menu-management");
        await CreateProduct("Cloud offline E2E");
        await Navigate("/settings");
        await ConfigureCloud("http://127.0.0.1:9");
        await Navigate("/");
        await AddToCart(product: "Cloud offline E2E");
        await Button("Hoàn tất").ClickAsync();
        var code = await PayCash();
        Assert.That(code, Does.StartWith("ORD-"));

        await Navigate("/settings");
        await Button("Đồng bộ ngay").ClickAsync();
        await Expect(Page.Locator("[data-slot='badge']").Filter(new() { HasText = "Đang thử lại" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-slot='alert']").Filter(new() { HasText = "Hàng đợi:" })).ToContainTextAsync("Đang chờ thử lại nền.");

        await App.RestartAsync();
        await Login();
        await Navigate("/settings");
        await Expect(Page.Locator("[data-slot='badge']").Filter(new() { HasText = "Đang thử lại" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-slot='alert']").Filter(new() { HasText = "Hàng đợi:" })).ToContainTextAsync("Đang chờ thử lại nền.");
    }

    [Test]
    public async Task Paid_sale_syncs_once_to_authenticated_responsive_dashboard()
    {
        await using var cloud = await CloudServer.StartAsync(Secret);
        await StartWithEnvironment("/settings", new Dictionary<string, string> { [SecretName] = Secret });
        await Navigate("/menu-management");
        await CreateProduct("Cloud latte E2E");
        await Navigate("/settings");
        await ConfigureCloud(cloud.Url);
        await Navigate("/");
        await AddToCart(product: "Cloud latte E2E");
        await Button("Hoàn tất").ClickAsync();
        await PayCash();
        await Navigate("/settings");
        await Button("Đồng bộ ngay").ClickAsync();
        await Expect(Page.Locator("[data-slot='badge']").Filter(new() { HasText = "Đã đồng bộ" })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Hàng đợi: 0", new() { Exact = false })).ToBeVisibleAsync();

        using var unauthenticated = new HttpClient();
        using var rejected = await unauthenticated.PostAsync(cloud.Url + "/api/v1/snapshots", new StringContent("{}"));
        Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        var dashboard = await Page.Context.NewPageAsync();
        var maliciousReturn = Uri.EscapeDataString("/\\evil.example");
        await dashboard.GotoAsync(cloud.Url + "/login?returnUrl=" + maliciousReturn);
        await Expect(dashboard.GetByRole(AriaRole.Heading, new() { Name = "Đăng nhập dashboard" })).ToBeVisibleAsync();
        await dashboard.Locator("#cloud-username").FillAsync("owner-e2e");
        await dashboard.Locator("#cloud-password").FillAsync("Owner-e2e-123!");
        await dashboard.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập" }).ClickAsync();
        await Expect(dashboard).ToHaveURLAsync(new Regex("^" + Regex.Escape(cloud.Url) + "/?$"));
        await Expect(dashboard.GetByRole(AriaRole.Heading, new() { Name = "Tổng quan cửa hàng" })).ToBeVisibleAsync();
        await Expect(dashboard.GetByText("Cloud latte E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(dashboard.GetByText("Đang kết nối", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(dashboard.GetByText("1", new() { Exact = true }).First).ToBeVisibleAsync();
        var evidence = Path.Combine(cloud.RepositoryRoot, "tests", "Pos.E2E.Tests", "TestResults");
        Directory.CreateDirectory(evidence);
        await dashboard.SetViewportSizeAsync(1440, 900);
        var desktop = Path.Combine(evidence, "us12-dashboard-desktop.png");
        await dashboard.ScreenshotAsync(new() { Path = desktop, FullPage = true });
        TestContext.AddTestAttachment(desktop);
        await dashboard.SetViewportSizeAsync(390, 844);
        var mobile = Path.Combine(evidence, "us12-dashboard-mobile.png");
        await dashboard.ScreenshotAsync(new() { Path = mobile, FullPage = true });
        TestContext.AddTestAttachment(mobile);
        var overflows = await dashboard.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth");
#pragma warning disable CS0618
        var axe = await dashboard.RunAxeLegacy();
#pragma warning restore CS0618
        Assert.Multiple(() =>
        {
            Assert.False(overflows, "Remote dashboard must not overflow a 390px viewport.");
            Assert.That(axe.Violations.Select(x => x.Id), Is.Empty, "Remote dashboard must pass axe without suppressions.");
        });
        await dashboard.CloseAsync();
    }

    private async Task ConfigureCloud(string endpoint)
    {
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật đồng bộ cloud" }).ClickAsync(new() { Force = true });
        await Page.Locator("#cloud-endpoint").FillAsync(endpoint);
        await Page.Locator("#cloud-store-id").FillAsync("store-e2e");
        await Page.Locator("#cloud-secret-ref").FillAsync(SecretName);
        await Page.Locator("#cloud-interval").FillAsync("15");
        await Button("Lưu cloud").ClickAsync(new() { Force = true });
        await Expect(Page.GetByText("Đã lưu cloud. POS vẫn hoạt động độc lập khi cloud lỗi.")).ToBeVisibleAsync();
    }

    private sealed class CloudServer : IAsyncDisposable
    {
        private readonly Process _process;
        private readonly string _dataDirectory;
        public string Url { get; }
        public string RepositoryRoot { get; }
        private CloudServer(Process process, string url, string dataDirectory, string repositoryRoot) { _process = process; Url = url; _dataDirectory = dataDirectory; RepositoryRoot = repositoryRoot; }

        public static async Task<CloudServer> StartAsync(string secret)
        {
            var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var debugDll = Path.Combine(root, "src", "Pos.Cloud", "bin", "Debug", "net10.0", "Pos.Cloud.dll");
            var releaseDll = Path.Combine(root, "src", "Pos.Cloud", "bin", "Release", "net10.0", "Pos.Cloud.dll");
            var dll = Environment.GetEnvironmentVariable("POS_E2E_CLOUD_PATH") ?? (File.Exists(debugDll) ? debugDll : releaseDll);
            if (!File.Exists(dll)) throw new FileNotFoundException("Build Pos.Cloud before the focused E2E run.", dll);
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var url = $"http://127.0.0.1:{port}";
            var data = Path.Combine(Path.GetTempPath(), "pos-cloud-e2e", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(data);
            var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            start.ArgumentList.Add(dll);
            start.ArgumentList.Add("--urls");
            start.ArgumentList.Add(url);
            start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
            start.Environment["POS_CLOUD_DATA_DIR"] = data;
            start.Environment["POS_CLOUD_STORE_SECRETS_JSON"] = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string> { ["store-e2e"] = secret });
            start.Environment["POS_CLOUD_DASHBOARD_USERNAME"] = "owner-e2e";
            start.Environment["POS_CLOUD_DASHBOARD_PASSWORD"] = "Owner-e2e-123!";
            var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Pos.Cloud.");
            var server = new CloudServer(process, url, data, root);
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(1) };
                var watch = Stopwatch.StartNew();
                while (watch.Elapsed < TimeSpan.FromSeconds(30))
                {
                    if (process.HasExited) throw new InvalidOperationException("Pos.Cloud exited: " + await process.StandardError.ReadToEndAsync());
                    try { if ((await http.GetAsync(url + "/health")).IsSuccessStatusCode) return server; } catch { }
                    await Task.Delay(150);
                }
                throw new TimeoutException("Pos.Cloud health endpoint did not become ready.");
            }
            catch { await server.DisposeAsync(); throw; }
        }

        public ValueTask DisposeAsync()
        {
            if (!_process.HasExited) _process.Kill(entireProcessTree: true);
            _process.Dispose();
            try { Directory.Delete(_dataDirectory, true); } catch { }
            return ValueTask.CompletedTask;
        }
    }
}
