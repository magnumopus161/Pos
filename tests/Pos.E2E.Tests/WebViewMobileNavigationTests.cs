using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

/// <summary>
/// Real-app coverage for the mobile navigation model (spec-mobile-app-navigation): below 768px a bottom bar
/// (four most-used visible destinations + Chức năng) and a /functions launcher grid replace the hamburger,
/// while wide windows keep the sidebar. The sidebar anchors stay in the DOM when hidden, so they are used as
/// the oracle for "what this account may see": the bar and the launcher must agree with them exactly.
/// Windows WebView2 with a resized viewport only; Android, a real soft keyboard and real safe-area insets are
/// NOT exercised here.
/// </summary>
[TestFixture, Category("DesignSystem"), Category("MobileNavigation")]
public sealed class WebViewMobileNavigationTests : WebViewFeatureFixture
{
    // Spec 3.2: the first four visible entries of this list become the bar tabs.
    private static readonly string[] Priority =
        ["/", "/bills", "/tables", "/orders", "/kitchen", "/history", "/reports/daily", "/cash-ledger", "/close-shift", "/reservations"];

    private ILocator Bar => Page.Locator(".pos-bottom-nav");
    private const string DockRow = "[data-slot='floating-dock-desktop']";
    private ILocator Sidebar => Page.Locator("[data-slot='sidebar'].pos-desktop-sidebar");
    private ILocator Tab(string href) => Bar.Locator($"{DockRow} a[data-nav-tab='{href}']");
    private ILocator Tile(string href) => Page.Locator($"a[data-feature-tile='{href}']");

    private static Regex PathIs(string path) => new($"^[^:]+://[^/]+{Regex.Escape(path)}(\\?.*)?$");

    private async Task ExpectPath(string path) =>
        await Expect(Page).ToHaveURLAsync(PathIs(path), new() { Timeout = 15_000 });

