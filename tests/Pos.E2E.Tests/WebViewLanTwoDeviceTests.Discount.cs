using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

/// <summary>
/// A discount taken on the Client's shared sales page. The Client computes a provisional amount for display only; the
/// Server recomputes it from the intent when the bill is saved, and the amount the Server stored is the one that counts.
/// </summary>
public sealed partial class WebViewLanTwoDeviceTests
{
    [Test]
    [Category("LanDiscount")]
    public async Task Windows_client_applies_a_discount_through_the_shared_dialog_and_the_server_prices_it()
    {
        await using var f = await PairFixture.CreateAsync();
        var client = await f.StartClientAsync();
        try
        {
            // Two coffees at 30.000 each, then 10% off through the shared "Giảm giá & khuyến mãi" dialog.
            await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
            await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
            var trigger = client.Page.Locator("[data-target='discounts-promotions']");
            await Assertions.Expect(trigger).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await trigger.ClickAsync();

            var percent = client.Page.Locator("#discount-percent");
            await percent.WaitForAsync(new() { Timeout = 20_000 });
            await percent.FillAsync("10");
            await client.Page.Locator("#discount-reason").FillAsync("E2E khuyến mãi");
            // Two "Áp dụng" buttons exist (coupon and footer); the footer one is last in the shared dialog.
            var apply = client.Page.Locator("#discounts-promotions").GetByRole(AriaRole.Button, new() { Name = "Áp dụng", Exact = true }).Last;
            await Assertions.Expect(apply).ToBeEnabledAsync(new() { Timeout = 15_000 });
            await apply.ClickAsync();
            // The provisional Client-side discount is now in the cart: "Xóa giảm" only enables when one is applied.
            await Assertions.Expect(client.Page.Locator("#discounts-promotions")
                .GetByRole(AriaRole.Button, new() { Name = "Xóa giảm", Exact = true }))
                .ToBeEnabledAsync(new() { Timeout = 15_000 });

            await PairFixture.SaveCurrentBillAsync(client);

            // The Server priced it: 2 x 30.000 = 60.000, a 10% intent becomes 6.000, then 8% VAT on the net.
            var bills = new SqliteOpenBillStore(f.Database);
            var saved = (await bills.ActiveAsync()).Single();
            var adjustment = saved.RestoreCart().Adjustments.Single();
            Assert.That(adjustment.Source, Is.EqualTo(PriceAdjustmentSource.Manual));
            Assert.That(adjustment.Kind, Is.EqualTo(PriceAdjustmentKind.Percentage));
            Assert.That(adjustment.RequestedValue, Is.EqualTo(10m)); // the intent that travelled
            Assert.That(adjustment.Amount, Is.EqualTo(6_000m));      // the money the Server computed
            Assert.That(saved.RestoreCart().Total, Is.EqualTo(58_320m));
            // The Client adopted the Server's figures rather than its own: reopening the dialog shows the same amount.
            await PairFixture.ReopenSalesPageAsync(client);
            await Assertions.Expect(client.Page.Locator("[data-target='discounts-promotions']"))
                .ToContainTextAsync("6.000", new() { Timeout = 20_000 });
        }
        catch
        {
            await client.CaptureAsync("lan-discount-e2e-failure");
            throw;
        }
    }
}
