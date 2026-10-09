using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

/// <summary>
/// The operator's INTEGRATED-EDC flow on the SHARED checkout page against a real Server with the disposable synthetic
/// terminal adapter mounted. This is the sibling of the dynamic-QR scenario and it exercises the same settlement
/// transport with <see cref="LanSessionProviderKind.Edc"/>: the terminal is the authority on whether the card was
/// charged, the Server settles from the terminal's own confirmation, and the cashier never asserts that money moved.
/// Before the `ConfiguredLanClient` session-QR settlement delegation was added, this whole arm was dead - the call
/// silently returned null without an HTTP request.
/// </summary>
public sealed partial class WebViewLanTwoDeviceTests
{
    [Test]
    [Category("LanQrUi")]
    public async Task Windows_client_charges_the_integrated_terminal_and_the_server_commits_one_order()
    {
        await using var f = await PairFixture.CreateAsync(
            extraServerArguments: ["--e2e-lan-synthetic-providers"]);
        // The Server's own settings decide the payment mode; the terminal adapter comes from the E2E seam, because a
        // shop without a configured terminal must not offer automatic terminal checkout at all.
        await new SqliteSettingsStore(f.Database).SetPaymentSettingsAsync(new PaymentSettings(
            CardEnabled: true, CardMode: EdcMode.Integrated, QrEnabled: false));
        var client = await f.StartClientAsync();
        try
        {
            await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
            await PairFixture.SaveCurrentBillAsync(client);
            var bill = (await new SqliteOpenBillStore(f.Database).ActiveAsync()).Single();
            await PairFixture.ReopenSalesPageAsync(client);
            await OpenBillCheckoutFromBillsAsync(client, bill.OrderCode!);

            // "Thẻ" is the integrated-terminal arm: the amount is sent to the terminal, and only a terminal-confirmed
            // success may be recorded as paid.
            var cardMode = client.Page.GetByRole(AriaRole.Button, new() { Name = "Thẻ", Exact = true });
            await Assertions.Expect(cardMode).ToBeVisibleAsync(new() { Timeout = 45_000 });
            await cardMode.ClickAsync();
            await Assertions.Expect(client.Page.GetByText("EDC tích hợp", new() { Exact = false }).First)
                .ToBeVisibleAsync(new() { Timeout = 30_000 });
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Gửi sang EDC", Exact = true })
                .ClickAsync(new() { Timeout = 30_000 });

            // The synthetic terminal answers Succeeded in the create call, so the session becomes fully funded and the
            // cashier's confirmation is what settles it. Wait for the funded state instead of clicking blind.
            var confirm = client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true });
            await Assertions.Expect(confirm).ToBeEnabledAsync(new() { Timeout = 90_000 });
            await confirm.ClickAsync(new() { Timeout = 30_000 });

            var order = await WaitForOrderAsync(f.Database, bill.OrderCode!, TimeSpan.FromSeconds(60));
            Assert.That(order, Is.Not.Null, "the integrated-terminal settlement must commit the order");
            Assert.That(order!.Payments.Where(item => item.Method == PaymentMethod.Card).Sum(item => item.Amount),
                Is.EqualTo(order.Total), "the card payment must carry the whole bill");
            Assert.That(order.Payments.Any(item => item.Method == PaymentMethod.Cash), Is.False,
                "an integrated-terminal sale must not move cash");
            var orders = await new SqliteOrderStore(f.Database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
            Assert.That(orders, Has.Count.EqualTo(1), "a settlement must commit exactly one order");
            Assert.That(f.Count("cash_movements", "Type=?", (int)CashMovementType.CashSale), Is.Zero,
                "no cash-sale movement may be recorded for a terminal charge");

            // The settlement is durable: a restart must not charge or commit a second time.
            await client.RestartAsync(childArguments: [$"--lan-server={f.Origin}", $"--lan-cert-sha256={f.Pin}"]);
            await PairFixture.LoginClientUiAsync(client, "admin-e2e");
            var afterRestart = await new SqliteOrderStore(f.Database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
            Assert.That(afterRestart, Has.Count.EqualTo(1), "a restart must not duplicate the committed order");
        }
        catch
        {
            await client.CaptureAsync("lan-edc-ui-e2e-failure");
            throw;
        }
    }
}