    private async Task<string[]> SidebarHrefs()
    {
        // The sidebar is display:none on mobile but still rendered, so its anchors are a stable oracle.
        // Both actors in this fixture have SalesAccess. /bills waits for the loaded licence snapshot;
        // /orders is NOT a valid sentinel for a cashier (it requires ReportsOrders).
        await Expect(Page.Locator(".pos-desktop-sidebar a[href='/bills']")).ToHaveCountAsync(1, new() { Timeout = 20_000 });
        // Header brand/home and footer account actions are not catalogue functions.
        var hrefs = await Page.Locator(".pos-desktop-sidebar [data-slot='sidebar-content'] a[href]")
            .EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('href'))");
        return hrefs.Distinct().ToArray();
    }

    private static string[] ExpectedTabs(IEnumerable<string> sidebar) =>
        Priority.Where(sidebar.Contains).Take(4).Append("/functions").ToArray();

    private async Task Resize(int width, int height = 900)
    {
        await Page.SetViewportSizeAsync(width, height);
        await Expect(Page.Locator("body")).ToBeVisibleAsync();
    }

    private async Task ProbeDocument() => await Page.EvaluateAsync("""
        () => { window.navProbe = { doc: document, shell: document.querySelector('[data-slot="sidebar-wrapper"]') }; }
        """);

    private async Task<bool> SameDocumentAndShell() => await Page.EvaluateAsync<bool>("""
        () => !!window.navProbe && navProbe.doc === document &&
              navProbe.shell === document.querySelector('[data-slot="sidebar-wrapper"]') && navProbe.shell.isConnected
        """);

    private async Task<bool> HasHorizontalOverflow() => await Page.EvaluateAsync<bool>("""
        () => {
            const scroller = document.querySelector('.ui-page-scroll');
            return document.scrollingElement.scrollWidth > window.innerWidth + 1 ||
                   (!!scroller && scroller.scrollWidth > scroller.clientWidth + 1);
        }
        """);

    private static string HeadingFor(string href) => href switch
    {
        "/" => "Bán hàng", "/bills" => "Bill đang mở", "/reservations" => "Đặt bàn & waitlist",
        "/self-orders" => "QR tự gọi món", "/waiter-devices" => "Thiết bị phục vụ LAN",
        "/online-orders" => "Đơn online", "/orders" => "Đơn hàng", "/history" => "Lịch sử giao dịch",
        "/cash-ledger" => "Sổ quỹ", "/close-shift" => "Kết ca", "/workforce" => "Chấm công & lịch làm",
        "/financial-corrections" => "Hủy / hoàn tiền giao dịch", "/payment-reconciliation" => "Đối soát thanh toán",
        "/einvoices" => "Đối soát hóa đơn điện tử", "/reports/daily" => "Báo cáo doanh thu cuối ngày",
        "/branch-reports" => "Báo cáo chi nhánh", "/promotions" => "Khuyến mãi", "/customers" => "Khách hàng",
        "/pricing" => "Bảng giá & phụ thu", "/menu-management" => "Quản lý món", "/kitchen" => "Bar / bếp",
        "/tables" => "Bàn", "/inventory" => "Kho nguyên liệu", "/settings" => "Cài đặt",
        "/hardware-support" or "/support" => "Kiểm tra thiết bị", "/data-protection" => "Sao lưu & khôi phục",
        "/data-onboarding" => "Thiết lập cửa hàng & nhập dữ liệu", "/users" => "Tài khoản, vai trò & quyền",
        "/functions" => "Chức năng",
        _ => throw new InvalidOperationException($"No route-specific readiness assertion for {href}")
    };

    private async Task StartAsAdmin(string route = "/orders")
    {
        await Start("open-shift", route);
        await Expect(Page.Locator("h1")).ToBeVisibleAsync(new() { Timeout = 20_000 });
    }

    // ───────────────────────── model per viewport ─────────────────────────

    [TestCase(320)][TestCase(359)][TestCase(360)][TestCase(390)][TestCase(600)][TestCase(767)]
    public async Task Below_768px_the_bottom_bar_replaces_the_sidebar_and_hamburger(int width)
    {
        await StartAsAdmin();
        var expected = ExpectedTabs(await SidebarHrefs());
        await Resize(width);

        await Expect(Bar).ToBeVisibleAsync();
        await Expect(Sidebar).ToBeHiddenAsync();
        await Expect(Button("Mở điều hướng")).ToHaveCountAsync(0);
        await Expect(Dialog("mobile-navigation")).ToHaveCountAsync(0);
        Assert.That(await Bar.Locator(DockRow + " a[data-nav-tab]").EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.navTab)"),
            Is.EqualTo(expected), "Tabs must be the first four visible priority destinations plus Chức năng.");
        Assert.That(expected, Has.Length.EqualTo(5));
        // 2026-10-07: the bar is the library FloatingDock (macOS-style shelf of round tiles). Every
        // destination is a visible round link whose name is the tooltip/sr-only title, and the
        // current one is the only aria-current="page".
        Assert.That(await Bar.EvaluateAsync<double>("e => e.getBoundingClientRect().height"), Is.GreaterThanOrEqualTo(48));
        var tabs = await Bar.Locator(DockRow + " a[data-nav-tab]").AllAsync();
        foreach (var tab in tabs)
        {
            var box = await tab.BoundingBoxAsync();
            Assert.That(box!.Height, Is.GreaterThanOrEqualTo(32), await tab.TextContentAsync() ?? "");
            Assert.That(box.Width, Is.GreaterThanOrEqualTo(32), await tab.TextContentAsync() ?? "");
            Assert.That(await tab.Locator("svg > :is(path,rect,circle,line,polyline,polygon,ellipse)").CountAsync(), Is.GreaterThan(0));
            Assert.That((await tab.TextContentAsync()).Trim(), Is.Not.Empty, "The dock tile keeps its name as the accessible name.");
        }
        Assert.That(tabs.Count(t => t.GetAttributeAsync("aria-current").GetAwaiter().GetResult() == "page"), Is.LessThanOrEqualTo(1));
        Assert.That(await HasHorizontalOverflow(), Is.False, $"No horizontal scrolling at {width}px.");
        // The bar is a flex child below the content, never pinned over it.
        Assert.That(await Bar.EvaluateAsync<string>("e => getComputedStyle(e).position"), Is.Not.EqualTo("fixed"));
    }

    [TestCase(768)][TestCase(1024)][TestCase(1440)]
    public async Task From_768px_the_sidebar_stays_and_no_function_launcher_exists(int width)
    {
        await StartAsAdmin();
        await Resize(width);

        await Expect(Sidebar).ToBeVisibleAsync();
        await Expect(Bar).ToBeHiddenAsync();
        await Expect(Page.Locator("a[href='/functions']:visible")).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Chức năng", Exact = true })).ToHaveCountAsync(0);
        Assert.That(await HasHorizontalOverflow(), Is.False);
    }

    [Test]
    public async Task Crossing_768px_during_a_session_switches_model_and_keeps_page_state()
    {
        await StartAsAdmin("/orders");
        await ProbeDocument();
        await Resize(767);
        var search = Page.GetByLabel("Tìm đơn hàng", new() { Exact = true });
        await search.FillAsync("giữ trạng thái");
        await Expect(Bar).ToBeVisibleAsync();

        foreach (var width in new[] { 768, 767, 1024, 390 })
        {
            await Resize(width);
            if (width >= 768) { await Expect(Bar).ToBeHiddenAsync(); await Expect(Sidebar).ToBeVisibleAsync(); }
            else { await Expect(Bar).ToBeVisibleAsync(); await Expect(Sidebar).ToBeHiddenAsync(); }
            await Expect(search).ToHaveValueAsync("giữ trạng thái");
            await ExpectPath("/orders");
            Assert.That(await SameDocumentAndShell(), Is.True, $"Shell/document must survive the change to {width}px.");
        }
    }

    // ───────────────────────── tabs ─────────────────────────

    [Test]
    public async Task Tabs_navigate_preserve_the_shell_and_mark_exactly_one_tab_active()
    {
        await StartAsAdmin("/orders");
        var expected = ExpectedTabs(await SidebarHrefs());
        await Resize(390);
        await ProbeDocument();

        foreach (var href in expected)
        {
            await Tab(href).ClickAsync();
            await ExpectPath(href);
            await Expect(Page.Locator("h1")).ToBeVisibleAsync();
            Assert.That(await SameDocumentAndShell(), Is.True, $"{href} must not reload the document or remount the shell.");
            await Expect(Tab(href)).ToHaveAttributeAsync("aria-current", "page");
            await Expect(Bar.Locator(DockRow + " a[aria-current='page']")).ToHaveCountAsync(1);
        }
    }

    [Test]
    public async Task Mobile_dock_tiles_stay_at_resting_size_when_motion_writes_inline_magnification()
    {
        await StartAsAdmin("/orders");
        await Resize(390);
        await Expect(Bar).ToBeVisibleAsync();
        await Expect(Bar.Locator("[data-slot='floating-dock-tile']").First).ToBeVisibleAsync();

        // FloatingDock's desktop compiler writes 80px/40px inline when the pointer nears a tile.
        // On the phone bar those dimensions must not override the fixed 40px/20px touch layout.
        var sizes = await Page.EvaluateAsync<string[]>("""
            () => {
                const tile = document.querySelector('.pos-bottom-nav [data-slot="floating-dock-tile"]');
                const icon = document.querySelector('.pos-bottom-nav [data-slot="floating-dock-icon"]');
                tile.style.width = tile.style.height = '80px';
                icon.style.width = icon.style.height = '40px';
                return [getComputedStyle(tile).width, getComputedStyle(tile).height,
                        getComputedStyle(icon).width, getComputedStyle(icon).height];
            }
            """);
        Assert.That(sizes, Is.EqualTo(new[] { "40px", "40px", "20px", "20px" }));

        // Hold a real WebView pointer press on the tile and verify its active state stays unscaled.
        var item = Bar.Locator("[data-slot='floating-dock-item']").First;
        var bounds = await item.BoundingBoxAsync();
        Assert.That(bounds, Is.Not.Null);
        await Page.Mouse.MoveAsync(bounds!.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        await Page.Mouse.DownAsync();
        try
        {
            var pressed = await item.EvaluateAsync<string[]>("""
                e => {
                    const tile = e.querySelector('[data-slot="floating-dock-tile"]');
                    return [String(e.matches(':active')), getComputedStyle(e).transform, getComputedStyle(e).scale,
                            getComputedStyle(tile).transform, getComputedStyle(tile).scale,
                            getComputedStyle(tile).width, getComputedStyle(tile).height];
                }
                """);
            Assert.That(pressed, Is.EqualTo(new[] { "true", "none", "none", "none", "none", "40px", "40px" }));
        }
        finally { await Page.Mouse.UpAsync(); }

        await Tab("/bills").ClickAsync();
        await ExpectPath("/bills");
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Pages_outside_the_tabs_make_the_functions_tab_current_and_the_title_matches()
    {
        await StartAsAdmin("/orders");
        await Resize(390);
        await Tab("/functions").ClickAsync();
        await ExpectPath("/functions");
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Chức năng");
        await Expect(Tab("/functions")).ToHaveAttributeAsync("aria-current", "page");

        await Tile("/settings").ClickAsync();
        await ExpectPath("/settings");
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Cài đặt");
        await Expect(Tab("/functions")).ToHaveAttributeAsync("aria-current", "page");
        Assert.That(await Bar.Locator(DockRow + " a[aria-current='page']").CountAsync(), Is.EqualTo(1));
    }

    [Test]
    public async Task Rapid_tab_changes_end_on_the_last_request_without_errors()
    {
        await StartAsAdmin("/orders");
        var expected = ExpectedTabs(await SidebarHrefs());
        await Resize(390);

        var sequence = expected.Concat(expected.Reverse()).Concat(expected).ToArray();
        foreach (var href in sequence) await Tab(href).ClickAsync(new() { NoWaitAfter = true });

        var last = sequence[^1];
        await ExpectPath(last);
        await Expect(Tab(last)).ToHaveAttributeAsync("aria-current", "page");
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }

    // ───────────────────────── launcher ─────────────────────────

    [TestCase(320, 2)][TestCase(359, 2)][TestCase(360, 3)][TestCase(390, 3)][TestCase(600, 3)][TestCase(767, 3)]
    public async Task Launcher_shows_exactly_the_sidebar_functions_as_square_link_tiles(int width, int columns)
    {
        await StartAsAdmin("/orders");
        var sidebar = await SidebarHrefs();
        await Resize(width);
        await Tab("/functions").ClickAsync();
        await ExpectPath("/functions");
        await Expect(Page.Locator("a[data-feature-tile]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });

        var tiles = await Page.Locator("a[data-feature-tile]").EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.featureTile)");
        Assert.That(tiles.Order(), Is.EqualTo(sidebar.Order()), "The launcher must offer exactly what the sidebar offers.");
        Assert.That(tiles.Distinct().Count(), Is.EqualTo(tiles.Length), "No function may appear twice.");

        var columnCounts = await Page.Locator(".pos-feature-grid")
            .EvaluateAllAsync<int[]>("grids => grids.map(g => getComputedStyle(g).gridTemplateColumns.split(' ').length)");
        Assert.That(columnCounts, Is.Not.Empty);
        Assert.That(columnCounts, Has.All.EqualTo(columns), $"{width}px must use {columns} columns and never more.");

        var sizes = await Page.Locator("a[data-feature-tile]")
            .EvaluateAllAsync<double[][]>("els => els.map(e => { const r = e.getBoundingClientRect(); return [r.width, r.height]; })");
        Assert.That(sizes, Has.All.Matches<double[]>(size => Math.Abs(size[0] - size[1]) <= 1.5),
            "Every tile must be square, including those with the longest labels.");
        Assert.That(sizes, Has.All.Matches<double[]>(size => size[0] >= 44 && size[1] >= 44));

        // Labels wrap (at most three lines) and are never truncated with an ellipsis.
        var labels = await Page.Locator(".pos-feature-tile-label").EvaluateAllAsync<double[]>("""
            els => els.map(e => { const s = getComputedStyle(e); return Math.round(e.getBoundingClientRect().height / parseFloat(s.lineHeight)); })
            """);
        Assert.That(labels, Has.All.LessThanOrEqualTo(3), "Labels may wrap to at most three lines.");
        Assert.That(await Page.Locator(".pos-feature-tile-label").EvaluateAllAsync<bool[]>("els => els.map(e => e.scrollHeight > e.clientHeight + 1 || getComputedStyle(e).textOverflow === 'ellipsis')"),
            Has.All.False);
        Assert.That(await HasHorizontalOverflow(), Is.False, $"No horizontal scrolling at {width}px.");

        // Group titles only for groups that have tiles; account block with a working sign-out link.
        var groups = await Page.Locator("section[data-function-group]").CountAsync();
        Assert.That(await Page.Locator("h2.pos-feature-group-title").CountAsync(), Is.EqualTo(groups));
        await Expect(Page.Locator("#functions-account")).ToContainTextAsync("Đăng xuất");
        await Expect(Page.Locator("#functions-account a[href='/logout']")).ToHaveCountAsync(1);
        await Expect(Page.Locator("#functions-empty")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Every_launcher_tile_opens_its_page()
    {
        await StartAsAdmin("/orders");
        await Resize(390);
        await Tab("/functions").ClickAsync();
        await ExpectPath("/functions");
        await Expect(Page.Locator("a[data-feature-tile]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var hrefs = await Page.Locator("a[data-feature-tile]").EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.featureTile)");

        foreach (var href in hrefs)
        {
            await Navigate("/functions");
            await ExpectPath("/functions");
            // Click already auto-scrolls and retries a locator detached by asynchronous nav reload.
            await Tile(href).ClickAsync();
            await ExpectPath(href);
            // A wrong route or access-denied is not success for a function advertised to this admin.
            await Expect(Page.Locator("h1")).ToHaveTextAsync(HeadingFor(href));
            await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
        }
    }

    // ───────────────────────── leaving the launcher on wide windows ─────────────────────────

    [Test]
    public async Task Opening_functions_directly_on_a_wide_window_goes_home()
    {
        await StartAsAdmin("/orders");
        await Resize(1024);
        await Navigate("/functions");

        await ExpectPath("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(Bar).ToBeHiddenAsync();
    }

    [Test]
    public async Task Widening_the_window_on_functions_goes_home_replacing_the_history_entry()
    {
        await StartAsAdmin("/orders");
        await Resize(767);
        await Tab("/functions").ClickAsync();
        await ExpectPath("/functions");
        await Expect(Page.Locator("a[data-feature-tile]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var historyBefore = await Page.EvaluateAsync<int>("() => history.length");
        await ProbeDocument();

        await Resize(768);

        await ExpectPath("/");
        Assert.That(await Page.EvaluateAsync<int>("() => history.length"), Is.EqualTo(historyBefore),
            "Leaving /functions must replace its entry, not add one.");
        Assert.That(await SameDocumentAndShell(), Is.True);
        // Back must not return to a launcher that would immediately leave again.
        await Page.GoBackAsync();
        Assert.That(new Uri(Page.Url).AbsolutePath, Is.Not.EqualTo("/functions"));
    }

    [Test]
    public async Task Leaving_the_launcher_stops_its_viewport_watcher()
    {
        await StartAsAdmin("/orders");
        var expected = ExpectedTabs(await SidebarHrefs());
        await Resize(390);
        await Tab("/functions").ClickAsync();
        await ExpectPath("/functions");
        await Expect(Page.Locator("a[data-feature-tile]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var other = expected.First(href => href != "/functions" && href != "/");
        await Tab(other).ClickAsync();
        await ExpectPath(other);

        await Resize(1024);
        await Resize(390);
        await Resize(1024);

        await ExpectPath(other);
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }

    // ───────────────────────── state and surrounding flows ─────────────────────────

    [Test]
    public async Task Cart_survives_tab_changes_and_checkout_has_no_bottom_bar()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart();
        await Resize(390);

        await Tab("/bills").ClickAsync();
        await ExpectPath("/bills");
        await Tab("/").ClickAsync();
        await ExpectPath("/");
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true }))
            .ToContainTextAsync(Product, new() { Timeout = 15_000 });

        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-", new() { Timeout = 15_000 });
        await Expect(Bar).ToHaveCountAsync(0);
        await Expect(Page.Locator("[data-slot='sidebar-wrapper']")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Dialogs_open_above_the_bottom_bar()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await Resize(390);

        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product }).ClickAsync();
        var dialog = Dialog("product-configurator");
        await Expect(dialog).ToBeVisibleAsync();
        Assert.That(await Page.EvaluateAsync<bool>("""
            () => {
                const bar = document.querySelector('.pos-bottom-nav').getBoundingClientRect();
                const hit = document.elementFromPoint(bar.left + bar.width / 2, bar.top + bar.height / 2);
                return !!hit && !!hit.closest('dialog');
            }
            """), Is.True, "Native dialogs live in the top layer and must cover the bar, not sit under it.");
        // Configurator is deliberately non-dismissable; use its explicit cancel action.
        await Button(dialog, "Hủy").ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(Bar).ToBeVisibleAsync();
    }

    // ───────────────────────── permissions, toggles ─────────────────────────

    private async Task CreateCashier()
    {
        var editor = Dialog("user-editor-dialog");
        await Button("Thêm tài khoản").ClickAsync();
        var inputs = editor.Locator("input:not([type='hidden'])");
        await inputs.Nth(0).FillAsync("Thu ngân E2E");
        await inputs.Nth(1).FillAsync("cashier-e2e");
        await inputs.Nth(2).FillAsync(Password);
        await inputs.Nth(3).FillAsync(Password);
        await editor.Locator("[data-slot='combobox-trigger']").ClickAsync();
        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = "Thu ngân" }).ClickAsync();
        await Button(editor, "Lưu tài khoản").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
    }

    [Test]
    public async Task Cashier_gets_only_permitted_tabs_and_tiles_and_blocked_urls_stay_blocked()
    {
        await Start("open-shift", "/users");
        await CreateCashier();
        await Navigate("/logout");
        await Login("cashier-e2e");
        await OpenShift();
        var sidebar = await SidebarHrefs();
        await Resize(390);

        Assert.That(sidebar, Does.Not.Contain("/settings").And.Not.Contain("/users").And.Not.Contain("/inventory"),
            "Precondition: a cashier must not see privileged destinations in the sidebar.");
        Assert.That(await Bar.Locator(DockRow + " a[data-nav-tab]").EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.navTab)"),
            Is.EqualTo(ExpectedTabs(sidebar)));
        await Tab("/functions").ClickAsync();
        await ExpectPath("/functions");
        await Expect(Page.Locator("a[data-feature-tile]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        var tiles = await Page.Locator("a[data-feature-tile]").EvaluateAllAsync<string[]>("els => els.map(e => e.dataset.featureTile)");
        Assert.That(tiles.Order(), Is.EqualTo(sidebar.Order()));
        Assert.That(tiles, Does.Not.Contain("/settings"));

        // Visibility is only a hint: typing the URL is still refused.
        await Navigate("/settings");
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await ExpectPath("/access-denied");
        await Expect(Tab("/functions")).ToHaveAttributeAsync("aria-current", "page");
    }

    [Test]
    public async Task A_disabled_module_leaves_sidebar_bar_and_launcher_together_and_its_url_is_denied()
    {
        await Start("open-shift", "/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật khuyến mãi / coupon", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.Locator(".pos-desktop-sidebar a[href='/promotions']")).ToHaveCountAsync(0);
        await Resize(390);

        await Tab("/functions").ClickAsync();
        await ExpectPath("/functions");
        await Expect(Page.Locator("a[data-feature-tile]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(Tile("/promotions")).ToHaveCountAsync(0);
        await Expect(Tile("/settings")).ToHaveCountAsync(1);

        await Navigate("/promotions");
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await ExpectPath("/access-denied");
    }

    // ───────────────────────── keyboard and accessibility media ─────────────────────────

    [Test]
    public async Task Keyboard_reaches_tabs_with_visible_focus_in_forced_colors_and_reduced_motion()
    {
        await StartAsAdmin("/orders");
        await Resize(390);
        await Page.EmulateMediaAsync(new() { ForcedColors = ForcedColors.Active, ReducedMotion = ReducedMotion.Reduce });

        var first = Bar.Locator(DockRow + " a[data-nav-tab]").First;
        await first.FocusAsync();
        var count = await Bar.Locator(DockRow + " a[data-nav-tab]").CountAsync();
        for (var index = 0; index < count; index++)
        {
            var focused = Bar.Locator(DockRow + " a[data-nav-tab]").Nth(index);
            await Expect(focused).ToBeFocusedAsync();
            var style = await focused.EvaluateAsync<string>("""
                e => { const s = getComputedStyle(e); return [e.matches(':focus-visible'), s.outlineStyle, s.outlineWidth, s.transitionDuration].join('|'); }
                """);
            var parts = style.Split('|');
            Assert.That(parts[0], Is.EqualTo("true"), "Keyboard focus must be :focus-visible.");
            Assert.That(parts[1], Is.Not.EqualTo("none"), "Focus must stay visible in forced-colors mode.");
            Assert.That(parts[2], Is.Not.EqualTo("0px"));
            // The shared theme uses .01ms !important to retain transition-end semantics.
            var durations = parts[3].Split(',').Select(value => double.Parse(value.Trim().TrimEnd('s'), System.Globalization.CultureInfo.InvariantCulture));
            Assert.That(durations, Has.All.LessThanOrEqualTo(0.00001), "Reduced motion must eliminate perceptible colour transition.");
            if (index < count - 1) await Page.Keyboard.PressAsync("Tab");
        }
        await Page.Keyboard.PressAsync("Enter"); // last tab is Chức năng
        await ExpectPath("/functions");
        await Expect(Page.Locator("a[data-feature-tile]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Page.Locator("a[data-feature-tile]").First.FocusAsync();
        var tile = await Page.Locator("a[data-feature-tile]").First.EvaluateAsync<string>("e => { const s = getComputedStyle(e); return e.matches(':focus-visible') + '|' + s.outlineStyle; }");
        Assert.That(tile.Split('|')[0], Is.EqualTo("true"));
        Assert.That(tile.Split('|')[1], Is.Not.EqualTo("none"));
    }

    [Test]
    public async Task Restart_returns_to_a_working_mobile_shell()
    {
        await StartAsAdmin("/orders");
        await Resize(390);
        await Tab("/functions").ClickAsync();
        await ExpectPath("/functions");

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Resize(390);

        await Expect(Bar).ToBeVisibleAsync();
        await Expect(Tab("/functions")).ToHaveCountAsync(1);
        await Tab("/functions").ClickAsync();
        await ExpectPath("/functions");
        await Expect(Page.Locator("a[data-feature-tile]").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }
}
