using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, Category("DesignSystem")]
public sealed class WebViewNavigationTests : WebViewFeatureFixture
{
    [Test]
    public async Task Page_navigation_preserves_shell_and_document()
    {
        await Start("open-shift", "/orders");
        await Expect(Page.Locator("h1")).ToBeVisibleAsync();
        await Page.EvaluateAsync("""
            () => {
                window.navigationProbe = {
                    shell: document.querySelector('[data-slot="sidebar-wrapper"]'),
                    document: document, removed: false
                };
                new MutationObserver(records => {
                    for (const r of records) for (const n of r.removedNodes)
                        if (n === navigationProbe.shell || n.contains?.(navigationProbe.shell))
                            navigationProbe.removed = true;
                }).observe(document.body, { childList: true, subtree: true });
            }
            """);
        foreach (var route in new[] { "/history", "/settings", "/orders", "/reports/daily", "/orders" })
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            await Page.Locator($".pos-desktop-sidebar a[href='{route}']").ClickAsync();
            await Expect(Page.Locator("h1")).ToHaveTextAsync(route switch
            {
                "/history" => "Lịch sử giao dịch",
                "/settings" => "Cài đặt",
                "/reports/daily" => "Báo cáo doanh thu cuối ngày",
                _ => "Đơn hàng"
            });
            Assert.That(await Page.EvaluateAsync<bool>("""
                () => !!window.navigationProbe && navigationProbe.document === document &&
                      navigationProbe.shell === document.querySelector('[data-slot="sidebar-wrapper"]') &&
                      navigationProbe.shell.isConnected && !navigationProbe.removed
                """), Is.True, "Navigation must not reload the document or unmount the shell.");
            TestContext.Progress.WriteLine($"Navigation {route}: {watch.ElapsedMilliseconds} ms (includes automation; not a cold-start benchmark)");
        }
    }

    [TestCase(1440)][TestCase(1024)]
    public async Task Sidebar_items_have_real_icons_standard_density_and_collapse(int width)
    {
        await Start("open-shift", "/orders");
        await Page.SetViewportSizeAsync(width, 900);
        var nav = Page.GetByRole(AriaRole.Navigation, new() { Name = "Điều hướng chính", Exact = true });
        await Expect(nav).ToBeVisibleAsync();
        var links = nav.Locator("[data-slot='sidebar-content'] a");
        Assert.That(await links.EvaluateAllAsync<string[]>("links => links.map(link => link.getAttribute('href'))"),
            Is.EquivalentTo(new[] { "/", "/bills", "/reservations", "/self-orders", "/online-orders", "/kitchen", "/orders", "/history", "/cash-ledger", "/close-shift", "/workforce", "/financial-corrections", "/payment-reconciliation", "/einvoices", "/reports/daily", "/branch-reports", "/promotions", "/customers", "/pricing", "/menu-management", "/tables", "/inventory", "/settings", "/hardware-support", "/data-protection", "/data-onboarding", "/support", "/users" }));
        await Expect(links.Filter(new() { HasText = "Bar / bếp" })).ToHaveAttributeAsync("href", "/kitchen");
        foreach (var link in await links.AllAsync())
        {
            Assert.That(await link.Locator("svg > :is(path,rect,circle,line,polyline,polygon)").CountAsync(), Is.GreaterThan(0), await link.InnerTextAsync());
            Assert.That(await link.EvaluateAsync<double>("e => e.getBoundingClientRect().height"), Is.GreaterThanOrEqualTo(40));
        }
        await Button("Đóng hoặc mở thanh điều hướng").ClickAsync();
        await Expect(nav).ToHaveAttributeAsync("data-state", "collapsed");
        await Button("Đóng hoặc mở thanh điều hướng").ClickAsync();
        await Expect(nav).ToHaveAttributeAsync("data-state", "expanded");
        await nav.GetByRole(AriaRole.Link, new() { Name = "Báo cáo", Exact = true }).ClickAsync();
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Báo cáo doanh thu cuối ngày");
    }

    [TestCase(390)][TestCase(320)]
    public async Task Mobile_navigation_does_not_hide_main_and_supports_escape_and_route_selection(int width)
    {
        await Start("open-shift", "/orders");
        await Page.SetViewportSizeAsync(width, 900);
        await Expect(Page.Locator("h1")).ToBeVisibleAsync();
        Assert.That(await Page.Locator("main").EvaluateAsync<double>("e => e.getBoundingClientRect().width"), Is.GreaterThan(width - 25));
        var open = Button("Mở điều hướng");
        await open.ClickAsync();
        var sheet = Dialog("mobile-navigation");
        // Sheet's native frame is zero-sized; its fixed content occupies the screen.
        await Expect(sheet.Locator("[data-slot='sheet-content']")).ToBeVisibleAsync();
        Assert.That(await sheet.EvaluateAsync<bool>("e => e.matches(':modal')"), Is.True);
        await Page.Keyboard.PressAsync("Escape");
        await Expect(sheet).ToBeHiddenAsync();
        await Expect(open).ToBeFocusedAsync();
        await open.ClickAsync();
        await sheet.GetByRole(AriaRole.Link, new() { Name = "Cài đặt", Exact = true }).ClickAsync();
        await Expect(sheet).ToBeHiddenAsync();
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Cài đặt");
        await Expect(Page.Locator("h1")).ToBeVisibleAsync();
        await open.ClickAsync();
        foreach (var link in await sheet.GetByRole(AriaRole.Link).AllAsync())
            Assert.That(await link.Locator("svg > :is(path,rect,circle,line,polyline,polygon,ellipse)").CountAsync(), Is.GreaterThan(0));
    }
}
