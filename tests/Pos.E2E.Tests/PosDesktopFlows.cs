using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

// These scenarios originally used WinAppDriver. Pos.App is a MAUI BlazorWebView app,
// and WinAppDriver 1.2.1 cannot reliably inspect Chromium WebView2 content. Keep the
// end-to-end intent while driving the real Windows WebView through Playwright/CDP.
[TestFixture, NonParallelizable, Category("WebView"), Category("Functional")]
public sealed class PosDesktopFlows : WebViewFeatureFixture
{
    [Test]
    public async Task Menu_option_group_is_available_in_product_editor()
    {
        await Start();
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Nhóm tùy chọn" }).ClickAsync();
        await Page.Locator("button[data-target='menu-option-group-editor']").First.ClickAsync();

        var optionEditor = Dialog("menu-option-group-editor");
        await Page.Locator("#option-group-label").FillAsync("Độ ngọt");
        await optionEditor.Locator("input[id^='option-value-label-']").First.FillAsync("100%");
        await Button(optionEditor, "Lưu nhóm").ClickAsync();
        await Expect(optionEditor).ToBeHiddenAsync();

        await Page.Locator("button[data-target='menu-product-editor']").First.ClickAsync();
        var productEditor = Dialog("menu-product-editor");
        await Page.GetByLabel("Chọn nhóm tùy chọn để gán", new() { Exact = true }).ClickAsync();
        await Expect(Page.Locator("#product-option-group-list [data-slot='combobox-item']")
            .Filter(new() { HasText = "Độ ngọt" })).ToBeVisibleAsync();
        await Expect(productEditor).ToBeVisibleAsync();
    }

    [Test]
    public async Task Sales_card_with_long_name_wraps_and_opens_configurator()
    {
        const string longName = "Trà sữa ô long kem cheese trân châu đường đen đặc biệt";
        await Start();
        await CreateProduct(longName, "55000");
        await Navigate("/");

        var card = Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = longName });
        await Expect(card).ToBeVisibleAsync();
        Assert.That(await card.EvaluateAsync<bool>("""
            (element, name) => {
                const text = [...element.querySelectorAll('*')].find(node => node.textContent?.trim() === name);
                const style = getComputedStyle(text || element);
                return style.whiteSpace !== 'nowrap' && element.scrollWidth <= element.clientWidth + 1;
            }
            """, longName), Is.True, "Tên món dài phải xuống dòng mà không tràn thẻ.");
        await card.ClickAsync();
        await Expect(Button(Dialog("product-configurator"), "Thêm vào giỏ")).ToBeVisibleAsync();
    }

    [Test]
    public async Task History_date_and_status_filters_do_not_overlap_and_are_clickable()
    {
        await Start("open-shift", "/history");
        await Page.SetViewportSizeAsync(1024, 900);
        var filters = Page.Locator("[data-purpose='history-filters']");
        var date = filters.Locator("[data-slot='field']").Nth(0);
        var status = filters.Locator("[data-slot='field']").Nth(1);
        Assert.That(await date.EvaluateAsync<bool>("""
            (date, status) => {
                const a = date.getBoundingClientRect(), b = status.getBoundingClientRect();
                return a.right <= b.left || b.right <= a.left || a.bottom <= b.top || b.bottom <= a.top;
            }
            """, await status.ElementHandleAsync()), Is.True, "Bộ lọc ngày và trạng thái không được đè lên nhau.");

        await Page.GetByLabel("Lọc theo trạng thái", new() { Exact = true }).ClickAsync();
        await Page.Locator("#history-status-list [data-slot='combobox-item']").Filter(new() { HasText = "Đã hủy" }).ClickAsync();
        await Expect(Page.Locator("input[name='history-status']")).ToHaveValueAsync("cancelled");
        await Button("Ngày trước").ClickAsync();
        await Expect(Button("Ngày sau")).ToBeEnabledAsync();
    }

    [Test, Category("DesignSystem")]
    public async Task Capture_design_review_screenshots_for_main_surfaces()
    {
        var surfaces = new (string Name, string? Mode, string Route, string Ready)[]
        {
            ("01-first-run-setup", null, "/setup", "#display-name"),
            ("02-login", "anonymous", "/login", "#password"),
            ("03-open-shift", "authenticated", "/open-shift", "#opening-cash"),
            ("04-sales-empty", "open-shift", "/", "input[placeholder='Tìm kiếm sản phẩm...']"),
            ("05-orders", "open-shift", "/orders", "h1"),
            ("06-transaction-history", "open-shift", "/history", "h1"),
            ("07-daily-revenue-report", "open-shift", "/reports/daily", "h1"),
            ("08-menu-management", "open-shift", "/menu-management", "h1"),
            ("10-settings", "open-shift", "/settings", "h1"),
            ("11-user-management", "open-shift", "/users", "h1"),
            ("12-close-shift", "open-shift", "/close-shift", "h1")
        };

        foreach (var surface in surfaces)
        {
            await using var app = await WebViewApp.StartAsync(surface.Mode, surface.Route);
            await app.Page.SetViewportSizeAsync(1440, 900);
            await Expect(app.Page.Locator(surface.Ready).First).ToBeVisibleAsync();
            await app.CaptureAsync(surface.Name);
        }

        await using var menuApp = await WebViewApp.StartAsync("open-shift", "/menu-management");
        await menuApp.Page.SetViewportSizeAsync(1440, 900);
        await menuApp.Page.Locator("button[data-target='menu-product-editor']").First.ClickAsync();
        await Expect(menuApp.Page.Locator("dialog#menu-product-editor")).ToBeVisibleAsync();
        await menuApp.CaptureAsync("09-menu-product-editor");
    }
}
