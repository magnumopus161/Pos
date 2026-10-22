using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

/// <summary>
/// The operator's CASH + QR SPLIT flow on the SHARED checkout page against a real Server with the disposable synthetic
/// PayOS adapter mounted. The cashier enters the cash part, the page asks the Server for a QR for exactly the rest, the
/// provider reports the money arrived, and only then may the order be completed. It exercises the same settlement
/// transport as the pure-QR and integrated-EDC scenarios, with a cash part, so the Server's exact-remaining gate and
/// the cash ledger are both proven through the shared UI rather than at the API level.
/// </summary>
public sealed partial class WebViewLanTwoDeviceTests
{
    [Test]
    [Category("LanQrUi")]
    public async Task Windows_client_splits_cash_and_qr_on_the_shared_checkout_and_commits_one_order()
    {
        await using var f = await PairFixture.CreateAsync(
            extraServerArguments: ["--e2e-lan-synthetic-providers"]);
        // Cash + QR needs cash, QR and the split switch together; the adapter comes from the E2E seam.
        await new SqliteSettingsStore(f.Database).SetPaymentSettingsAsync(new PaymentSettings(
            CashEnabled: true, QrEnabled: true, SplitCashQrEnabled: true, CardEnabled: false,
            ProviderBankAccountId: "e2e-client", ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
        var client = await f.StartClientAsync();
        try
        {
            await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
            await PairFixture.SaveCurrentBillAsync(client);
            var bill = (await new SqliteOpenBillStore(f.Database).ActiveAsync()).Single();
            await PairFixture.ReopenSalesPageAsync(client);
            await OpenBillCheckoutFromBillsAsync(client, bill.OrderCode!);

            var splitMode = client.Page.GetByRole(AriaRole.Button, new() { Name = "Kết hợp", Exact = true });
            await Assertions.Expect(splitMode).ToBeVisibleAsync(new() { Timeout = 45_000 });
            await splitMode.ClickAsync();

            const decimal cash = 10_000m, tendered = 15_000m;
            // The split fields bind on `change`, so fill and blur before reading any derived amount.
            await CheckoutFillAsync(client.Page, "#cash-allocation", cash.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
            await CheckoutFillAsync(client.Page, "#split-tendered", tendered.ToString("0", System.Globalization.CultureInfo.InvariantCulture));

            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Tạo QR phần còn lại", Exact = true })
                .ClickAsync(new() { Timeout = 30_000 });
            await Assertions.Expect(client.Page.Locator("[data-payment-qr]"))
                .ToBeVisibleAsync(new() { Timeout = 60_000 });

            // The page commits by itself once the provider has funded the QR part and the cash part still fits exactly;
            // confirm through the UI only if it is still offered.
            Pos.Core.Order? order = null;
            try { order = await WaitForOrderAsync(f.Database, bill.OrderCode!, TimeSpan.FromSeconds(20)); }
            catch (TimeoutException)
            {
                var confirm = client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true });
                await Assertions.Expect(confirm).ToBeEnabledAsync(new() { Timeout = 90_000 });
                await confirm.ClickAsync(new() { Timeout = 30_000 });
                order = await WaitForOrderAsync(f.Database, bill.OrderCode!, TimeSpan.FromSeconds(60));
            }
            Assert.That(order, Is.Not.Null, "the cash + QR split must commit the order");
            Assert.That(order!.Payments.Where(item => item.Method == PaymentMethod.QrTransfer).Sum(item => item.Amount),
                Is.EqualTo(order.Total - cash), "the QR part must carry exactly the remainder");
            Assert.That(order.Payments.Where(item => item.Method == PaymentMethod.Cash).Sum(item => item.Amount),
                Is.EqualTo(cash), "the cash part must be recorded as the entered allocation");
            Assert.That(order.Payments.Sum(item => item.Amount), Is.EqualTo(order.Total), "the parts must cover the bill");

            var orders = await new SqliteOrderStore(f.Database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
            Assert.That(orders, Has.Count.EqualTo(1), "a split settlement must commit exactly one order");
            Assert.That(f.Count("cash_movements", "Type=?", (int)CashMovementType.CashSale), Is.EqualTo(1),
                "the cash part must move the drawer exactly once");
            Assert.That(f.Count("cash_movements", "Type=?", (int)CashMovementType.Change), Is.EqualTo(1),
                "the change for the tendered cash must be recorded exactly once");
        }
        catch
        {
            await client.CaptureAsync("lan-split-ui-e2e-failure");
            throw;
        }
    }
}
