using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewSettingsTests : WebViewFeatureFixture
{
    [Test]
    public async Task Labels_use_the_shared_compact_typography_across_pages()
    {
        await Start("open-shift", "/settings");
        foreach (var route in new[] { "/settings", "/reports/daily", "/inventory", "/kitchen", "/menu-management" })
        {
            await Navigate(route);
            var labels = Page.Locator(":is([data-slot='field-label'], [data-slot='label'])");
            Assert.That(await labels.CountAsync(), Is.GreaterThan(0), $"No library labels found at {route}.");
            var sizes = await labels.EvaluateAllAsync<string[]>("elements => [...new Set(elements.map(element => getComputedStyle(element).fontSize))]");
            Assert.That(sizes, Is.EqualTo(new[] { "12px" }), $"Inconsistent label typography at {route}.");
            await Expect(Page.Locator("label:not([data-slot])")).ToHaveCountAsync(0);
        }
    }

    [TestCase("-0.01")][TestCase("100.01")][TestCase("")]
    public async Task Invalid_vat_is_rejected_without_overwriting_saved_value(string value)
    {
        await Start("open-shift", "/settings");
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("8");
        await Page.Locator("#vat-rate").FillAsync(value);
        await Button("Lưu VAT").ClickAsync();
        await Expect(Page.GetByText("VAT phải nằm trong khoảng từ 0 đến 100%.")).ToBeVisibleAsync();
        await Navigate("/orders");
        await Expect(Page.GetByText("Chưa có đơn hàng", new() { Exact = true })).ToBeVisibleAsync();
        await Navigate("/settings");
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync("8");
    }

    [TestCase("0")][TestCase("8.25")][TestCase("100")]
    public async Task Vat_boundaries_persist_across_process_restart(string value)
    {
        await Start("open-shift", "/settings");
        await Page.Locator("#vat-rate").FillAsync(value);
        await Button("Lưu VAT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu mức VAT cho toàn cửa hàng.")).ToBeVisibleAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/settings");
        await Expect(Page.Locator("#vat-rate")).ToHaveValueAsync(value);
    }

    [TestCase("25:00")][TestCase("6:30")][TestCase("")]
    public async Task Shift_time_requires_valid_HH_mm(string time)
    {
        await Start("open-shift", "/settings");
        await Page.Locator("input[id^='shift-start-']").First.FillAsync(time);
        await Button("Lưu ca làm việc").ClickAsync();
        await Expect(Page.GetByText("Giờ ca phải có định dạng HH:mm.")).ToBeVisibleAsync();
        await Button("Mặc định").ClickAsync();
        await Expect(Page.Locator("input[id^='shift-start-']").First).ToHaveValueAsync("06:30");
        await Expect(Page.GetByText("Đã lưu cấu hình ca làm việc.")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Overlapping_shifts_are_rejected_and_defaults_recover()
    {
        await Start("open-shift", "/settings");
        await Page.Locator("input[id^='shift-start-']").Nth(1).FillAsync("13:30");
        await Button("Lưu ca làm việc").ClickAsync();
        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("chồng", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).Last).ToBeVisibleAsync();
        await Button("Mặc định").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình ca làm việc.")).ToBeVisibleAsync();
        await Expect(Page.Locator("input[id^='shift-start-']").Nth(1)).ToHaveValueAsync("14:30");
    }

    [TestCase("58")]
    [TestCase("80")]
    public async Task Receipt_seller_validation_and_saved_configuration_survive_restart(string paperWidth)
    {
        await Start("open-shift", "/settings");
        await Page.Locator("#seller-name").FillAsync("   ");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Tên cửa hàng là bắt buộc để snapshot hóa đơn.")).ToBeVisibleAsync();
        await Page.Locator("#seller-name").FillAsync("Cửa hàng E2E");
        await Page.Locator("#seller-address").FillAsync("12 Nguyễn Huệ, Đà Nẵng");
        await Page.Locator("#seller-tax").FillAsync("0123456789");
        await Page.Locator("#paper-width").SelectOptionAsync(paperWidth);
        await Page.Locator("#invoice-mode").SelectOptionAsync("Optional");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình máy in & HĐĐT.")).ToBeVisibleAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/settings");
        await Expect(Page.Locator("#seller-name")).ToHaveValueAsync("Cửa hàng E2E");
        await Expect(Page.Locator("#seller-address")).ToHaveValueAsync("12 Nguyễn Huệ, Đà Nẵng");
        await Expect(Page.Locator("#seller-tax")).ToHaveValueAsync("0123456789");
        await Expect(Page.Locator("#paper-width")).ToHaveValueAsync(paperWidth);
        await Expect(Page.Locator("#invoice-mode")).ToHaveValueAsync("Optional");
    }

    [Test]
    public async Task File_preview_print_succeeds_and_unconfigured_drawer_reports_failure()
    {
        await Start("open-shift", "/settings");
        await Button("In thử").ClickAsync();
        await Expect(Page.GetByText("Đã tạo bản in thử file preview.")).ToBeVisibleAsync();
        await Button("Thử mở két").ClickAsync();
        await Expect(Page.GetByText("Không mở được két: Két tiền chưa được cấu hình.")).ToBeVisibleAsync();
        // This verifies development adapters, not physical receipt delivery or physical drawer motion.
    }

    [Test]
    public async Task Disabled_payment_method_is_absent_from_checkout()
    {
        await Start();
        await CreateProduct();
        await Navigate("/settings");
        var cash = Page.Locator("[data-slot='field']").Filter(new() { Has = Page.Locator("label[for='payment-Cash']") }).GetByRole(AriaRole.Switch);
        await cash.UncheckAsync();
        await Page.Locator("#qr-provider").FillAsync("VietQR E2E");
        await Page.Locator("#qr-account").FillAsync("123456789");
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình thanh toán.")).ToBeVisibleAsync();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Button("QR")).ToBeVisibleAsync();
        await Expect(Button("Tiền mặt")).ToHaveCountAsync(0);
    }
}
