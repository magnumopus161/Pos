using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

public sealed partial class WebViewLanTwoDeviceTests
{
    /// <summary>
    /// Independent-EDC ("Thẻ") checkout through the shared pages, and the authoritative split settlement at the API
    /// level. The shared page's split mode is cash + QR with provider verification, so it needs a PayOS provider the
    /// harness does not have; the prototype UI that used to drive the legacy split route is gone. The split money
    /// path is therefore proven on that same route directly, end to end, and the card path through the shared UI.
    /// </summary>
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task Windows_checkout_edc_and_split_commit_once_and_restart_recovers(bool split, bool loseResponse)
    {
        // Card arm: withhold the settle reply after commit, and (when losing the response) the receipt lookup too,
        // so the outcome is genuinely unknown and the shared reconcile surface is what recovers it.
        var serverArguments = split
            ? new List<string> { loseResponse ? "--e2e-lan-drop-first-checkout-response" : "--e2e-no-checkout-fault" }
            : loseResponse
                ? ["--e2e-lan-drop-first-settle-reply-after-commit", "--e2e-lan-drop-first-settle-receipt-response"]
                : ["--e2e-no-settle-fault"];
        await using var f = await PairFixture.CreateAsync(extraServerArguments: serverArguments);
        var client = await f.StartClientAsync();
        var bills = new SqliteOpenBillStore(f.Database);
        var tables = new SqliteDiningTableStore(f.Database);
        try
        {
            await PairFixture.AddItemToCartAsync(client.Page, CoffeeName);
            await PairFixture.SelectSharedTableAsync(client.Page, TableName(1));
            await PairFixture.SaveCurrentBillAsync(client);
            var saved = (await bills.ActiveAsync()).Single();
            if (split)
            {
                // The legacy split route owns the lock AND the session: opening the shared checkout first would
                // prepare a session, and the legacy tender is then refused with Conflict.
                Assert.That((await f.Api.LockBillAsync(new(Guid.NewGuid(), saved.Id, saved.Revision)))!.Outcome,
                    Is.EqualTo(LanBillLockOutcome.Applied));
            }
            else
            {
                await PairFixture.ReopenSalesPageAsync(client);
                await OpenBillCheckoutFromBillsAsync(client, saved.OrderCode);
            }
            var locked = (await bills.ActiveAsync()).Single();
            Assert.That(locked.State, Is.EqualTo(OpenBillState.PaymentInProgress));
            var total = locked.RestoreCart().Total;
            Assert.That(total, Is.GreaterThan(0m));

            if (split)
            {
                // Cash 10.000 + independent EDC for the rest, on the authoritative route. A withheld reply must not
                // settle twice, and the durable receipt must replay the same settlement.
                const decimal cash = 10_000m, tendered = 15_000m;
                var command = new LanCheckoutPaymentCommand(Guid.NewGuid(), locked.Id, locked.Revision,
                    new LanCheckoutTender(cash, tendered, total - cash, "EDC-E2E-SYNTHETIC"), ConfirmedIndependentEdc: true);
                var splitOrder = await SettleSplitAsync(f, command, total, cash, tendered, loseResponse);
                await AssertSplitLedgerAsync(f, splitOrder, cash, tendered);
                return;
            }

            // Shared checkout: "Thẻ" is the independent-EDC arm (default CardMode) with an operator-confirmed
            // reference; no provider is involved.
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Thẻ", Exact = true }).ClickAsync();
            await CheckoutFillAsync(client.Page, "#payment-reference", "EDC-E2E-SYNTHETIC");
            await client.Page.Locator("#payment-reference-confirmed").CheckAsync();
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true }).ClickAsync();

