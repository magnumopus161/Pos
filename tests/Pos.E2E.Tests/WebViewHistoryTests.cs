using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using System.Text.Json;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewHistoryTests : WebViewFeatureFixture
{
    [TestCase("/orders")][TestCase("/history")]
    public async Task Search_matches_code_cashier_and_product_and_clear_recovers(string route)
    {
        await ArrangeCheckout();
        var code = await PayCash();
        await Navigate(route);
        var search = Page.GetByRole(AriaRole.Textbox, new() { Name = route == "/orders" ? "Tìm đơn hàng" : "Tìm giao dịch", Exact = true });
        foreach (var query in new[] { "  " + code.ToLowerInvariant() + "  ", "trà ô long", "Quản trị E2E" })
        {
            await search.FillAsync(query);
            await Expect(Page.Locator($"button[data-target='{(route == "/orders" ? "order" : "history")}-{code}']")).ToBeVisibleAsync();
        }
        await search.FillAsync("<script>no-match-E2E</script>");
        await Expect(Button("Xóa bộ lọc")).ToBeVisibleAsync();
        await Button("Xóa bộ lọc").ClickAsync();
        await Expect(search).ToHaveValueAsync("");
        await Expect(Button("Trước")).ToBeDisabledAsync();
        await Expect(Button("Sau")).ToBeDisabledAsync();
    }

    [Test]
    public async Task Paid_order_detail_reprints_the_immutable_receipt_without_mutating_the_order()
    {
        await ArrangeCheckout();
        var code = await PayCash();
        var databasePath = Path.Combine(App.DataDirectory, "pos.db3");
        var receipts = new SqliteReceiptInvoiceStore(databasePath);
        var orders = new SqliteOrderStore(databasePath);
        var snapshotBefore = JsonSerializer.Serialize(await receipts.GetSnapshotAsync(code));
        var orderBefore = JsonSerializer.Serialize((await orders.ByDateAsync(DateOnly.FromDateTime(DateTime.Today))).Single(order => order.Code == code));
        var reprintsBefore = await receipts.ReprintCountAsync(code);

        await Navigate("/orders");
        await Page.Locator($"button[data-target='order-{code}']").ClickAsync();
        var detail = Dialog("order-" + code);
        await Expect(detail).ToContainTextAsync(Product);
        await Expect(detail.GetByRole(AriaRole.Region, new() { Name = "Tổng tiền hóa đơn" })).ToContainTextAsync("54.000 ₫");
        await detail.GetByRole(AriaRole.Button, new() { Name = "In lại hóa đơn" }).ClickAsync();
        for (var attempt = 0; attempt < 50 && await receipts.ReprintCountAsync(code) == reprintsBefore; attempt++)
            await Task.Delay(100);
        await Expect(detail.GetByRole(AriaRole.Status)).ToHaveTextAsync("Đã gửi máy in");

        var snapshotAfter = JsonSerializer.Serialize(await receipts.GetSnapshotAsync(code));
        var orderAfter = JsonSerializer.Serialize((await orders.ByDateAsync(DateOnly.FromDateTime(DateTime.Today))).Single(order => order.Code == code));
        var reprintsAfter = await receipts.ReprintCountAsync(code);
        var latestJob = await receipts.LatestPrintJobAsync(code);
        Assert.Multiple(() =>
        {
            Assert.That(snapshotAfter, Is.EqualTo(snapshotBefore));
            Assert.That(orderAfter, Is.EqualTo(orderBefore));
            Assert.That(reprintsAfter, Is.EqualTo(reprintsBefore + 1));
            Assert.That(latestJob?.Reason, Is.EqualTo(PrintJobReason.Reprint));
            Assert.That(latestJob?.State, Is.EqualTo(PrintJobState.Printed));
        });
    }

    [Test]
    public async Task Combined_history_filters_clear_to_defaults_but_keep_selected_date()
    {
        await ArrangeCheckout();
        var code = await PayCash();
        await Navigate("/history");
        await Button("Ngày trước").ClickAsync();
        var dateTrigger = Page.Locator("[data-purpose='history-filters'] [data-slot='button-group'] button").Nth(1);
        await Expect(dateTrigger).ToContainTextAsync(DateTime.Today.AddDays(-1).ToString("dd/MM/yyyy"));
        var selectedDateLabel = await dateTrigger.TextContentAsync();
        await Page.GetByRole(AriaRole.Textbox, new() { Name = "Tìm giao dịch", Exact = true }).FillAsync("no-match");
        await Expect(Button("Xóa bộ lọc")).ToBeVisibleAsync();
        await Page.GetByLabel("Lọc theo trạng thái", new() { Exact = true }).ClickAsync();
        await Page.Locator("#history-status-list [data-slot='combobox-item']").Filter(new() { HasText = "Đã hoàn tiền" }).ClickAsync();
        await Button("Xóa bộ lọc").ClickAsync();

        await Expect(Page.GetByRole(AriaRole.Textbox, new() { Name = "Tìm giao dịch", Exact = true })).ToHaveValueAsync("");
        await Expect(dateTrigger).ToContainTextAsync(selectedDateLabel!.Trim());
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(0);
        await Button("Ngày sau").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
    }

    [Test]
    public async Task History_calendar_selection_updates_the_visible_date_and_loaded_orders()
    {
        await ArrangeCheckout();
        var code = await PayCash();
        await Navigate("/history");

        await PickDate("history-date", DateOnly.FromDateTime(DateTime.Today.AddDays(-1)));
        await Expect(Page.Locator("#history-date")).ToContainTextAsync(DateTime.Today.AddDays(-1).ToString("dd/MM/yyyy"));
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(0);

        await PickDate("history-date", DateOnly.FromDateTime(DateTime.Today));
        await Expect(Page.Locator("#history-date")).ToContainTextAsync("Hôm nay");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
    }

    [Test]
    public async Task History_previous_day_is_empty_and_future_navigation_is_disabled()
    {
        await ArrangeCheckout();
        var code = await PayCash();
        await Navigate("/history");
        await Expect(Button("Ngày sau")).ToBeDisabledAsync();
        await Button("Ngày trước").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(0);
        await Expect(Button("Xuất báo cáo")).ToBeDisabledAsync();
        await Button("Ngày sau").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
        await Expect(Button("Ngày sau")).ToBeDisabledAsync();
        await Expect(Button("Xuất báo cáo")).ToBeEnabledAsync();
    }

    [TestCase("cancelled")][TestCase("refunded")]
    public async Task Status_filter_does_not_include_paid_orders_and_clear_restores_them(string status)
    {
        await ArrangeCheckout();
        var code = await PayCash();
        await Navigate("/history");
        await Page.GetByLabel("Lọc theo trạng thái", new() { Exact = true }).ClickAsync();
        await Page.Locator("#history-status-list [data-slot='combobox-item']").Filter(new() { HasText = status == "cancelled" ? "Đã hủy" : "Đã hoàn tiền" }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(0);
        await Button("Xóa bộ lọc").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
    }

    [Test]
    public async Task Paid_receipt_is_a_snapshot_not_current_catalog_price_or_name()
    {
        await ArrangeCheckout();
        var code = await PayCash();
        await Navigate("/menu-management");
        await Button("Sửa món " + Product).ClickAsync();
        await Page.Locator("#product-name").FillAsync("Tên đã sửa E2E");
        await Page.Locator("#product-price").FillAsync("99000");
        await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/history");
        await Page.Locator($"button[data-target='history-{code}']").ClickAsync();
        var receipt = Dialog("history-" + code);
        await Expect(receipt).ToContainTextAsync(Product);
        await Expect(receipt).Not.ToContainTextAsync("Tên đã sửa E2E");
        await Expect(receipt).ToContainTextAsync("50.000 ₫");
        await Expect(receipt.GetByRole(AriaRole.Region, new() { Name = "Tổng tiền hóa đơn" })).ToContainTextAsync("54.000 ₫");
        await Expect(receipt.GetByRole(AriaRole.Region, new() { Name = "Chi tiết thanh toán" })).ToContainTextAsync("54.000 ₫");
        await receipt.Locator("[data-slot='dialog-close']").First.ClickAsync();
        await Expect(receipt).ToBeHiddenAsync();
        await Expect(Page.Locator($"button[data-target='history-{code}']")).ToBeFocusedAsync();
    }

    [Test]
    public async Task Orders_pagination_has_no_duplicates_and_filter_resets_last_page()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        var codes = new HashSet<string>();
        for (var index = 0; index < 9; index++)
        {
            await AddToCart();
            await Button("Hoàn tất").ClickAsync();
            await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
            Assert.That(codes.Add(await PayCash()), Is.True, "Each sale must have a unique order code");
        }
        await Navigate("/orders");
        var details = Page.Locator("button[data-target^='order-']");
        await Expect(details).ToHaveCountAsync(8);
        var first = await details.EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('data-target').slice(6))");
        await Expect(Button("Trước")).ToBeDisabledAsync();
        await Button("Sau").ClickAsync();
        await Expect(details).ToHaveCountAsync(1);
        var last = await details.EvaluateAllAsync<string[]>("els => els.map(e => e.getAttribute('data-target').slice(6))");
        Assert.That(first.Concat(last), Is.EquivalentTo(codes));
        await Expect(Button("Sau")).ToBeDisabledAsync();
        await Page.GetByRole(AriaRole.Textbox, new() { Name = "Tìm đơn hàng", Exact = true }).FillAsync(first[0]);
        await Expect(details).ToHaveCountAsync(1);
        await Expect(details).ToHaveAttributeAsync("data-target", "order-" + first[0]);
        await Expect(Button("Trước")).ToBeDisabledAsync();
        await Button("Khác (0)").ClickAsync();
        await Expect(Button("Xóa bộ lọc")).ToBeVisibleAsync();
        await Button("Xóa bộ lọc").ClickAsync();
        await Expect(details).ToHaveCountAsync(8);
    }
}
