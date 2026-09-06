using Microsoft.Playwright;
using NUnit.Framework;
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
        await ArrangeCheckout();
        if (split)
        {
            await Button("Kết hợp").ClickAsync();
            await Page.Locator("#cash-allocation").FillAsync("20000");
            await Page.Locator("#split-tendered").FillAsync("50000");
            await Page.Locator("#split-reference").FillAsync("REPORT-E2E");
            await Page.GetByRole(AriaRole.Checkbox).CheckAsync();
            await Button("Xác nhận thanh toán").ClickAsync();
            await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        }
        else await PayCash();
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
            await Page.Locator("#daily-report-date").FillAsync(DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"));
        else if (filter == "shift")
            await Page.Locator("select").Nth(0).SelectOptionAsync("afternoon");
        else
            await Page.Locator("select").Nth(1).SelectOptionAsync(new SelectOptionValue { Label = "Quản trị E2E" });
        await Button("Áp dụng bộ lọc").ClickAsync();
        if (filter == "cashier") await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("1");
        else
        {
            await Expect(Page.GetByText("Chưa có doanh thu", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(Metric("Doanh thu thuần")).ToHaveTextAsync("0 ₫");
            await Expect(Metric("VAT / thuế")).ToHaveTextAsync("0 ₫");
        }
        await Page.Locator("#daily-report-date").FillAsync(DateTime.Today.ToString("yyyy-MM-dd"));
        await Page.Locator("select").Nth(0).SelectOptionAsync("all");
        await Page.Locator("select").Nth(1).SelectOptionAsync("all");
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
        await Page.GetByLabel("Chọn nhóm tùy chọn để gán", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-option-group-list [data-slot='combobox-item']").Filter(new() { HasText = "Topping báo cáo" }).ClickAsync();
        await Button(Dialog("menu-product-editor"), "Gán nhóm").ClickAsync();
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
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/reports/daily");
        var option = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Topping báo cáo: Trân châu" });
        await Expect(option.GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync("1");
        await Expect(option.GetByRole(AriaRole.Cell).Nth(3)).ToHaveTextAsync("5.000 ₫");
        var hours = Page.Locator("[data-slot='card']").Filter(new() { Has = Page.GetByText("Giờ cao điểm", new() { Exact = true }) });
        await Expect(hours.GetByRole(AriaRole.Row).Last.GetByRole(AriaRole.Cell).Nth(1)).ToHaveTextAsync("1");
        await Expect(hours.GetByRole(AriaRole.Row).Last.GetByRole(AriaRole.Cell).Nth(2)).ToHaveTextAsync("59.400 ₫");
        await Page.Locator("#daily-report-date").FillAsync(DateTime.Today.AddDays(-1).ToString("yyyy-MM-dd"));
        await Page.Locator("#daily-report-end-date").FillAsync(DateTime.Today.ToString("yyyy-MM-dd"));
        await Button("Áp dụng bộ lọc").ClickAsync();
        await Expect(Metric("Doanh thu thuần")).ToHaveTextAsync("59.400 ₫");
        await Page.Locator("#daily-report-product-sort").SelectOptionAsync("revenue");
        await Page.EvaluateAsync("() => { window.pos.downloadText = (name, text) => { window.__reportCsv = text; }; }");
        await Button("Xuất CSV").ClickAsync();
        await Page.WaitForFunctionAsync("() => window.__reportCsv?.includes('Topping báo cáo: Trân châu')");
        var csv = await Page.EvaluateAsync<string>("() => window.__reportCsv");
        Assert.That(csv, Does.Contain("Khung giờ").And.Contain("59400").And.Contain("Đến ngày"));
        await Page.Locator("#daily-report-end-date").FillAsync(DateTime.Today.AddDays(-2).ToString("yyyy-MM-dd"));
        await Button("Áp dụng bộ lọc").ClickAsync();
        await Expect(Page.GetByText("Khoảng báo cáo không hợp lệ", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Button("Xuất CSV")).ToBeDisabledAsync();
    }

    [TestCase(false)][TestCase(true)]
    public async Task Invalid_report_date_shows_error_and_valid_date_recovers(bool future)
    {
        await Start(route: "/reports/daily");
        await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("0");
        await Page.Locator("#daily-report-date").FillAsync(future ? DateTime.Today.AddDays(1).ToString("yyyy-MM-dd") : "");
        await Button("Áp dụng bộ lọc").ClickAsync();
        await Expect(Page.GetByText("Ngày báo cáo không hợp lệ.", new() { Exact = false })).ToBeVisibleAsync();
        await Page.Locator("#daily-report-date").FillAsync(DateTime.Today.ToString("yyyy-MM-dd"));
        await Button("Áp dụng bộ lọc").ClickAsync();
        await Expect(Page.GetByText("Ngày báo cáo không hợp lệ.", new() { Exact = false })).ToBeHiddenAsync();
        await Expect(Metric("Đơn hoàn tất")).ToHaveTextAsync("0");
    }
}
