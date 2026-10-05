using System.Net;
using System.Net.Sockets;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Pos.E2E.Tests;

// Role isolation (runs against the immutable role builds) and the shared-UI parity acceptance gate.
public sealed partial class WebViewLanTwoDeviceTests
{
    private static async Task AssertNothingListensAsync(int port)
    {
        using var probe = new TcpClient();
        var connect = probe.ConnectAsync(IPAddress.Loopback, port);
        var finished = await Task.WhenAny(connect, Task.Delay(3_000)) == connect;
        Assert.That(finished && connect.IsCompletedSuccessfully, Is.False, $"No LAN listener may exist on port {port}.");
    }

    /// <summary>
    /// The standalone (Local) build must be completely unaffected by the multi-device work: LAN host arguments are
    /// inert, no LAN port opens, and the app still owns its SQLite database and the full local sales UI.
    /// </summary>
    [Test]
    [Category("LanRoleIsolation")]
    public async Task Local_build_ignores_lan_server_and_client_arguments_and_keeps_its_own_database()
    {
        var port = FreePort();
        await using var app = await WebViewApp.StartAsync("open-shift", "/", childArguments:
            ["--lan-listen=127.0.0.1", $"--lan-port={port}", "--lan-server=https://127.0.0.1:1", "--lan-cert-sha256=" + string.Concat(Enumerable.Repeat("AB", 32))]);
        await app.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").WaitForAsync(new() { Timeout = 30_000 });
        await AssertNothingListensAsync(port);
        Assert.That(File.Exists(Path.Combine(app.DataDirectory, "pos.db3")), Is.True, "The standalone app owns its local database.");
        Assert.That(await app.Page.Locator("[data-lan-client-sales]").CountAsync(), Is.Zero);
        Assert.That(await app.Page.GetByRole(AriaRole.Button, new() { Name = "Gửi đơn", Exact = true }).CountAsync(), Is.Zero);
        await app.Page.EvaluateAsync("() => Blazor.navigateTo('/settings')");
        await app.Page.Locator("main h1, h1").First.WaitForAsync(new() { Timeout = 15_000 });
        Assert.That(app.Page.Url, Does.Not.Contain("access-denied"), "Standalone administrators keep every local route.");
    }