            if (loseResponse)
            {
                // The page must not claim success while the outcome is unknown, and it must offer the reconcile.
                await Assertions.Expect(client.Page.Locator("#checkout-unknown-outcome"))
                    .ToBeVisibleAsync(new() { Timeout = 120_000 });
                Assert.That(await client.Page.GetByText($"Đã thanh toán đơn {locked.OrderCode}", new() { Exact = false }).CountAsync(), Is.Zero);
                await client.RestartAsync(childArguments: [$"--lan-server={f.Origin}", $"--lan-cert-sha256={f.Pin}"]);
                await PairFixture.LoginClientUiAsync(client, "admin-e2e");
                // The durable intent is guaranteed here (both the reply and the receipt lookup were withheld), so the
                // prompt must appear: wait for it instead of treating a slow render as "nothing to reconcile".
                var banner = client.Page.Locator("#sales-unknown-payment");
                await banner.WaitForAsync(new() { Timeout = 45_000 });
                await client.Page.Locator("#sales-check-unknown-payment").ClickAsync();
                await Assertions.Expect(client.Page.Locator("#sales-paid-notice"))
                    .ToContainTextAsync(locked.OrderCode, new() { Timeout = 60_000 });
            }

            await WaitForPaidBillAsync(f, locked.Id);
            var orderCode = (await bills.FindAsync(locked.Id))!.OrderCode;
            var orders = new SqliteOrderStore(f.Database);
            var order = await WaitForOrderAsync(f.Database, orderCode, TimeSpan.FromSeconds(15));
            Assert.That(order, Is.Not.Null);
            Assert.That(order!.Total, Is.EqualTo(total));
            Assert.That(order.Payments.Single(p => p.Method == PaymentMethod.Card).Amount, Is.EqualTo(total));
            Assert.That(order.Payments.Any(p => p.Method == PaymentMethod.Cash), Is.False);
            var session = await orders.FindPaymentSessionAsync(order.Code);
            Assert.That(session!.Status, Is.EqualTo(PaymentSessionStatus.Paid));
            Assert.That(session.Lines.Single(p => p.Method == PaymentMethod.Card).Amount, Is.EqualTo(total));
            // One durable settlement receipt, one order, one session, and no cash effects for a card-only sale.
            Assert.That(Scalar<int>(f.Database,
                "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE 'prepared-settle.v1:%'"), Is.EqualTo(1));
            Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM orders WHERE Code = ?", order.Code), Is.EqualTo(1));
            Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM payment_sessions WHERE OrderCode = ?", order.Code), Is.EqualTo(1));
            Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?",
                order.Code, (int)CashMovementType.CashSale), Is.EqualTo(0));
            Assert.That((await tables.TablesAsync()).Single(table => table.Id == TableId(1)).Status,
                Is.EqualTo(DiningTableStatus.NeedsCleaning));
            // The committed settlement replays instead of settling again.
            var settleCommand = JsonSerializer.Deserialize<LanSettlePreparedCheckoutCommand>(Scalar<string>(f.Database,
                "SELECT CommandJson FROM lan_cash_payment_commands WHERE CommandJson LIKE 'prepared-settle.v1:%'")["prepared-settle.v1:".Length..],
                new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.That((await f.Api.FindPreparedCheckoutSettlementAsync(settleCommand))!.Outcome,
                Is.EqualTo(LanCashPaymentOutcome.Replayed));
            Assert.That(Scalar<int>(f.Database,
                "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE 'prepared-settle.v1:%'"), Is.EqualTo(1));

            // Restart: no stale recovery affordance, no double charge, and still no Client database.
            await client.RestartAsync(childArguments: [$"--lan-server={f.Origin}", $"--lan-cert-sha256={f.Pin}"]);
            await PairFixture.LoginClientUiAsync(client, "admin-e2e");
            await Assertions.Expect(client.Page.Locator("#sales-unknown-payment")).ToHaveCountAsync(0, new() { Timeout = 20_000 });
            Assert.That(await client.Page.Locator("#blazor-error-ui").IsVisibleAsync(), Is.False);
            Assert.That(Scalar<int>(f.Database,
                "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE 'prepared-settle.v1:%'"), Is.EqualTo(1));
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
        }
        catch
        {
            await client.CaptureAsync(split ? "lan-checkout-split-failure" : "lan-checkout-card-failure");
            throw;
        }
    }

    /// <summary>Sends the split tender on the authoritative route; a withheld reply must still settle exactly once.</summary>
    private static async Task<Order> SettleSplitAsync(PairFixture f, LanCheckoutPaymentCommand command, decimal total,
        decimal cash, decimal tendered, bool loseResponse)
    {
        if (loseResponse)
        {
            // The Server commits and then withholds the reply: the raw call cannot be awaited to completion.
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try { await f.Raw.PostAsJsonAsync("/api/v1/payments/checkout", command, cts.Token); }
            catch (OperationCanceledException) { }
            catch (HttpRequestException) { }
        }
        else
        {
            using var response = await f.Raw.PostAsJsonAsync("/api/v1/payments/checkout", command);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var result = JsonSerializer.Deserialize<LanCashPaymentResult>(await response.Content.ReadAsStringAsync(),
                new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
            Assert.That(result.Outcome, Is.EqualTo(LanCashPaymentOutcome.Applied));
        }
        var orderCode = (await new SqliteOpenBillStore(f.Database).FindAsync(command.BillId))!.OrderCode;
        var order = await WaitForOrderAsync(f.Database, orderCode, TimeSpan.FromSeconds(20));
        Assert.That(order, Is.Not.Null, "The split settlement must have committed on the Server.");
        // Replay returns the same receipt and never settles a second time.
        Assert.That((await f.Api.PayCheckoutAsync(command))!.Outcome, Is.EqualTo(LanCashPaymentOutcome.Replayed));
        Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM orders WHERE Code = ?", orderCode), Is.EqualTo(1));
        Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM lan_cash_payment_commands WHERE CommandJson LIKE 'checkout.v1:%'"), Is.EqualTo(1));
        Assert.That(order!.Total, Is.EqualTo(total));
        return order;
    }

    private static async Task AssertSplitLedgerAsync(PairFixture f, Order order, decimal cash, decimal tendered)
    {
        Assert.That(order.Payments.Single(p => p.Method == PaymentMethod.Card).Amount, Is.EqualTo(order.Total - cash));
        Assert.That(order.Payments.Where(p => p.Method == PaymentMethod.Cash).Sum(p => p.Amount), Is.EqualTo(cash));
        Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?",
            order.Code, (int)CashMovementType.CashSale), Is.EqualTo(1));
        Assert.That(Scalar<decimal>(f.Database, "SELECT SUM(Amount) FROM cash_movements WHERE OrderCode = ? AND Type = ?",
            order.Code, (int)CashMovementType.CashSale), Is.EqualTo(tendered));
        Assert.That(Scalar<int>(f.Database, "SELECT COUNT(*) FROM cash_movements WHERE OrderCode = ? AND Type = ?",
            order.Code, (int)CashMovementType.Change), Is.EqualTo(1));
        var session = await new SqliteOrderStore(f.Database).FindPaymentSessionAsync(order.Code);
        Assert.That(session!.Status, Is.EqualTo(PaymentSessionStatus.Paid));
        await Task.CompletedTask;
    }

    /// <summary>Moves the saved bill into the cart and opens the shared checkout (which locks the bill itself).</summary>
    private static async Task OpenBillCheckoutFromBillsAsync(WebViewApp client, string orderCode)
    {
        await client.Page.EvaluateAsync("() => Blazor.navigateTo('/bills')");
        var row = client.Page.Locator("[data-testid='open-bill']").Filter(new() { HasText = orderCode }).First;
        await row.WaitForAsync(new() { Timeout = 30_000 });
        await row.GetByRole(AriaRole.Button, new() { Name = "Chọn", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Mở bill bán hàng", Exact = true }).ClickAsync();
        await client.Page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = true }).ClickAsync();
        await client.Page.Locator("[data-checkout-stage='ready']").WaitForAsync(new() { Timeout = 45_000 });
    }

    private static async Task WaitForPaidBillAsync(PairFixture f, string billId)
    {
        var bills = new SqliteOpenBillStore(f.Database);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(40);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if ((await bills.FindAsync(billId))?.State == OpenBillState.Paid) return;
            await Task.Delay(150);
        }
        Assert.Fail("The shared checkout did not commit the bill as paid.");
    }

    private static async Task CheckoutFillAsync(IPage page, string selector, string value)
    {
        var input = page.Locator(selector);
        await input.FillAsync(value);
        await input.EvaluateAsync("(e, v) => { e.value = v; e.dispatchEvent(new Event('input', { bubbles: true })); e.dispatchEvent(new Event('change', { bubbles: true })); }", value);
        await input.BlurAsync();
    }
}
