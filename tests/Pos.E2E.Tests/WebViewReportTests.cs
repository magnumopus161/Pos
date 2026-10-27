using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewReportTests : WebViewFeatureFixture
{
    private ILocator Metric(string label) => Page.Locator("[data-slot='card']")
        .Filter(new() { Has = Page.GetByText(label, new() { Exact = true }) }).Locator("[data-slot='card-content'] p");

    [TestCase(false)][TestCase(true)]
    public async Task Report_reconciles_paid_totals_tax_product_employee_and_payment_lines_after_restart(bool split)
    {
        if (split)
        {
            await StartWithEnvironment("/menu-management", new Dictionary<string, string> { ["POS_E2E_PAYOS"] = "matched", ["POS_SPLIT_CASH_QR_ENABLED"] = "1" });
            await Navigate("/menu-management");
            await CreateProduct();
            await new SqliteSettingsStore(Path.Combine(App.DataDirectory, "pos.db3")).SetPaymentSettingsAsync(new PaymentSettings(
                QrEnabled: true, SplitCashQrEnabled: true, QrProvider: "PayOS",
                ProviderBankAccountId: "e2e-client",
                ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
                ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
            await Navigate("/");
            await AddToCart();
            await Button("Hoàn tất").ClickAsync();
            await Button("Kết hợp").ClickAsync();
            await Page.Locator("#cash-allocation").FillAsync("20000");
            await Page.Locator("#split-tendered").FillAsync("50000");
            await Button("Tạo QR phần còn lại").ClickAsync();
            await Button("Kiểm tra lại").ClickAsync();
            await Expect(Page.GetByText("PayOS đã xác minh giao dịch tự động.")).ToBeVisibleAsync();
            await Button("Xác nhận thanh toán").ClickAsync();
            await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        }
        else
        {
            await ArrangeCheckout();
            await PayCash();
        }
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/reports/daily");
        await Expect(Metric("Doanh thu thuần")).ToHaveTextAsync("54.000 ₫");
        await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
        await Expect(Metric("Trung bình / đơn")).ToHaveTextAsync("54.000 ₫");
        await Expect(Metric("VAT / thuế")).ToHaveTextAsync("4.000 ₫");
        var product = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = Product });
        await Expect(product.GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync("1");
        await Expect(product.GetByRole(AriaRole.Cell).Nth(3)).ToHaveTextAsync("50.000 ₫");
        var cash = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Tiền mặt" });
        await Expect(cash.GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync(split ? "20.000 ₫" : "54.000 ₫");
        if (split)
            await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Chuyển khoản QR" }).GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync("34.000 ₫");
        var employee = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Quản trị E2E" });
        await Expect(employee).ToContainTextAsync("Ca sáng");
        await Expect(employee.GetByRole(AriaRole.Cell).Nth(3)).ToHaveTextAsync("1");
        await Expect(employee.GetByRole(AriaRole.Cell).Last).ToHaveTextAsync("54.000 ₫");
        await Button("Làm mới").ClickAsync();
        await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
    }

    [TestCase("yesterday")][TestCase("shift")][TestCase("cashier")]
    public async Task Filters_exclude_unmatched_sales_and_can_restore_paid_report(string filter)
    {
        await ArrangeCheckout();
        await PayCash();
        await Navigate("/reports/daily");
        await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
        if (filter == "yesterday")
            await PickDate("daily-report-date", DateOnly.FromDateTime(DateTime.Today.AddDays(-1)));
        else if (filter == "shift")
            await Page.Locator("#daily-report-shift").SelectOptionAsync("afternoon");
        else
            await ChooseCombobox("daily-report-cashier", "Quản trị E2E");
        await Button("Áp dụng bộ lọc").ClickAsync();
        if (filter == "cashier") await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
        else
        {
            await Expect(Page.GetByText("Chưa có doanh thu", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(Metric("Doanh thu thuần")).ToHaveTextAsync("0 ₫");
            await Expect(Metric("VAT / thuế")).ToHaveTextAsync("0 ₫");
        }
        await PickDate("daily-report-date", DateOnly.FromDateTime(DateTime.Today));
        await Page.Locator("#daily-report-shift").SelectOptionAsync("all");
        await ChooseCombobox("daily-report-cashier", "Tất cả nhân viên");
        await Button("Áp dụng bộ lọc").ClickAsync();
        await Expect(Metric("Doanh thu thuần")).ToHaveTextAsync("54.000 ₫");
    }

    [Test]
    public async Task Option_snapshots_hourly_totals_range_and_csv_survive_restart()
    {
        await Start();
        await CreateProduct();
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Nhóm tùy chọn" }).ClickAsync();
        await Page.Locator("button[data-target='menu-option-group-editor']").First.ClickAsync();
        var editor = Dialog("menu-option-group-editor");
        await Page.Locator("#option-group-label").FillAsync("Topping báo cáo");
        await editor.Locator("input[id^='option-value-label-']").First.FillAsync("Trân châu");
        await editor.Locator("input[id^='option-value-price-']").First.FillAsync("5000");
        await Button(editor, "Lưu nhóm").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Button("Sửa món " + Product).ClickAsync();
        await Page.GetByLabel("Chọn nhóm tùy chọn để thêm vào món", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-option-group-list [data-slot='combobox-item']").Filter(new() { HasText = "Topping báo cáo" }).ClickAsync();
        await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
        await Navigate("/");
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product }).ClickAsync();
        var config = Dialog("product-configurator");
        await config.GetByRole(AriaRole.Button).Filter(new() { HasText = "Trân châu" }).ClickAsync();
        await Button(config, "Thêm vào giỏ").ClickAsync();
        await Expect(config).ToBeHiddenAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        await PayCash();
        await Navigate("/menu-management");
        await Button("Sửa món " + Product).ClickAsync();
        await Page.Locator("#product-name").FillAsync("Tên catalog đã đổi E2E");
        await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/reports/daily");
        await Page.SetViewportSizeAsync(390, 844);
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Báo cáo doanh thu cuối ngày", Exact = true })).ToBeVisibleAsync();
        Assert.That(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"), Is.True,
            "Báo cáo phải giữ nội dung trong viewport hẹp; bảng tự quản lý vùng cuộn của nó.");
        var product = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = Product });
        await Expect(product).ToHaveCountAsync(1);
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Tên catalog đã đổi E2E" })).ToHaveCountAsync(0);
        var option = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Topping báo cáo: Trân châu" });
        await Expect(option.GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync("1");
        await Expect(option.GetByRole(AriaRole.Cell).Nth(3)).ToHaveTextAsync("5.000 ₫");
        var hours = Page.Locator("[data-slot='card']").Filter(new() { Has = Page.GetByText("Giờ cao điểm", new() { Exact = true }) });
        await Expect(hours.GetByRole(AriaRole.Row).Last.GetByRole(AriaRole.Cell).Nth(1)).ToHaveTextAsync("1");
        await Expect(hours.GetByRole(AriaRole.Row).Last.GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync("59.400 ₫");
        await PickDate("daily-report-date", DateOnly.FromDateTime(DateTime.Today.AddDays(-1)));
        await PickDate("daily-report-end-date", DateOnly.FromDateTime(DateTime.Today));
        await Button("Áp dụng bộ lọc").ClickAsync();
        await Expect(Metric("Doanh thu thuần")).ToHaveTextAsync("59.400 ₫");
        await Page.Locator("#daily-report-product-sort").SelectOptionAsync("revenue");
        await Page.EvaluateAsync("() => { window.pos.downloadText = (name, text) => { window.__reportCsv = text; }; }");
        await Button("Xuất CSV").ClickAsync();
        await Page.WaitForFunctionAsync("() => window.__reportCsv?.includes('Topping báo cáo: Trân châu')");
        var csv = await Page.EvaluateAsync<string>("() => window.__reportCsv");
        Assert.That(csv, Does.Contain("Khung giờ").And.Contain("59400").And.Contain("Đến ngày"));
        await PickDate("daily-report-end-date", DateOnly.FromDateTime(DateTime.Today.AddDays(-2)));
        await Button("Áp dụng bộ lọc").ClickAsync();
        await Expect(Page.GetByText("Khoảng báo cáo không hợp lệ", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Button("Xuất CSV")).ToBeDisabledAsync();
    }

    [Test]
    public async Task Manual_discount_snapshot_appears_in_metrics_report_and_csv()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Giảm giá & khuyến mãi", Exact = true }).ClickAsync();
        await Page.Locator("#discount-reason").FillAsync("Khuyến mãi E2E");
        await Button(Dialog("discounts-promotions"), "Giảm 10%").ClickAsync();
        await Button(Dialog("discounts-promotions"), "Đóng").ClickAsync();
        await Button("Hoàn tất").ClickAsync();
        await PayCash();

        await Navigate("/reports/daily");
        await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
        await Expect(Metric("Doanh thu thuần")).ToHaveTextAsync("48.600 ₫");
        await Expect(Metric("Trung bình / đơn")).ToHaveTextAsync("48.600 ₫");
        var discount = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Giảm thủ công" });
        await Expect(discount.GetByRole(AriaRole.Cell).Nth(1)).ToHaveTextAsync("1");
        await Expect(discount.GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync("5.000 ₫");

        await Page.EvaluateAsync("() => { window.pos.downloadText = (name, text) => { window.__discountCsv = text; }; }");
        await Button("Xuất CSV").ClickAsync();
        await Page.WaitForFunctionAsync("() => window.__discountCsv?.includes('Giảm thủ công')");
        var csv = await Page.EvaluateAsync<string>("() => window.__discountCsv");
        Assert.That(csv, Does.Contain("\"Nguồn giảm giá\"").And.Contain("\"Giảm thủ công\",1,5000"));
    }

    [Test]
    public async Task Disabled_reports_module_survives_restart_denies_all_report_routes_and_keeps_sales_available()
    {
        await Start("open-shift", "/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật báo cáo / lịch sử / đơn hàng", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        foreach (var label in new[] { "Đơn hàng", "Lịch sử", "Báo cáo" })
            await Expect(Page.GetByRole(AriaRole.Link, new() { Name = label, Exact = true })).ToHaveCountAsync(0);

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/settings");
        await Expect(Page.GetByRole(AriaRole.Switch, new() { Name = "Bật báo cáo / lịch sử / đơn hàng", Exact = true })).Not.ToBeCheckedAsync();
        foreach (var route in new[] { "/orders", "/history", "/reports/daily" })
        {
            await Navigate(route);
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        }
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Repeated_refresh_and_csv_export_are_consistent_and_do_not_duplicate_paid_data()
    {
        await ArrangeCheckout();
        await PayCash();
        await Navigate("/reports/daily");
        await Page.EvaluateAsync("() => { window.__reportExports = []; window.pos.downloadText = (name, text) => window.__reportExports.push({ name, text }); }");

        await Button("Làm mới").ClickAsync();
        await Button("Làm mới").ClickAsync();
        await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
        await Expect(Metric("Doanh thu thuần")).ToHaveTextAsync("54.000 ₫");
        await Button("Xuất CSV").ClickAsync();
        await Button("Xuất CSV").ClickAsync();
        await Page.WaitForFunctionAsync("() => window.__reportExports.length === 2");
        var consistent = await Page.EvaluateAsync<bool>("() => window.__reportExports[0].text === window.__reportExports[1].text");
        Assert.That(consistent, Is.True, "Retrying a read-only export must reproduce the same snapshot.");
        await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
    }

    [Test]
    public async Task Report_date_picker_changes_the_report_and_prevents_future_selection()
    {
        await ArrangeCheckout();
        await PayCash();
        await Navigate("/reports/daily");
        await PickDate("daily-report-date", DateOnly.FromDateTime(DateTime.Today.AddDays(-1)));
        await Button("Áp dụng bộ lọc").ClickAsync();
        await Expect(Page.GetByText("Chưa có doanh thu", new() { Exact = true })).ToBeVisibleAsync();

        await Page.Locator("#daily-report-date").ClickAsync();
        var panel = Page.Locator("#daily-report-date-panel");
        var tomorrow = panel.Locator($"input[value='{DateTime.Today.AddDays(1):yyyy-MM-dd}']");
        if (await tomorrow.CountAsync() == 1) await Expect(tomorrow).ToBeDisabledAsync();
        else await Expect(panel.GetByRole(AriaRole.Button, new() { Name = "Tháng sau", Exact = true })).ToBeDisabledAsync();
        await Page.Keyboard.PressAsync("Escape");

        await PickDate("daily-report-date", DateOnly.FromDateTime(DateTime.Today));
        await Button("Áp dụng bộ lọc").ClickAsync();
        await Expect(Metric("Doanh thu thuần")).ToHaveTextAsync("54.000 ₫");
    }
}
