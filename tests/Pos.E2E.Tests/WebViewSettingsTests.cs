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

    [Test]
    public async Task Xinvoice_credentials_are_saved_within_pos_and_survive_restart_without_redisplay()
    {
        await Start("open-shift", "/settings");
        await Page.Locator("#invoice-mode").SelectOptionAsync("Optional");
        await Page.Locator("#einvoice-provider").SelectOptionAsync("Xinvoice");
        await Page.GetByTestId("einvoice-credential-open").ClickAsync();
        await Page.GetByTestId("einvoice-client-id").FillAsync("e2e-client-id");
        await Page.GetByTestId("einvoice-client-secret").FillAsync("e2e-secret-value");
        await Page.GetByTestId("einvoice-credential-save").ClickAsync();
        await Expect(Page.GetByTestId("einvoice-credential-status")).ToContainTextAsync("Đã lưu bảo mật");
        await Expect(Page.GetByText("Đã lưu kết nối Xinvoice. Hãy kiểm tra trước khi phát hành.")).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/settings");
        await Page.Locator("#invoice-mode").SelectOptionAsync("Optional");
        await Page.Locator("#einvoice-provider").SelectOptionAsync("Xinvoice");
        await Expect(Page.GetByTestId("einvoice-credential-status")).ToContainTextAsync("Đã lưu bảo mật");
        await Page.GetByTestId("einvoice-credential-open").ClickAsync();
        await Expect(Page.GetByTestId("einvoice-client-id")).ToHaveValueAsync("");
        await Expect(Page.GetByTestId("einvoice-client-secret")).ToHaveValueAsync("");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Hủy", Exact = true }).ClickAsync();

        await Page.GetByTestId("einvoice-credential-delete").ClickAsync();
        await Expect(Page.GetByTestId("einvoice-credential-status")).ToContainTextAsync("Chưa cấu hình");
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

    [Test]
    public async Task Shift_editor_validates_time_and_overlap_without_partial_save()
    {
        await Start("open-shift", "/settings");
        var afternoon = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Ca chiều" });
        await afternoon.GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true }).ClickAsync();
        await Page.Locator("#shift-editor-start").FillAsync("");
        await Button("Lưu ca làm việc").ClickAsync();
        await Expect(Page.GetByText("Giờ ca phải có định dạng HH:mm.")).ToBeVisibleAsync();
        await Page.Locator("#shift-editor-start").FillAsync("13:30");
        await Button("Lưu ca làm việc").ClickAsync();
        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("chồng", System.Text.RegularExpressions.RegexOptions.IgnoreCase)).Last).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Hủy", Exact = true }).ClickAsync();

        await Button("Khôi phục mặc định").ClickAsync();
        await Expect(Page.GetByText("Đã khôi phục cấu hình ca mặc định.")).ToBeVisibleAsync();
        await Expect(afternoon).ToContainTextAsync("14:30 – 22:30");
    }

    [Test]
    public async Task Arbitrary_shift_can_be_added_reordered_and_removed_across_restart()
    {
        await Start("open-shift", "/settings");
        await Button("Thêm ca").ClickAsync();
        await Page.Locator("#shift-editor-code").FillAsync("lunch-custom");
        await Page.Locator("#shift-editor-name").FillAsync("Ca trưa tùy chỉnh");
        await Page.Locator("#shift-editor-start").FillAsync("10:00");
        await Page.Locator("#shift-editor-end").FillAsync("14:00");
        await Page.Locator("#shift-editor [role='switch']").ClickAsync();
        await Button("Lưu ca làm việc").ClickAsync();
        await Expect(Page.GetByText("Đã lưu ca Ca trưa tùy chỉnh.")).ToBeVisibleAsync();
        var custom = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Ca trưa tùy chỉnh" });
        await Expect(custom).ToContainTextAsync("Tạm ngưng");
        await custom.GetByRole(AriaRole.Button, new() { Name = "Đưa ca lên" }).ClickAsync();
        await Expect(Page.GetByText("Đã cập nhật thứ tự ca làm việc.")).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/settings");
        custom = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Ca trưa tùy chỉnh" });
        await Expect(custom).ToBeVisibleAsync();
        await custom.GetByRole(AriaRole.Button, new() { Name = "Xóa", Exact = true }).ClickAsync();
        await Expect(Page.GetByText("Đã xóa ca Ca trưa tùy chỉnh.")).ToBeVisibleAsync();
        await Expect(custom).ToHaveCountAsync(0);
    }

    [TestCase("58")]
    [TestCase("80")]
    public async Task Receipt_seller_validation_and_saved_configuration_survive_restart(string paperWidth)
    {
        await Start("open-shift", "/settings");
        await Page.Locator("#seller-name").FillAsync("   ");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Tên cửa hàng là bắt buộc trên hóa đơn.")).ToBeVisibleAsync();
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
    public async Task Integrated_edc_without_deployment_adapter_is_persisted_but_not_offered_as_automatic_checkout()
    {
        await Start();
        await CreateProduct();
        await Navigate("/settings");
        await Page.Locator("#edc-mode").SelectOptionAsync("Integrated");
        await Page.Locator("#payment-admin-password").FillAsync(Password);
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình thanh toán.")).ToBeVisibleAsync();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();

        await Expect(Button("Thẻ")).ToHaveCountAsync(0);
        await Expect(Page.GetByText("Thanh toán thẻ đang ở chế độ EDC tích hợp nhưng chưa có kết nối thiết bị.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Button("Tiền mặt")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Disabled_payment_method_is_absent_from_checkout()
    {
        await Start();
        await CreateProduct();
        await Navigate("/settings");
        var card = Page.Locator("[data-slot='field']").Filter(new() { Has = Page.Locator("label[for='payment-Card']") }).GetByRole(AriaRole.Switch);
        await card.UncheckAsync();
        await Page.Locator("#payment-admin-password").FillAsync(Password);
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình thanh toán.")).ToBeVisibleAsync();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Button("Tiền mặt")).ToBeVisibleAsync();
        await Expect(Button("Thẻ")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Feature_toggle_repeated_save_survives_restart_and_fails_closed_without_disabling_sales()
    {
        await Start("open-shift", "/settings");
        var backup = Page.GetByRole(AriaRole.Switch, new() { Name = "Bật sao lưu dữ liệu", Exact = true });
        await backup.UncheckAsync();

        // Repeated submission of the same complete settings state must remain an idempotent overwrite.
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.").Last).ToBeVisibleAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.").Last).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Sao lưu dữ liệu", Exact = true })).ToHaveCountAsync(0);

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/settings");
        backup = Page.GetByRole(AriaRole.Switch, new() { Name = "Bật sao lưu dữ liệu", Exact = true });
        await Expect(backup).Not.ToBeCheckedAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Sao lưu dữ liệu", Exact = true })).ToHaveCountAsync(0);

        await Navigate("/data-protection");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }
}
