using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class LanCashPaymentTests
{
    [Theory]
    [InlineData(0, 0, 21600)]
    [InlineData(10000, 15000, 11600)]
    public async Task Checkout_card_and_split_commit_exact_receipt_and_only_cash_ledger_portion(int cash, int tendered, int card)
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-checkout-{Guid.NewGuid():N}.db");
        var (orders, bill) = await LockedPlainBillAsync(path, quantity: 1);
        var command = new LanCheckoutPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value,
            new(cash, tendered, card, " EDC-1 "), ConfirmedIndependentEdc: true);
        var result = await orders.PayCheckoutAsync(command, "cashier", "Cashier", "shift");
        Assert.Equal(LanCashPaymentOutcome.Applied, result.Outcome);
        Assert.Equal(21600m, result.Total);
        Assert.Equal((decimal)(tendered - cash), result.Change);
        var session = await orders.FindPaymentSessionAsync(result.OrderCode!);
        Assert.Equal(PaymentSessionStatus.Paid, session!.Status);
        Assert.Equal(21600m, session.PaidAmount);
        var cardLine = Assert.Single(session.Lines, line => line.Method == PaymentMethod.Card);
        Assert.Equal((decimal)card, cardLine.Amount);
        Assert.Equal("EDC-1", cardLine.Reference);
        Assert.Equal(PaymentConfirmationSource.Manual, cardLine.ConfirmationSource);
        var movements = await new SqliteCashLedgerStore(path).BySessionAsync("shift");
        Assert.Equal((decimal)tendered, movements.Where(m => m.Type == CashMovementType.CashSale).Sum(m => m.Amount));
        Assert.Equal((decimal)(tendered - cash), movements.Where(m => m.Type == CashMovementType.Change).Sum(m => m.Amount));
        Assert.Equal(result with { Outcome = LanCashPaymentOutcome.Replayed },
            await orders.PayCheckoutAsync(command, "cashier", "Cashier", "shift"));
        Assert.Equal(result with { Outcome = LanCashPaymentOutcome.Replayed },
            await orders.FindCheckoutPaymentAsync(command, "cashier", "shift"));
        Assert.Null(await orders.FindCheckoutPaymentAsync(command, "other", "shift"));
        Assert.Null(await orders.FindCheckoutPaymentAsync(command with { Tender = command.Tender with { CardReference = "EDC-2" } }, "cashier", "shift"));
        Assert.Null(await orders.FindCashPaymentAsync(new(command.CommandId, command.BillId, command.ExpectedBillRevision, tendered), "cashier", "shift"));
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent,
            (await orders.PayCheckoutAsync(command with { Tender = command.Tender with { CardReference = "EDC-2" } }, "cashier", "Cashier", "shift")).Outcome);
        Assert.Equal(OpenBillState.Paid, (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.State);
    }

    [Theory]
    [InlineData(OrderCommitFaultPoint.BeforeTransaction)]
    [InlineData(OrderCommitFaultPoint.WithinTransaction)]
    [InlineData(OrderCommitFaultPoint.AfterCommit)]
    public async Task Checkout_fault_recovery_keeps_one_payment_and_one_cash_portion(OrderCommitFaultPoint point)
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-checkout-fault-{Guid.NewGuid():N}.db");
        var (_, bill) = await LockedPlainBillAsync(path, quantity: 1);
        var command = new LanCheckoutPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value,
            new(10000, 15000, 11600, "EDC"), ConfirmedIndependentEdc: true);
        var orders = new SqliteOrderStore(path, new OneShotFault(point,
            point == OrderCommitFaultPoint.AfterCommit ? new TransientOrderCommitException("lost acknowledgement")
                : new InvalidOperationException("injected rollback")));
        if (point == OrderCommitFaultPoint.AfterCommit)
            Assert.Equal(LanCashPaymentOutcome.Replayed, (await orders.PayCheckoutAsync(command, "cashier", "Cashier", "shift")).Outcome);
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => orders.PayCheckoutAsync(command, "cashier", "Cashier", "shift"));
            Assert.Null(await new SqliteOrderStore(path).FindCheckoutPaymentAsync(command, "cashier", "shift"));
            Assert.Empty(await new SqliteCashLedgerStore(path).BySessionAsync("shift"));
        }
        var retry = await new SqliteOrderStore(path).PayCheckoutAsync(command, "cashier", "Cashier", "shift");
        Assert.Contains(retry.Outcome, new[] { LanCashPaymentOutcome.Applied, LanCashPaymentOutcome.Replayed });
        var session = await new SqliteOrderStore(path).FindPaymentSessionAsync(retry.OrderCode!);
        Assert.Equal(2, session!.Lines.Count);
        Assert.Equal(21600m, session.PaidAmount);
        Assert.Equal(2, (await new SqliteCashLedgerStore(path).BySessionAsync("shift")).Count);
    }

    [Fact]
    public async Task Checkout_wrong_allocation_creates_no_payment_receipt_or_cash()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-checkout-invalid-{Guid.NewGuid():N}.db");
        var (orders, bill) = await LockedPlainBillAsync(path, quantity: 1);
        var command = new LanCheckoutPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value,
            new(10000, 10000, 11000, "EDC"), ConfirmedIndependentEdc: true);
        Assert.Equal(LanCashPaymentOutcome.Invalid, (await orders.PayCheckoutAsync(command, "cashier", "Cashier", "shift")).Outcome);
        Assert.Null(await orders.FindCheckoutPaymentAsync(command, "cashier", "shift"));
        Assert.Empty(await new SqliteCashLedgerStore(path).BySessionAsync("shift"));
        Assert.Equal(OpenBillState.PaymentInProgress, (await new SqliteOpenBillStore(path).FindAsync(command.BillId))!.State);
    }

    [Fact]
    public async Task Cash_payment_commits_order_session_bill_table_cash_ledger_event_and_receipt_atomically()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-cash-{Guid.NewGuid():N}.db");
        var (orders, bill) = await LockedPlainBillAsync(path, quantity: 2);
        var command = new LanCashPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value, 50_000m);

        var result = await orders.PayCashAsync(command, "cashier", "Cashier", "shift");

        Assert.Equal(LanCashPaymentOutcome.Applied, result.Outcome);
        Assert.Equal(43_200m, result.Total);
        Assert.Equal(6_800m, result.Change);
        Assert.Equal(bill.BillId, result.BillId);
        Assert.Equal(3, result.BillRevision);
        Assert.Equal("table", result.TableId);
        Assert.False(string.IsNullOrWhiteSpace(result.PaymentSessionId));

        var storedBill = await new SqliteOpenBillStore(path).FindAsync(bill.BillId!);
        Assert.Equal(OpenBillState.Paid, storedBill!.State);
        Assert.Equal(3, storedBill.Revision);
        var table = (await new SqliteDiningTableStore(path).TablesAsync()).Single(item => item.Id == "table");
        Assert.Equal(DiningTableStatus.NeedsCleaning, table.Status);
        Assert.Equal(result.OrderCode, table.CurrentOrderCode);
        Assert.Equal(result.TableRevision, table.UpdatedAt!.Value.ToString("O"));
        var session = await orders.FindPaymentSessionAsync(result.OrderCode!);
        Assert.Equal(PaymentSessionStatus.Paid, session!.Status);
        Assert.Equal("cashier", session.CashierId);
        Assert.Equal("shift", session.WorkSessionId);
        var cashLine = Assert.Single(session.Lines);
        Assert.Equal(PaymentMethod.Cash, cashLine.Method);
        Assert.Equal(PaymentConfirmationSource.Cash, cashLine.ConfirmationSource);
        Assert.Equal(43_200m, cashLine.Amount);
        Assert.Equal(50_000m, cashLine.Tendered);
        Assert.Equal(6_800m, cashLine.Change);
        var movements = await new SqliteCashLedgerStore(path).BySessionAsync("shift");
        Assert.Single(movements, item => item.Type == CashMovementType.CashSale && item.Amount == 50_000m);
        Assert.Single(movements, item => item.Type == CashMovementType.Change && item.Amount == 6_800m);
        Assert.Contains((await new SqliteLanBillEventJournal(path).ReadAsync(null, 0)).Events,
            item => item.BillId == bill.BillId && item.Revision == 3 && item.Kind == "paid");

        Assert.Equal(result with { Outcome = LanCashPaymentOutcome.Replayed },
            await orders.PayCashAsync(command, "cashier", "Cashier", "shift"));
        Assert.Equal(result with { Outcome = LanCashPaymentOutcome.Replayed },
            await orders.FindCashPaymentAsync(command, "cashier", "shift"));
        Assert.Null(await orders.FindCashPaymentAsync(command with { Tendered = 43_200m }, "cashier", "shift"));
        Assert.Null(await orders.FindCashPaymentAsync(command, "other-cashier", "shift"));
        Assert.Null(await orders.FindCashPaymentAsync(command, "cashier", "other-shift"));
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent,
            (await orders.PayCashAsync(command with { Tendered = 43_200m }, "cashier", "Cashier", "shift")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent,
            (await orders.PayCashAsync(command, "other-cashier", "Other", "shift")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent,
            (await orders.PayCashAsync(command, "cashier", "Cashier", "other-shift")).Outcome);
        Assert.Equal(2, (await new SqliteCashLedgerStore(path).BySessionAsync("shift")).Count);
    }

    [Fact]
    public async Task Cash_payment_rejects_underpayment_changed_intent_stale_revision_and_concurrent_second_payment()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-cash-conflict-{Guid.NewGuid():N}.db");
        var (orders, bill) = await LockedPlainBillAsync(path, quantity: 1);

        var underpaid = await orders.PayCashAsync(new LanCashPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value, 21_000m),
            "cashier", "Cashier", "shift");
        Assert.Equal(LanCashPaymentOutcome.Invalid, underpaid.Outcome);
        Assert.Empty(await new SqliteCashLedgerStore(path).BySessionAsync("shift"));

        var stale = await orders.PayCashAsync(new LanCashPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value - 1, 20_000m),
            "cashier", "Cashier", "shift");
        Assert.Equal(LanCashPaymentOutcome.Conflict, stale.Outcome);
        Assert.Equal(bill.Revision, stale.BillRevision);

        var paid = await orders.PayCashAsync(new LanCashPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value, 21_600m),
            "cashier", "Cashier", "shift");
        Assert.Equal(LanCashPaymentOutcome.Applied, paid.Outcome);
        var second = await new SqliteOrderStore(path).PayCashAsync(new LanCashPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value, 21_600m),
            "cashier", "Cashier", "shift");
        Assert.Equal(LanCashPaymentOutcome.Conflict, second.Outcome);

        var changed = await orders.PayCashAsync(new LanCashPaymentCommand(paid.PaidAt!.Value == default ? Guid.NewGuid() : Guid.Parse("11111111-1111-1111-1111-111111111111"), bill.BillId!, bill.Revision!.Value, 21_600m),
            "cashier", "Cashier", "shift");
        Assert.NotEqual(LanCashPaymentOutcome.ChangedIntent, changed.Outcome); // sanity: new IDs are conflicts after payment, not replay.
    }

    [Theory]
    [InlineData(OrderCommitFaultPoint.BeforeTransaction)]
    [InlineData(OrderCommitFaultPoint.WithinTransaction)]
    [InlineData(OrderCommitFaultPoint.AfterCommit)]
    public async Task Cash_payment_commit_faults_do_not_duplicate_money_side_effects(OrderCommitFaultPoint point)
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-cash-fault-{point}-{Guid.NewGuid():N}.db");
        var (_, bill) = await LockedPlainBillAsync(path, quantity: 1);
        var command = new LanCashPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value, 25_000m);
        var fault = new OneShotFault(point, point == OrderCommitFaultPoint.AfterCommit
            ? new TransientOrderCommitException("lost acknowledgement")
            : new InvalidOperationException("injected rollback"));
        var orders = new SqliteOrderStore(path, fault);

        if (point == OrderCommitFaultPoint.AfterCommit)
        {
            var result = await orders.PayCashAsync(command, "cashier", "Cashier", "shift");
            Assert.Equal(LanCashPaymentOutcome.Replayed, result.Outcome);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => orders.PayCashAsync(command, "cashier", "Cashier", "shift"));
            var result = await new SqliteOrderStore(path).PayCashAsync(command, "cashier", "Cashier", "shift");
            Assert.Equal(LanCashPaymentOutcome.Applied, result.Outcome);
        }

        var movements = await new SqliteCashLedgerStore(path).BySessionAsync("shift");
        Assert.Single(movements, item => item.Type == CashMovementType.CashSale);
        Assert.Single(movements, item => item.Type == CashMovementType.Change);
        Assert.Single(await new SqliteOrderStore(path).ByDateAsync(DateOnly.FromDateTime(DateTime.Today)));
    }

    [Fact]
    public async Task Same_cash_command_id_with_changed_payload_actor_or_shift_is_rejected()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-cash-intent-{Guid.NewGuid():N}.db");
        var (orders, bill) = await LockedPlainBillAsync(path, quantity: 1);
        var command = new LanCashPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value, 21_600m, "An", "note");
        Assert.Equal(LanCashPaymentOutcome.Applied, (await orders.PayCashAsync(command, "cashier", "Cashier", "shift")).Outcome);

        Assert.Equal(LanCashPaymentOutcome.ChangedIntent,
            (await orders.PayCashAsync(command with { Tendered = 22_000m }, "cashier", "Cashier", "shift")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent,
            (await orders.PayCashAsync(command, "other", "Other", "shift")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent,
            (await orders.PayCashAsync(command, "cashier", "Cashier", "other-shift")).Outcome);
        Assert.Null(await orders.FindCashPaymentAsync(command with { Note = "changed" }, "cashier", "shift"));
    }

    [Fact]
    public async Task Concurrent_cash_and_edc_checkout_have_one_commit_and_no_loser_receipt()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-checkout-race-{Guid.NewGuid():N}.db");
        var (orders, bill) = await LockedPlainBillAsync(path, 1);
        var checkout = new LanCheckoutPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision!.Value,
            new(10000, 15000, 11600, "EDC-RACE"), ConfirmedIndependentEdc: true);
        var cash = new LanCashPaymentCommand(Guid.NewGuid(), bill.BillId!, bill.Revision.Value, 25000);
        var results = await Task.WhenAll(
            Task.Run(() => orders.PayCheckoutAsync(checkout, "cashier", "Cashier", "shift")),
            Task.Run(() => new SqliteOrderStore(path).PayCashAsync(cash, "cashier", "Cashier", "shift")));
        Assert.Single(results, r => r.Outcome == LanCashPaymentOutcome.Applied);
        Assert.Single(results, r => r.Outcome == LanCashPaymentOutcome.Conflict);
        if (results[0].Outcome == LanCashPaymentOutcome.Applied)
        {
            Assert.NotNull(await orders.FindCheckoutPaymentAsync(checkout, "cashier", "shift"));
            Assert.Null(await orders.FindCashPaymentAsync(cash, "cashier", "shift"));
        }
        else
        {
            Assert.Null(await orders.FindCheckoutPaymentAsync(checkout, "cashier", "shift"));
            Assert.NotNull(await orders.FindCashPaymentAsync(cash, "cashier", "shift"));
        }
        Assert.Single(await orders.ByDateAsync(DateOnly.FromDateTime(DateTime.Today)));
        var movements = await new SqliteCashLedgerStore(path).BySessionAsync("shift");
        Assert.Single(movements, m => m.Type == CashMovementType.CashSale);
        Assert.Single(movements, m => m.Type == CashMovementType.Change);
        Assert.Equal(DiningTableStatus.NeedsCleaning, (await new SqliteDiningTableStore(path).TablesAsync()).Single().Status);
    }

    private sealed class OneShotFault(OrderCommitFaultPoint point, Exception exception) : IOrderCommitFaultInjector
    {
        private int _fired;
        public void ThrowIfRequested(OrderCommitFaultPoint current)
        {
            if (current == point && Interlocked.Exchange(ref _fired, 1) == 0) throw exception;
        }
    }

    private static async Task<(SqliteOrderStore Orders, LanCreateBillResult Bill)> LockedPlainBillAsync(string path, int quantity)
    {
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
        await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
        var products = new SqliteProductStore(path);
        await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
        var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
        var bills = new SqliteOpenBillStore(path);
        var created = await bills.CreatePlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("tea", quantity)]),
            "cashier", "shift");
        Assert.Equal(LanCreateBillOutcome.Applied, created.Outcome);
        var locked = await bills.LockAsync(new LanLockBillCommand(Guid.NewGuid(), created.BillId!, created.Revision!.Value),
            "cashier", "shift");
        Assert.Equal(LanBillLockOutcome.Applied, locked.Outcome);
        return (new SqliteOrderStore(path), created with { Revision = locked.Revision });
    }
}