    [Test]
    [Category("LanRoleIsolation")]
    public async Task Client_build_never_opens_a_lan_listener_even_when_given_server_arguments()
    {
        var clientExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_CLIENT_APP_PATH");
        if (string.IsNullOrWhiteSpace(clientExe) || !File.Exists(clientExe)) Assert.Ignore("Set POS_E2E_LAN_CLIENT_APP_PATH.");
        var port = FreePort();
        await using var client = await WebViewApp.StartAsync(childArguments: ["--lan-listen=127.0.0.1", $"--lan-port={port}", "--e2e-reset-lan-enrollment"], executablePath: clientExe);
        // An unenrolled Client first shows the separate pairing screen; account login only follows pairing.
        await client.Page.Locator("#lan-pairing-code").WaitForAsync(new() { Timeout = 30_000 });
        Assert.That(await client.Page.Locator("[data-login-input='start']").CountAsync(), Is.Zero);
        await AssertNothingListensAsync(port);
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    [Category("LanRoleIsolation")]
    public async Task Server_build_serves_lan_only_on_the_requested_private_address_and_keeps_local_sales_ui()
    {
        await using var f = await PairFixture.CreateAsync();
        // The Server's own window is the full local application, not a reduced LAN console.
        Assert.That(await f.Server.Page.GetByPlaceholder("Tìm kiếm sản phẩm...").CountAsync(), Is.EqualTo(1));
        Assert.That(await f.Server.Page.Locator("[data-lan-client-sales]").CountAsync(), Is.Zero);
        Assert.That(await f.Server.Page.GetByRole(AriaRole.Button, new() { Name = "Gửi đơn", Exact = true }).CountAsync(), Is.Zero);
        foreach (var (route, title) in new[]
        {
            ("/bills", "Bill đang mở"), ("/tables", "Bàn"), ("/orders", "Đơn hàng"),
            ("/history", "Lịch sử giao dịch"), ("/reports/daily", "Báo cáo doanh thu cuối ngày"),
            ("/settings", "Cài đặt"), ("/users", "Tài khoản, vai trò & quyền"), ("/menu-management", "Quản lý món")
        })
        {
            await f.Server.Page.EvaluateAsync("path => Blazor.navigateTo(path)", route);
            // A URL changes before async route admission/render completes. Require both the
            // destination address and its own visible heading so the old page cannot satisfy this check.
            try
            {
                await Assertions.Expect(f.Server.Page).ToHaveURLAsync(
                    new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(route) + @"(\?|$)"),
                    new() { Timeout = 20_000 });
                await Assertions.Expect(f.Server.Page.GetByRole(AriaRole.Heading, new() { Name = title, Exact = true }))
                    .ToBeVisibleAsync(new() { Timeout = 30_000 });
                await Assertions.Expect(f.Server.Page.Locator("#blazor-error-ui")).Not.ToBeVisibleAsync();
            }
            catch (Microsoft.Playwright.PlaywrightException)
            {
                var body = await f.Server.Page.EvaluateAsync<string>("() => (document.body?.innerText || '').slice(0, 200)");
                Assert.Fail($"Server route {route} did not settle on its own path. URL={f.Server.Page.Url}; body={body}");
            }
            Assert.That(f.Server.Page.Url, Does.Not.Contain("access-denied"), route);
        }
        Assert.That(await f.Server.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
        // Plain HTTP and a non-pinned certificate chain are not accepted on the LAN port.
        using var plain = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        Assert.ThrowsAsync<HttpRequestException>(async () => await plain.GetAsync($"http://127.0.0.1:{f.Port}/api/v1/health"));
        using var untrusted = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(5) };
        Assert.ThrowsAsync<HttpRequestException>(async () => await untrusted.GetAsync($"https://127.0.0.1:{f.Port}/api/v1/health"),
            "The self-signed Server certificate must be accepted only through the enrolled pin.");
    }

    /// <summary>
    /// ACCEPTANCE GATE for the "one source, two data adapters" requirement. It is expected to FAIL until the
    /// shared OrderScreen/Checkout migration replaces the Client-only LanClientSales workflow, so it is Explicit
    /// (never part of a default run). When the migration lands, remove Explicit and keep this as a permanent guard.
    /// </summary>
    [Test]
    [Explicit("Parity gate: fails while the Client route '/' is the Client-only LanClientSales prototype.")]
    [Category("LanParity")]
    public async Task Client_and_server_sales_pages_expose_identical_controls_and_checkout_flow()
    {
        await using var f = await PairFixture.CreateAsync();
        var client = await f.StartClientAsync();
        foreach (var (role, page) in new[] { ("Server", f.Server.Page), ("Client", client.Page) })
        {
            await page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            await page.EvaluateAsync("() => Blazor.navigateTo('/')");
            await Assertions.Expect(page.GetByPlaceholder("Tìm kiếm sản phẩm..."), $"{role}: shared product search").ToBeVisibleAsync(new() { Timeout = 20_000 });
            Assert.That(await page.Locator("[data-lan-client-sales]").CountAsync(), Is.Zero, $"{role}: Client-only prototype page must not be substituted");
            Assert.That(await page.GetByRole(AriaRole.Button, new() { Name = "Gửi đơn", Exact = true }).CountAsync(), Is.Zero, $"{role}: no Client-only 'Gửi đơn' step");
            await page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = WaterName }).ClickAsync();
            await page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Thêm vào giỏ", Exact = true }).ClickAsync();
            await Assertions.Expect(page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true })).ToContainTextAsync(WaterName);
            await page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
            await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true }), $"{role}: shared checkout route").ToBeVisibleAsync(new() { Timeout = 20_000 });
            await Assertions.Expect(page.Locator("header p")).ToContainTextAsync("ORD-", new() { Timeout = 15_000 });
            await page.GetByRole(AriaRole.Button, new() { Name = "Quay lại bán hàng", Exact = true }).ClickAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Xóa toàn bộ giỏ hàng", Exact = true }).ClickAsync();
        }
    }
}
