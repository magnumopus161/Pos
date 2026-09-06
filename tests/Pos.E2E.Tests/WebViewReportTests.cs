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
