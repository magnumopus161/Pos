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
        // An unenrolled Client first shows discovery + one-tap approval; account login only follows enrollment.
        await client.Page.Locator("#lan-discover").WaitForAsync(new() { Timeout = 30_000 });
        // The one-tap action is available with nothing selected; this asserts the pairing screen, not a gate.
        await Assertions.Expect(client.Page.Locator("#lan-pairing-one-tap")).ToBeVisibleAsync();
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
    /// Permanent guard for the "one source, two data adapters" requirement: the Client renders the Server's own
    /// sales page and checkout route, with no Client-only prototype page or extra 'Gửi đơn' step.
    /// </summary>
    [Test]
    [Category("LanParity")]
    public async Task Client_and_server_sales_pages_expose_identical_controls_and_checkout_flow()
    {
        await using var f = await PairFixture.CreateAsync();
        // Create the item inside the Server process through the shared contract (the same write path a Client
        // admin uses), so the Server UI never depends on seeing another process's direct SQLite write.
        const string ParityId = "lan-parity-item", ParityName = "Lan parity item E2E";
        await Pos.Core.LanRemoteServiceProxy.Create<Pos.Core.IProductStore>(f.Api)
            .SaveAsync(new Pos.Core.Product(ParityId, ParityName, 12_000m, "Lan drinks", categoryId: "lan-cat"));
        var client = await f.StartClientAsync();
        foreach (var (role, page) in new[] { ("Server", f.Server.Page), ("Client", client.Page) })
        {
            // Leave the sales page completely (wait for /bills to render) so returning re-reads the Server catalogue;
            // back-to-back navigations can be coalesced into the already mounted page.
            await page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
            await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Bill đang mở", Exact = true }).First)
                .ToBeVisibleAsync(new() { Timeout = 30_000 });
            await page.EvaluateAsync("() => Blazor.navigateTo('/')");
            await Assertions.Expect(page.GetByPlaceholder("Tìm kiếm sản phẩm..."), $"{role}: shared product search").ToBeVisibleAsync(new() { Timeout = 20_000 });
            Assert.That(await page.Locator("[data-lan-client-sales]").CountAsync(), Is.Zero, $"{role}: Client-only prototype page must not be substituted");
            Assert.That(await page.GetByRole(AriaRole.Button, new() { Name = "Gửi đơn", Exact = true }).CountAsync(), Is.Zero, $"{role}: no Client-only 'Gửi đơn' step");
            await page.GetByPlaceholder("Tìm kiếm sản phẩm...").FillAsync(ParityName);
            var tile = page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = ParityName });
            try { await Assertions.Expect(tile).ToBeVisibleAsync(new() { Timeout = 20_000 }); }
            catch (PlaywrightException)
            {
                var row = f.Value<string>("SELECT IsAvailable || ',' || IsArchived || ',' || IFNULL(CategoryId,'') FROM products WHERE Id=?", ParityId);
                var body = await page.EvaluateAsync<string>("() => (document.querySelector('main')?.innerText || '').slice(0, 300)");
                Assert.Fail($"{role}: seeded product tile missing. Server row(available,archived,category)={row}; page={body}");
            }
            // A rerender can replace the tile between the actionability check and the click dispatch, so a
            // click can be lost (dialog never opens) or open the dialog without running BeginConfigure
            // (title stays "Chọn món", add stays disabled). A human simply clicks again; mirror that: close
            // a product-less dialog, re-click the tile, and only then wait for the add action to enable.
            var add = page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Thêm vào giỏ", Exact = true });
            var cancel = page.Locator("dialog#product-configurator").GetByRole(AriaRole.Button, new() { Name = "Hủy" });
            var opened = false;
            for (var attempt = 0; attempt < 5 && !opened; attempt++)
            {
                await tile.ClickAsync();
                try
                {
                    await page.WaitForFunctionAsync(
                        "name => (document.querySelector('dialog#product-configurator')?.innerText || '').includes(name)", ParityName,
                        new() { Timeout = 5_000 });
                    opened = true;
                }
                catch (TimeoutException)
                {
                    if (await cancel.IsVisibleAsync()) await cancel.ClickAsync();
                    await Task.Delay(500);
                }
            }
            Assert.That(opened, Is.True, $"{role}: the product configurator never opened with {ParityName}.");
            try { await Assertions.Expect(add).ToBeEnabledAsync(new() { Timeout = 30_000 }); }
            catch (PlaywrightException)
            {
                var dialog = await page.EvaluateAsync<string>("() => (document.querySelector('dialog#product-configurator')?.innerText || '').slice(0, 300)");
                var licenseAlert = await page.Locator("#license-sale-blocked").CountAsync();
                Assert.Fail($"{role}: add-to-cart stayed disabled. License alert count={licenseAlert}; dialog={dialog}");
            }
            await add.ClickAsync();
            await Assertions.Expect(page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true })).ToContainTextAsync(ParityName);
            await page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
            await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true }), $"{role}: shared checkout route").ToBeVisibleAsync(new() { Timeout = 20_000 });
            // Bind the assertion to the code the checkout header actually shows and require the SERVER to have
            // persisted exactly that active bill: the Server's own local save issues ORD-..., while a LAN Client save
            // adopts the Server's authoritative draft code (LAN-...). Waiting for a bill COUNT instead is satisfied by
            // any new bill, which is how this previously compared the page against a different role's bill.
            var headerCode = "";
            for (var attempt = 0; attempt < 150 && headerCode.Length == 0; attempt++)
            {
                headerCode = (await page.Locator("header p").InnerTextAsync()).Trim();
                if (headerCode.Length == 0) await Task.Delay(100);
            }
            Assert.That(headerCode, Is.Not.Empty, $"{role}: the checkout header must name the bill being paid.");
            var savedBill = await f.WaitForActiveBillAsync(headerCode);
            Assert.That(savedBill, Is.Not.Null, $"{role}: the Server never persisted an active bill named {headerCode}.");
            await page.GetByRole(AriaRole.Button, new() { Name = "Quay lại bán hàng", Exact = true }).ClickAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Xóa toàn bộ giỏ hàng", Exact = true }).ClickAsync();
        }
    }

    /// <summary>
    /// Every navigation entry and page the Server shows to an account is shown identically on the Client:
    /// same sidebar entries, same route, same page heading, no access denial and no Blazor error.
    /// </summary>
    [Test]
    [Category("LanParity")]
    public async Task Client_and_server_show_the_same_navigation_and_pages_for_the_same_account()
    {
        await using var f = await PairFixture.CreateAsync();
        var client = await f.StartClientAsync();
        var serverNav = await NavigationHrefsAsync(f.Server.Page);
        var clientNav = await NavigationHrefsAsync(client.Page);
        Assert.That(clientNav, Is.EqualTo(serverNav), "Client sidebar must list exactly the Server's entries for the same account.");
        Assert.That(clientNav, Does.Contain("/settings").And.Contain("/users").And.Contain("/menu-management"));

        foreach (var (route, title) in new[]
        {
            ("/bills", "Bill đang mở"), ("/tables", "Bàn"), ("/orders", "Đơn hàng"),
            ("/history", "Lịch sử giao dịch"), ("/reports/daily", "Báo cáo doanh thu cuối ngày"),
            ("/settings", "Cài đặt"), ("/users", "Tài khoản, vai trò & quyền"), ("/menu-management", "Quản lý món"),
            ("/cash-ledger", "Sổ quỹ"), ("/close-shift", "Kết ca"), ("/customers", "Khách hàng")
        })
        {
            foreach (var (role, page) in new[] { ("Server", f.Server.Page), ("Client", client.Page) })
            {
                await page.EvaluateAsync("path => Blazor.navigateTo(path)", route);
                try
                {
                    await Assertions.Expect(page).ToHaveURLAsync(
                        new System.Text.RegularExpressions.Regex(System.Text.RegularExpressions.Regex.Escape(route) + @"(\?|$)"),
                        new() { Timeout = 20_000 });
                    await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = title, Exact = true }).First)
                        .ToBeVisibleAsync(new() { Timeout = 30_000 });
                    await Assertions.Expect(page.Locator("#blazor-error-ui")).Not.ToBeVisibleAsync();
                }
                catch (PlaywrightException)
                {
                    var body = await page.EvaluateAsync<string>("() => (document.body?.innerText || '').slice(0, 400)");
                    Assert.Fail($"{role} route {route} did not render its shared page. URL={page.Url}; body={body}");
                }
            }
        }
    }

    /// <summary>
    /// A Client account without an open shift uses the shared open-shift page; the Server persists the shift for
    /// that account and the Client continues to the shared sales page, exactly as on the Server.
    /// </summary>
    [Test]
    [Category("LanParity")]
    public async Task Client_opens_its_own_shift_through_the_shared_open_shift_page()
    {
        await using var f = await PairFixture.CreateAsync();
        var staff = await f.AddStaffAsync("lan-shiftless", openShift: false);
        var client = await f.StartClientAsync(staff);
        await Assertions.Expect(client.Page.Locator("#opening-cash")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM work_sessions WHERE UserId=? AND Status=?", staff, (int)Pos.Core.WorkSessionStatus.Open), Is.Zero);

        var morning = client.Page.GetByRole(AriaRole.Radio).Filter(new() { HasText = "Ca sáng" });
        if (await morning.CountAsync() > 0) await morning.First.ClickAsync();
        await client.Page.Locator("#opening-cash").FillAsync("150000");
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Bắt đầu ca" }).ClickAsync();
        await Assertions.Expect(client.Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 30_000 });

        Assert.That(f.Value<int>("SELECT COUNT(*) FROM work_sessions WHERE UserId=? AND Status=?", staff, (int)Pos.Core.WorkSessionStatus.Open), Is.EqualTo(1),
            "The shift is opened and persisted by the Server for the Client's own account.");
        Assert.That(f.Value<long>("SELECT OpeningCash FROM work_sessions WHERE UserId=?", staff), Is.EqualTo(150_000));
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    /// <summary>
    /// An administration edit made on the Client's shared page is executed and persisted by the Server, and a
    /// permission the account lacks is refused by the Server just as on the Server UI.
    /// </summary>
    [Test]
    [Category("LanParity")]
    public async Task Client_shared_service_writes_persist_on_the_server_and_respect_server_permissions()
    {
        await using var f = await PairFixture.CreateAsync();
        var admin = await f.LoginApiAsync("admin-e2e");
        var categories = Pos.Core.LanRemoteServiceProxy.Create<Pos.Core.ICategoryStore>(admin);
        await categories.SaveAsync(new Pos.Core.Category("lan-remote-cat", "Remote category E2E"));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM categories WHERE Id=?", "lan-remote-cat"), Is.EqualTo(1));

        var cashier = await f.AddLimitedStaffAsync("lan-limited", Pos.Core.PosPermission.SalesAccess);
        var limited = await f.LoginApiAsync(cashier);
        var limitedCategories = Pos.Core.LanRemoteServiceProxy.Create<Pos.Core.ICategoryStore>(limited);
        Assert.That(await limitedCategories.AllAsync(), Has.Some.Matches<Pos.Core.Category>(item => item.Id == "lan-remote-cat"));
        Assert.ThrowsAsync<UnauthorizedAccessException>(() => limitedCategories.SaveAsync(new Pos.Core.Category("lan-denied", "Denied")));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM categories WHERE Id=?", "lan-denied"), Is.Zero);

        // The same edit is visible on the Client's shared menu page.
        var client = await f.StartClientAsync();
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/menu-management')");
        await Assertions.Expect(client.Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món", Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        var categoryCard = client.Page.Locator("[data-purpose='catalog-collapsible-card']").Filter(new() { HasText = "Danh mục món" });
        await categoryCard.Locator("[data-slot='collapsible-trigger']").ClickAsync();
        await Assertions.Expect(categoryCard.GetByText("Remote category E2E", new() { Exact = true }).First).ToBeVisibleAsync(new() { Timeout = 30_000 });
    }

    /// <summary>Every feature the account may open, as listed by the desktop sidebar (the shared navigation catalogue).</summary>
    private static async Task<string[]> NavigationHrefsAsync(IPage page)
    {
        await page.EvaluateAsync("() => Blazor.navigateTo('/')");
        await Assertions.Expect(page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        // Navigation hides paid entries while it (re)loads the signed licence; read it once it is stable.
        const string links = "a[data-slot='sidebar-menu-button'][href]";
        string[] previous = [];
        for (var attempt = 0; attempt < 40; attempt++)
        {
            await page.WaitForFunctionAsync($"() => document.querySelectorAll(\"{links}\").length > 3", null, new() { Timeout = 20_000 });
            var current = (await page.EvaluateAsync<string[]>($"() => [...document.querySelectorAll(\"{links}\")].map(a => a.getAttribute('href'))"))
                .Distinct().Order().ToArray();
            if (current.Length > 1 && current.SequenceEqual(previous)) return current;
            previous = current;
            await Task.Delay(500);
        }
        return previous;
    }
}
