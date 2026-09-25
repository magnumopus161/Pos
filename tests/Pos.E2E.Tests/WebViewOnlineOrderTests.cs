using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

public sealed class WebViewOnlineOrderTests : WebViewFeatureFixture
{
    [Test]
    public async Task Mapping_exception_reprocess_kitchen_completion_and_channel_report_survive_real_webview_flow()
    {
        await Start("open-shift", "/online-orders");
        var database = Path.Combine(App.DataDirectory, "pos.db3");
        await new SqliteProductStore(database).SaveAsync(new Product("delivery-tea", "Trà delivery", 50_000m, "Nước"));
        await new SqliteSettingsStore(database).SetVatRateAsync(0.08m);
        await new SqliteKitchenTicketStore(database).SaveStationAsync(KitchenStation.Create("Bar online", isDefault: true));
        await Navigate("/orders");
        await Navigate("/online-orders");
        await Expect(Page.Locator("h1")).ToHaveTextAsync("Đơn online");

        await Button("Nhận đơn").ClickAsync();
        var import = Dialog("online-import");
        await import.Locator("#online-channel").FillAsync("partner-a");
        await import.Locator("#online-external-id").FillAsync("EXT-E2E-1");
        await import.Locator("#online-product-key").FillAsync("tea-external");
        await import.Locator("#online-payment-amount").FillAsync("54000");
        await import.Locator("#online-provider").FillAsync("Partner A");
        await import.Locator("#online-reference").FillAsync("PAY-E2E-1");
        await Button(import, "Đưa vào hàng chờ").ClickAsync();
        await Expect(import).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Đã nhận đơn vào hàng chờ" })).ToBeVisibleAsync();

        var row = Page.Locator("[data-online-order]").Filter(new() { HasText = "EXT-E2E-1" });
        await Expect(row).ToContainTextAsync("Cần xử lý");
        await Expect(row).ToContainTextAsync("Chưa mapping món");

        await new SqliteOnlineOrderStore(database).SaveMappingAsync(new("mapping-e2e", "PARTNER-A",
            CatalogMappingKind.Product, "tea-external", "delivery-tea", "Trà delivery", true, DateTimeOffset.UtcNow));
        await row.GetByRole(AriaRole.Button, new() { Name = "Kiểm tra lại", Exact = true }).ClickAsync();
        await Expect(row).ToHaveAttributeAsync("data-online-status", "Received");
        await Expect(row).ToContainTextAsync("54.000 ₫");
        await row.GetByRole(AriaRole.Button, new() { Name = "Gửi chế biến", Exact = true }).ClickAsync();
        await Expect(row).ToHaveAttributeAsync("data-online-status", "Preparing");
        await row.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
        await Expect(row).ToHaveAttributeAsync("data-online-status", "Completed");

        Order? paid = null;
        for (var attempt = 0; attempt < 30 && paid is null; attempt++)
        {
            var orders = await new SqliteOrderStore(database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
            paid = orders.FirstOrDefault(x => x.ExternalOrderId == "EXT-E2E-1");
            if (paid is null) await Task.Delay(100);
        }
        Assert.That(paid, Is.Not.Null, "Completed delivery order was not persisted before the UI reported completion.");
        Assert.That(paid!.Source, Is.EqualTo(OrderSource.Delivery));
        Assert.That(paid.Method, Is.EqualTo(PaymentMethod.ExternalOnline));

        await Navigate("/reports/daily");
        await Expect(Page.Locator("body")).ToContainTextAsync("Delivery · PARTNER-A");
        await Expect(Page.Locator("body")).ToContainTextAsync("Thanh toán online");
    }

    [Test]
    public async Task Import_boundaries_duplicate_delivery_and_cancel_are_safe_and_persist_after_restart()
    {
        await Start("open-shift", "/online-orders");
        var database = Path.Combine(App.DataDirectory, "pos.db3");
        await new SqliteProductStore(database).SaveAsync(new Product("delivery-safe", "Trà idempotent", 50_000m, "Nước"));
        await new SqliteSettingsStore(database).SetVatRateAsync(0m);
        var store = new SqliteOnlineOrderStore(database);
        await store.SaveMappingAsync(new("mapping-safe", "PARTNER-B", CatalogMappingKind.Product,
            "tea-safe", "delivery-safe", "Trà idempotent", true, DateTimeOffset.UtcNow));
        await Navigate("/online-orders");

        async Task OpenImportAsync(string quantity = "1", string amount = "50000")
        {
            await Button("Nhận đơn").ClickAsync();
            var dialog = Dialog("online-import");
            await dialog.Locator("#online-channel").FillAsync("partner-b");
            await dialog.Locator("#online-external-id").FillAsync("EXT-SAFE-1");
            await dialog.Locator("#online-product-key").FillAsync("tea-safe");
            await dialog.Locator("#online-quantity").FillAsync(quantity);
            await dialog.Locator("#online-payment-amount").FillAsync(amount);
            await dialog.Locator("#online-provider").FillAsync("Partner B");
            await dialog.Locator("#online-reference").FillAsync("PAY-SAFE-1");
        }

        foreach (var (quantity, amount, expected) in new[]
        {
            ("0", "50000", "Đơn online phải có 1–50 dòng và số lượng mỗi dòng từ 1–99."),
            ("100", "50000", "Đơn online phải có 1–50 dòng và số lượng mỗi dòng từ 1–99."),
            ("1", "-1", "Thanh toán online phải là số nguyên VND không âm.")
        })
        {
            await OpenImportAsync(quantity, amount);
            var dialog = Dialog("online-import");
            await Button(dialog, "Đưa vào hàng chờ").ClickAsync();
            await Expect(dialog.GetByText(expected, new() { Exact = true })).ToBeVisibleAsync();
            await dialog.Locator("[data-slot='dialog-close']").First.ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            Assert.That((await store.OrdersAsync()).Count, Is.Zero, "Invalid payload must not create a partial online order.");
        }

        await OpenImportAsync();
        await Button(Dialog("online-import"), "Đưa vào hàng chờ").ClickAsync();
        await Expect(Dialog("online-import")).ToBeHiddenAsync();
        Assert.That((await store.OrdersAsync()).Count, Is.EqualTo(1));

        await OpenImportAsync();
        await Button(Dialog("online-import"), "Đưa vào hàng chờ").ClickAsync();
        await Expect(Dialog("online-import")).ToBeHiddenAsync();
        Assert.That((await store.OrdersAsync()).Count, Is.EqualTo(1), "An identical provider retry must be idempotent.");

        await OpenImportAsync("2", "100000");
        var conflictDialog = Dialog("online-import");
        await Button(conflictDialog, "Đưa vào hàng chờ").ClickAsync();
        await Expect(conflictDialog.GetByText("Mã đơn ngoài đã tồn tại với nội dung khác.", new() { Exact = true })).ToBeVisibleAsync();
        await conflictDialog.Locator("[data-slot='dialog-close']").First.ClickAsync();

        var row = Page.Locator("[data-online-order]").Filter(new() { HasText = "EXT-SAFE-1" });
        await row.GetByRole(AriaRole.Button, new() { Name = "Hủy đơn", Exact = true }).ClickAsync();
        var cancel = Dialog("online-cancel");
        await cancel.Locator("#online-cancel-reason").FillAsync("x");
        await Button(cancel, "Xác nhận hủy").ClickAsync();
        await Expect(cancel.GetByText("Lý do hủy phải có 3–300 ký tự.", new() { Exact = true })).ToBeVisibleAsync();
        await cancel.Locator("#online-cancel-reason").FillAsync("Khách đã hủy trên provider");
        await Button(cancel, "Xác nhận hủy").ClickAsync();
        await Expect(row).ToHaveAttributeAsync("data-online-status", "Cancelled");

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/online-orders");
        await Expect(Page.Locator("[data-online-order]").Filter(new() { HasText = "EXT-SAFE-1" })).ToHaveAttributeAsync("data-online-status", "Cancelled");
        var persisted = (await new SqliteOnlineOrderStore(database).OrdersAsync()).Single();
        Assert.Multiple(() =>
        {
            Assert.That(persisted.Version, Is.EqualTo(2));
            Assert.That(persisted.CancelReason, Is.EqualTo("Khách đã hủy trên provider"));
        });
    }
}
