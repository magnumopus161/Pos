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

        var orders = await new SqliteOrderStore(database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
        var paid = orders.Single(x => x.ExternalOrderId == "EXT-E2E-1");
        Assert.That(paid.Source, Is.EqualTo(OrderSource.Delivery));
        Assert.That(paid.Method, Is.EqualTo(PaymentMethod.ExternalOnline));

        await Navigate("/reports/daily");
        await Expect(Page.Locator("body")).ToContainTextAsync("Delivery · PARTNER-A");
        await Expect(Page.Locator("body")).ToContainTextAsync("Thanh toán online");
    }
}
