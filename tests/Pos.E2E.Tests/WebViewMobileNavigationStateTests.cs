using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, Category("MobileNavigation")]
public sealed class WebViewMobileNavigationStateTests : WebViewFeatureFixture
{
    private ILocator Tabs => Page.Locator("nav.pos-bottom-nav a[data-nav-tab]");

    private async Task ExpectBackfilledTabs()
    {
        var expected = new[] { "/", "/bills", "/orders", "/kitchen", "/functions" };
        await Expect(Tabs).ToHaveCountAsync(expected.Length);
        for (var i = 0; i < expected.Length; i++)
            await Expect(Tabs.Nth(i)).ToHaveAttributeAsync("href", expected[i]);
    }

    [Test]
    public async Task Disabling_a_priority_feature_backfills_its_tab_and_survives_restart()
    {
        await Start("open-shift", "/settings");
        await Page.SetViewportSizeAsync(390, 900);
        await Expect(Page.Locator("nav.pos-bottom-nav a[data-nav-tab='/tables']")).ToHaveCountAsync(1);
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật quản lý bàn", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        // A destination reload rereads committed toggles, rather than relying on the settings form's local state.
        await Page.Locator("nav.pos-bottom-nav a[data-nav-tab='/functions']").ClickAsync();
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Chức năng");
        await Expect(Page.Locator("a[data-feature-tile='/tables']")).ToHaveCountAsync(0);
        await ExpectBackfilledTabs();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Page.SetViewportSizeAsync(390, 900);
        await ExpectBackfilledTabs();
        await Navigate("/tables");
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Promotions_tile_opens_promotions_from_a_fresh_session()
    {
        // Isolated: the same route was the slowest inside the long every-tile loop (~30s).
        await Start("open-shift", "/orders");
        await Page.SetViewportSizeAsync(390, 900);
        await Page.Locator("nav.pos-bottom-nav a[data-nav-tab='/functions']").ClickAsync();
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Chức năng");
        await Page.Locator("a[data-feature-tile='/promotions']").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/promotions$"), new() { Timeout = 15_000 });
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Khuyến mãi", new() { Timeout = 15_000 });
    }

    [Test]
    public async Task Launcher_sign_out_removes_the_authenticated_navigation()
    {
        await Start("open-shift", "/orders");
        await Page.SetViewportSizeAsync(390, 900);
        await Page.Locator("nav.pos-bottom-nav a[data-nav-tab='/functions']").ClickAsync();
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Chức năng");
        await Page.Locator("#functions-account a[href='/logout']").ClickAsync();
        await Expect(Page.Locator("#username")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(Page.Locator("nav.pos-bottom-nav")).ToHaveCountAsync(0);
        await Expect(Page.Locator("a[data-feature-tile]")).ToHaveCountAsync(0);
    }
}
