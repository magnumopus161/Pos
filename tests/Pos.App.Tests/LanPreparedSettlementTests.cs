using System.Text.Json;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.App.Tests;

/// <summary>Settlement of a session created by checkout preparation. Existing PayCash/PayCheckout must keep rejecting sessions.</summary>
public sealed class LanPreparedSettlementTests
{
    private const decimal Total = 54_000m; // 2 x (20,000 + 5,000 large) + 8% VAT

    private sealed record Fx(string Path, SqliteOpenBillStore Bills, SqliteOrderStore Orders,
        LanPrepareCheckoutCommand Prepare, LanCheckoutPreparationResult Prepared, bool DineIn);

    public sealed class SessionProbe
    {
        public string Id { get; set; } = "";
        public string SessionJson { get; set; } = "";
    }

    private sealed class OneShotFault(OrderCommitFaultPoint point, Exception exception) : IOrderCommitFaultInjector
    {
        private int _fired;
        public void ThrowIfRequested(OrderCommitFaultPoint current)
        {
            if (current == point && Interlocked.Exchange(ref _fired, 1) == 0) throw exception;
        }
    }

    private static async Task<Fx> Fixture(bool dineIn = false, IOrderCommitFaultInjector? fault = null)
    {
        var path = Path.Combine(Path.GetTempPath(), $"prepared-settle-{Guid.NewGuid():N}.db");
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
        await new SqliteOptionGroupStore(path).SaveAsync(new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0,
            Values: [new("large", "Large", 5_000m, 0)]));
        await new SqliteProductOptionAssignmentStore(path).SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
        await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
        var bills = new SqliteOpenBillStore(path);
        var draft = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 2, [new("size", "large")], "less ice")]);
        if (dineIn)
        {
            var tables = new SqliteDiningTableStore(path);
            await tables.SaveAreaAsync(new("area", "Area"));
            await tables.SaveTableAsync(new("table", "area", "Table"));
            var table = (await tables.TablesAsync()).Single();
            var id = Guid.NewGuid();
            var reserved = await new SqliteLanTableReservationStore(path).ReserveAsync(
                new(id, table.Id, table.UpdatedAt!.Value.ToString("O")), "actor", "shift");
            draft = draft with { TableId = table.Id, ExpectedTableRevision = reserved.TableRevision, ReservationId = id };
        }
        var saved = await bills.SaveDraftBillAsync(draft, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, saved.Outcome);
        var revision = dineIn ? (await new SqliteDiningTableStore(path).TablesAsync()).Single().UpdatedAt!.Value.ToString("O") : null;
        var prepare = new LanPrepareCheckoutCommand(Guid.NewGuid(), saved.BillId!, saved.Revision!.Value, dineIn ? "table" : null, revision);
        var prepared = await bills.PrepareCheckoutAsync(prepare, "actor", "Actor", "shift");
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared.Outcome);
        Assert.Equal(Total, prepared.Session!.Total);
        return new(path, bills, new SqliteOrderStore(path, fault), prepare, prepared, dineIn);
    }

    private static LanSettlePreparedCheckoutCommand Cash(Fx f, decimal tendered = 60_000m) => new(Guid.NewGuid(), f.Prepare.BillId,
        f.Prepared.BillRevision!.Value, f.Prepared.Session!.Id, f.Prepared.Session.Version,
        new(Total, tendered, 0m, null), "An", "table note");

    private static LanSettlePreparedCheckoutCommand Edc(Fx f, decimal cash = 14_000m, decimal tendered = 20_000m,
        string? reference = "EDC-1") => new(Guid.NewGuid(), f.Prepare.BillId, f.Prepared.BillRevision!.Value,
        f.Prepared.Session!.Id, f.Prepared.Session.Version, new(cash, tendered, Total - cash, reference),
        ConfirmedIndependentEdc: true);

    private static int Rows(string path, string table)
    {
        using var db = new SQLiteConnection(path);
        return db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) == 0
            ? 0 : db.ExecuteScalar<int>($"SELECT COUNT(*) FROM {table}");
    }

    /// <summary>Nothing financial changed: still the prepared PaymentInProgress bill/session, no order/ledger/receipt.</summary>
    private static async Task AssertUntouched(Fx f)
    {
        Assert.Equal(0, Rows(f.Path, "orders"));
        Assert.Equal(0, Rows(f.Path, "cash_movements"));
        Assert.Equal(0, Rows(f.Path, "lan_cash_payment_commands"));
        var bill = (await f.Bills.FindAsync(f.Prepare.BillId))!;
        Assert.Equal(OpenBillState.PaymentInProgress, bill.State);
        Assert.Equal(f.Prepared.BillRevision, bill.Revision);
        var session = (await f.Orders.FindPaymentSessionAsync(f.Prepared.OrderCode!))!;
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, session.Status);
        Assert.Equal(f.Prepared.Session!.Version, session.Version);
        Assert.Empty(session.Lines);
        if (f.DineIn)
            Assert.Equal(DiningTableStatus.AwaitingPayment, (await new SqliteDiningTableStore(f.Path).TablesAsync()).Single().Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cash_with_change_settles_the_stored_session_atomically(bool dineIn)
    {
        var f = await Fixture(dineIn);
        var command = Cash(f);
        var result = await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift");

        Assert.Equal(LanCashPaymentOutcome.Applied, result.Outcome);
        Assert.Equal(Total, result.Total);
        Assert.Equal(60_000m, result.Tendered);
        Assert.Equal(6_000m, result.Change);
        Assert.Equal(f.Prepared.BillRevision + 1, result.BillRevision);
        Assert.Equal(f.Prepared.Session!.Id, result.PaymentSessionId); // THAT session, not a new one
        Assert.Equal(f.Prepared.OrderCode, result.OrderCode);

        var session = (await f.Orders.FindPaymentSessionAsync(result.OrderCode!))!;
        Assert.Equal(1, Rows(f.Path, "payment_sessions"));
        Assert.Equal(f.Prepared.Session.Id, session.Id);
        Assert.Equal(PaymentSessionStatus.Paid, session.Status);
        Assert.Equal(f.Prepared.Session.Version + 1, session.Version);
        Assert.Equal("actor", session.CashierId);
        Assert.Equal("Actor", session.CashierName); // preserved from preparation, not rewritten
        var line = Assert.Single(session.Lines);
        Assert.Equal(PaymentMethod.Cash, line.Method);
        Assert.Equal(Total, line.Amount); // server total, not a client figure
        Assert.Equal(60_000m, line.Tendered);

        var order = Assert.Single(await f.Orders.ByDateAsync(DateOnly.FromDateTime(DateTime.Now)));
        Assert.Equal(Total, order.Total);
        Assert.Equal("An", order.Customer);
        Assert.Equal("table note", order.Note);
        var item = Assert.Single(order.Items);
        Assert.Equal("less ice", item.Note);
        Assert.Equal("large", Assert.Single(item.Options).ValueId);

        var bill = (await f.Bills.FindAsync(f.Prepare.BillId))!;
        Assert.Equal(OpenBillState.Paid, bill.State);
        Assert.Equal(result.BillRevision, bill.Revision);
        var ledger = await new SqliteCashLedgerStore(f.Path).BySessionAsync("shift");
        Assert.Single(ledger, m => m.Type == CashMovementType.CashSale && m.Amount == 60_000m);
        Assert.Single(ledger, m => m.Type == CashMovementType.Change && m.Amount == 6_000m);
        Assert.Equal(3, Rows(f.Path, "open_bill_audit")); // draft, prepared lock, paid
        Assert.Contains((await new SqliteLanBillEventJournal(f.Path).ReadAsync(null, 0)).Events,
            e => e.BillId == f.Prepare.BillId && e.Revision == result.BillRevision && e.Kind == "paid");
        Assert.Equal(1, Rows(f.Path, "lan_cash_payment_commands"));

        if (dineIn)
        {
            var table = (await new SqliteDiningTableStore(f.Path).TablesAsync()).Single();
            Assert.Equal(DiningTableStatus.NeedsCleaning, table.Status);
            Assert.Equal(f.Prepared.OrderCode, table.CurrentOrderCode);
            Assert.Equal(result.TableRevision, table.UpdatedAt!.Value.ToString("O"));
            Assert.NotEqual(f.Prepared.TableRevision, result.TableRevision);
            using var db = new SQLiteConnection(f.Path);
            Assert.Equal("table", result.TableId);
            Assert.True(db.ExecuteScalar<int>("SELECT COUNT(*) FROM dining_table_audit_events WHERE SourceOrderCode=?", result.OrderCode) >= 1);
        }
        else Assert.Null(result.TableId);
    }

    [Fact]
    public async Task Independent_edc_split_and_card_only_settle_with_only_cash_portion_in_ledger()
    {
        var split = await Fixture();
        var command = Edc(split);
        var result = await split.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift");
        Assert.Equal(LanCashPaymentOutcome.Applied, result.Outcome);
        Assert.Equal(6_000m, result.Change);
        var session = (await split.Orders.FindPaymentSessionAsync(result.OrderCode!))!;
        Assert.Equal(split.Prepared.Session!.Id, session.Id);
        Assert.Equal(PaymentSessionStatus.Paid, session.Status);
        Assert.Equal(split.Prepared.Session.Version + 2, session.Version); // one cash line + one card line
        var card = Assert.Single(session.Lines, line => line.Method == PaymentMethod.Card);
        Assert.Equal(40_000m, card.Amount);
        Assert.Equal("EDC-1", card.Reference);
        Assert.Equal(PaymentConfirmationSource.Manual, card.ConfirmationSource);
        var ledger = await new SqliteCashLedgerStore(split.Path).BySessionAsync("shift");
        Assert.Equal(20_000m, ledger.Where(m => m.Type == CashMovementType.CashSale).Sum(m => m.Amount));
        Assert.Equal(6_000m, ledger.Where(m => m.Type == CashMovementType.Change).Sum(m => m.Amount));

        var cardOnly = await Fixture();
        var cardCommand = Edc(cardOnly, cash: 0m, tendered: 0m, reference: " EDC-2 ");
        Assert.Equal(LanCashPaymentOutcome.Applied, (await cardOnly.Orders.SettlePreparedCheckoutAsync(cardCommand, "actor", "shift")).Outcome);
        Assert.Empty(await new SqliteCashLedgerStore(cardOnly.Path).BySessionAsync("shift"));
        var cardSession = (await cardOnly.Orders.FindPaymentSessionAsync(cardOnly.Prepared.OrderCode!))!;
        Assert.Equal("EDC-2", Assert.Single(cardSession.Lines).Reference); // trimmed operator reference, never a secret
    }

    [Theory]
    [InlineData("unconfirmed")]
    [InlineData("blank-reference")]
    [InlineData("whitespace-reference")]
    [InlineData("control-reference")]
    [InlineData("long-reference")]
    [InlineData("reference-without-card")]
    [InlineData("confirmation-without-card")]
    [InlineData("underpaid-cash")]
    [InlineData("tender-without-cash")]
    [InlineData("negative")]
    [InlineData("fractional")]
    [InlineData("zero")]
    [InlineData("bad-session-id")]
    [InlineData("empty-command-id")]
    [InlineData("untrimmed-bill-id")]
    [InlineData("long-note")]
    [InlineData("control-note")]
    public async Task Malformed_commands_are_rejected_before_database_work_and_persist_nothing(string kind)
    {
        var path = Path.Combine(Path.GetTempPath(), $"prepared-invalid-{Guid.NewGuid():N}.db");
        var valid = new LanSettlePreparedCheckoutCommand(Guid.NewGuid(), "bill", 2, Guid.NewGuid().ToString("N"), 1,
            new(14_000m, 20_000m, 40_000m, "EDC"), ConfirmedIndependentEdc: true);
        Assert.NotNull(LanPreparedSettlementValidation.Normalize(valid)); // control: the template itself is valid
        var cash = valid with { Tender = new(Total, Total, 0m, null), ConfirmedIndependentEdc = false };
        var command = kind switch
        {
            "unconfirmed" => valid with { ConfirmedIndependentEdc = false },
            "blank-reference" => valid with { Tender = valid.Tender with { CardReference = "" } },
            "whitespace-reference" => valid with { Tender = valid.Tender with { CardReference = "   " } },
            "control-reference" => valid with { Tender = valid.Tender with { CardReference = "A\u0001" } },
            "long-reference" => valid with { Tender = valid.Tender with { CardReference = new string('r', 129) } },
            "reference-without-card" => cash with { Tender = cash.Tender with { CardReference = "EDC" } },
            "confirmation-without-card" => cash with { ConfirmedIndependentEdc = true },
            "underpaid-cash" => valid with { Tender = valid.Tender with { CashTendered = 13_999m } },
            "tender-without-cash" => valid with { Tender = new(0m, 5m, Total, "EDC") },
            "negative" => valid with { Tender = new(-1m, 0m, Total + 1m, "EDC") },
            "fractional" => valid with { Tender = new(14_000.5m, 20_000m, 39_999.5m, "EDC") },
            "zero" => cash with { Tender = new(0m, 0m, 0m, null) },
            "bad-session-id" => valid with { SessionId = "not-a-session" },
            "empty-command-id" => valid with { CommandId = Guid.Empty },
            "untrimmed-bill-id" => valid with { BillId = " bill" },
            "long-note" => valid with { Note = new string('n', 501) },
            _ => valid with { Note = "bad\u0001note" }
        };
        Assert.Null(LanPreparedSettlementValidation.Normalize(command));
        var store = new SqliteOrderStore(path);
        Assert.Equal(LanCashPaymentOutcome.Invalid, (await store.SettlePreparedCheckoutAsync(command, "actor", "shift")).Outcome);
        Assert.Null(await store.FindPreparedCheckoutSettlementAsync(command, "actor", "shift"));
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" actor")]
    public async Task Invalid_bearer_identity_is_rejected_before_database_work(string actor)
    {
        var path = Path.Combine(Path.GetTempPath(), $"prepared-identity-{Guid.NewGuid():N}.db");
        var command = new LanSettlePreparedCheckoutCommand(Guid.NewGuid(), "bill", 2, Guid.NewGuid().ToString("N"), 1,
            new(Total, Total, 0m, null));
        Assert.Equal(LanCashPaymentOutcome.Invalid, (await new SqliteOrderStore(path).SettlePreparedCheckoutAsync(command, actor, "shift")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.Invalid, (await new SqliteOrderStore(path).SettlePreparedCheckoutAsync(command, "actor", "")).Outcome);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Allocation_that_does_not_equal_the_stored_total_is_invalid_and_never_trusts_the_client()
    {
        var f = await Fixture();
        foreach (var tender in new LanCheckoutTender[]
        {
            new(Total - 1m, Total, 0m, null),      // short
            new(Total + 1m, Total + 1m, 0m, null), // over
            new(10_000m, 10_000m, 40_000m, "EDC") // card part does not complete the stored total
        })
        {
            var command = Cash(f) with { Tender = tender, ConfirmedIndependentEdc = tender.CardAmount > 0 };
            Assert.Equal(LanCashPaymentOutcome.Invalid, (await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift")).Outcome);
        }
        await AssertUntouched(f);
    }

    [Fact]
    public async Task Exact_replay_returns_the_original_receipt_without_a_second_order_or_ledger_effect()
    {
        var f = await Fixture(true);
        var command = Cash(f);
        var applied = await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift");
        var counts = Snapshot(f.Path);

        var replay = await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift");
        Assert.Equal(applied with { Outcome = LanCashPaymentOutcome.Replayed }, replay);
        var restarted = new SqliteOrderStore(f.Path);
        Assert.Equal(replay, await restarted.SettlePreparedCheckoutAsync(command, "actor", "shift"));
        Assert.Equal(replay, await restarted.FindPreparedCheckoutSettlementAsync(command, "actor", "shift"));
        Assert.Equal(counts, Snapshot(f.Path));
        Assert.Single(await f.Orders.ByDateAsync(DateOnly.FromDateTime(DateTime.Now)));
        Assert.Equal(2, (await new SqliteCashLedgerStore(f.Path).BySessionAsync("shift")).Count);
    }

    private static string Snapshot(string path) => string.Join(',', new[]
    {
        "orders", "payment_sessions", "cash_movements", "open_bill_audit", "lan_bill_events", "lan_workspace_events",
        "lan_cash_payment_commands", "dining_table_audit_events"
    }.Select(table => Rows(path, table)));

    [Fact]
    public async Task Receipt_lookup_is_exact_and_read_only()
    {
        var f = await Fixture();
        var command = Cash(f);
        Assert.Null(await f.Orders.FindPreparedCheckoutSettlementAsync(command, "actor", "shift")); // unresolved, not rejected
        await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift");
        Assert.NotNull(await f.Orders.FindPreparedCheckoutSettlementAsync(command, "actor", "shift"));
        Assert.Null(await f.Orders.FindPreparedCheckoutSettlementAsync(command, "other", "shift"));
        Assert.Null(await f.Orders.FindPreparedCheckoutSettlementAsync(command, "actor", "other"));
        Assert.Null(await f.Orders.FindPreparedCheckoutSettlementAsync(command with { Note = "changed" }, "actor", "shift"));
        Assert.Null(await f.Orders.FindPreparedCheckoutSettlementAsync(command with { ExpectedSessionVersion = 5 }, "actor", "shift"));
        Assert.Null(await f.Orders.FindCashPaymentAsync(new(command.CommandId, command.BillId, command.ExpectedBillRevision, 60_000m, "An", "table note"), "actor", "shift"));

        var missing = Path.Combine(Path.GetTempPath(), $"prepared-missing-{Guid.NewGuid():N}.db");
        Assert.Null(await new SqliteOrderStore(missing).FindPreparedCheckoutSettlementAsync(command, "actor", "shift"));
        Assert.False(File.Exists(missing));
        using (var db = new SQLiteConnection(missing)) db.Execute("CREATE TABLE sentinel(Id TEXT)");
        Assert.Null(await new SqliteOrderStore(missing).FindPreparedCheckoutSettlementAsync(command, "actor", "shift"));
        using var check = new SQLiteConnection(missing);
        Assert.Equal(1, check.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table'"));
    }

    [Theory]
    [InlineData("tender")]
    [InlineData("actor")]
    [InlineData("shift")]
    [InlineData("note")]
    [InlineData("session-version")]
    public async Task Changed_intent_for_a_used_command_id_is_rejected_before_any_cas(string change)
    {
        var f = await Fixture();
        var command = Cash(f);
        Assert.Equal(LanCashPaymentOutcome.Applied, (await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift")).Outcome);
        var before = Snapshot(f.Path);
        var (changed, actor, shift) = change switch
        {
            "tender" => (command with { Tender = command.Tender with { CashTendered = 54_000m } }, "actor", "shift"),
            "actor" => (command, "other", "shift"),
            "shift" => (command, "actor", "other"),
            "note" => (command with { Note = "other" }, "actor", "shift"),
            _ => (command with { ExpectedSessionVersion = 2 }, "actor", "shift")
        };
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent, (await f.Orders.SettlePreparedCheckoutAsync(changed, actor, shift)).Outcome);
        Assert.Equal(before, Snapshot(f.Path));
    }

    [Fact]
    public async Task Command_ids_cannot_cross_between_receipt_types()
    {
        var f = await Fixture();
        // Same UUID as the preparation receipt.
        var asPrepare = Cash(f) with { CommandId = f.Prepare.CommandId };
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent, (await f.Orders.SettlePreparedCheckoutAsync(asPrepare, "actor", "shift")).Outcome);
        await AssertUntouched(f);

        // Same UUID as an existing cash receipt on another prepared bill (different store state).
        var g = await Fixture();
        var settled = Cash(g);
        await g.Orders.SettlePreparedCheckoutAsync(settled, "actor", "shift");
        var asCash = new LanCashPaymentCommand(settled.CommandId, settled.BillId, settled.ExpectedBillRevision, 60_000m, "An", "table note");
        Assert.Equal(LanCashPaymentOutcome.ChangedIntent, (await g.Orders.PayCashAsync(asCash, "actor", "Actor", "shift")).Outcome);
        Assert.Null(await g.Orders.FindCashPaymentAsync(asCash, "actor", "shift"));
    }

    [Theory]
    [InlineData("other-actor")]
    [InlineData("other-shift")]
    [InlineData("stale-session-version")]
    [InlineData("future-session-version")]
    [InlineData("unknown-session-id")]
    [InlineData("stale-bill-revision")]
    [InlineData("unknown-bill")]
    public async Task Ownership_and_cas_mismatches_conflict_without_mutation_or_receipt(string kind)
    {
        var f = await Fixture(true);
        var command = Cash(f);
        var (actor, shift) = ("actor", "shift");
        switch (kind)
        {
            case "other-actor": actor = "actor2"; break;
            case "other-shift": shift = "shift2"; break;
            case "stale-session-version": command = command with { ExpectedSessionVersion = 2 }; break;
            case "future-session-version": command = command with { ExpectedSessionVersion = command.ExpectedSessionVersion + 5 }; break;
            case "unknown-session-id": command = command with { SessionId = Guid.NewGuid().ToString("N") }; break;
            case "stale-bill-revision": command = command with { ExpectedBillRevision = command.ExpectedBillRevision - 1 }; break;
            default: command = command with { BillId = "missing" }; break;
        }
        var result = await f.Orders.SettlePreparedCheckoutAsync(command, actor, shift);
        Assert.Equal(kind == "unknown-bill" ? LanCashPaymentOutcome.Missing : LanCashPaymentOutcome.Conflict, result.Outcome);
        await AssertUntouched(f);
    }

    [Theory]
    [InlineData("snapshot-key")]
    [InlineData("session-total")]
    [InlineData("session-status-json")]
    [InlineData("session-status-row")]
    [InlineData("session-has-line")]
    [InlineData("corrupt-json")]
    [InlineData("product-price")]
    [InlineData("product-archived")]
    [InlineData("option-price")]
    [InlineData("option-archived")]
    [InlineData("option-assignment-removed")]
    [InlineData("table-status")]
    [InlineData("table-owner")]
    [InlineData("area-archived")]
    [InlineData("inventory-policy")]
    public async Task Stored_session_snapshot_or_bill_drift_fails_closed(string kind)
    {
        var f = await Fixture(true);
        var command = Cash(f);
        using (var db = new SQLiteConnection(f.Path))
        {
            var row = db.Query<SessionProbe>("SELECT Id, SessionJson FROM payment_sessions").Single();
            var session = JsonSerializer.Deserialize<PaymentSession>(row.SessionJson)!;
            void Save(PaymentSession changed) => db.Execute("UPDATE payment_sessions SET SessionJson=? WHERE Id=?",
                JsonSerializer.Serialize(changed), row.Id);
            switch (kind)
            {
                case "snapshot-key": Save(session with { SnapshotKey = "tampered" }); break;
                case "session-total": Save(session with { Total = Total - 1_000m }); break;
                case "session-status-json": Save(session with { Status = PaymentSessionStatus.PartiallyPaid }); break;
                case "session-status-row": db.Execute("UPDATE payment_sessions SET Status=?", (int)PaymentSessionStatus.PartiallyPaid); break;
                case "session-has-line":
                    Save(session.AddSucceededCash(1_000m, 1_000m, DateTimeOffset.Now) with { Status = PaymentSessionStatus.AwaitingPayment, Version = 1 });
                    break;
                case "corrupt-json": db.Execute("UPDATE payment_sessions SET SessionJson='{bad'"); break;
                case "product-price": db.Execute("UPDATE products SET Price=21000 WHERE Id='tea'"); break;
                case "product-archived": db.Execute("UPDATE products SET IsArchived=1 WHERE Id='tea'"); break;
                case "option-price": db.Execute("UPDATE option_values SET PriceAdjustment=9000"); break;
                case "option-archived": db.Execute("UPDATE option_values SET IsArchived=1"); break;
                case "option-assignment-removed": db.Execute("DELETE FROM product_option_assignments"); break;
                case "table-status": db.Execute("UPDATE dining_tables SET Status=?", (int)DiningTableStatus.Available); break;
                case "table-owner": db.Execute("UPDATE dining_tables SET CurrentOrderCode='other'"); break;
                case "area-archived": db.Execute("UPDATE dining_areas SET IsArchived=1"); break;
                default:
                    db.Execute("INSERT OR REPLACE INTO settings(Key,StringValue) VALUES('feature-toggles',?)",
                        JsonSerializer.Serialize(new FeatureToggleSettings(InventoryEnabled: true)));
                    break;
            }
        }
        var result = await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift");
        Assert.Equal(LanCashPaymentOutcome.Conflict, result.Outcome);
        Assert.Equal(0, Rows(f.Path, "orders"));
        Assert.Equal(0, Rows(f.Path, "cash_movements"));
        Assert.Equal(0, Rows(f.Path, "lan_cash_payment_commands"));
        Assert.Equal(OpenBillState.PaymentInProgress, (await f.Bills.FindAsync(f.Prepare.BillId))!.State);
    }

    [Fact]
    public async Task Released_or_closed_bill_cannot_be_settled_and_a_paid_bill_conflicts_for_new_commands()
    {
        var released = await Fixture(true);
        var command = Cash(released);
        var release = await released.Bills.ReleasePaymentAsync(new LanReleasePaymentCommand(Guid.NewGuid(), released.Prepare.BillId,
            released.Prepared.BillRevision!.Value, released.Prepared.TableId, released.Prepared.TableRevision), "actor", "shift");
        Assert.Equal(LanReleasePaymentOutcome.Applied, release.Outcome);
        Assert.Equal(LanCashPaymentOutcome.Conflict, (await released.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift")).Outcome);
        Assert.Equal(0, Rows(released.Path, "orders"));
        Assert.Equal(0, Rows(released.Path, "lan_cash_payment_commands"));

        var closed = await Fixture();
        using (var db = new SQLiteConnection(closed.Path))
            db.Execute("UPDATE open_bills SET State=?", (int)OpenBillState.Voided);
        Assert.Equal(LanCashPaymentOutcome.Conflict, (await closed.Orders.SettlePreparedCheckoutAsync(Cash(closed), "actor", "shift")).Outcome);
        Assert.Equal(0, Rows(closed.Path, "orders"));

        var paid = await Fixture();
        var first = Cash(paid);
        Assert.Equal(LanCashPaymentOutcome.Applied, (await paid.Orders.SettlePreparedCheckoutAsync(first, "actor", "shift")).Outcome);
        var second = first with { CommandId = Guid.NewGuid() };
        Assert.Equal(LanCashPaymentOutcome.Conflict, (await paid.Orders.SettlePreparedCheckoutAsync(second, "actor", "shift")).Outcome);
        Assert.Null(await paid.Orders.FindPreparedCheckoutSettlementAsync(second, "actor", "shift"));
        Assert.Equal(1, Rows(paid.Path, "orders"));
        Assert.Equal(1, Rows(paid.Path, "lan_cash_payment_commands"));
    }

    [Fact]
    public async Task Existing_cash_and_checkout_paths_still_reject_a_prepared_session()
    {
        var f = await Fixture(true);
        var revision = f.Prepared.BillRevision!.Value;
        Assert.Equal(LanCashPaymentOutcome.Conflict,
            (await f.Orders.PayCashAsync(new(Guid.NewGuid(), f.Prepare.BillId, revision, 60_000m), "actor", "Actor", "shift")).Outcome);
        Assert.Equal(LanCashPaymentOutcome.Conflict,
            (await f.Orders.PayCheckoutAsync(new(Guid.NewGuid(), f.Prepare.BillId, revision,
                new(14_000m, 20_000m, 40_000m, "EDC"), ConfirmedIndependentEdc: true), "actor", "Actor", "shift")).Outcome);
        await AssertUntouched(f);
        // ... and the prepared session is still settleable afterwards.
        Assert.Equal(LanCashPaymentOutcome.Applied, (await f.Orders.SettlePreparedCheckoutAsync(Cash(f), "actor", "shift")).Outcome);
    }

    [Theory]
    [InlineData("cash-disabled")]
    [InlineData("card-disabled")]
    [InlineData("card-integrated")]
    [InlineData("broken-settings")]
    public async Task Payment_settings_gate_the_tender_parts_and_fail_closed(string kind)
    {
        var f = await Fixture();
        var cardTender = kind is "card-disabled" or "card-integrated";
        var command = kind == "broken-settings" || !cardTender ? Cash(f) : Edc(f);
        using (var db = new SQLiteConnection(f.Path))
        {
            var settings = kind switch
            {
                "cash-disabled" => JsonSerializer.Serialize(new PaymentSettings(CashEnabled: false, CardEnabled: true)),
                "card-disabled" => JsonSerializer.Serialize(new PaymentSettings(CashEnabled: true, CardEnabled: false)),
                "card-integrated" => JsonSerializer.Serialize(new PaymentSettings(CardMode: EdcMode.Integrated)),
                _ => "broken"
            };
            db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings',?)", settings);
        }
        Assert.Equal(LanCashPaymentOutcome.Invalid, (await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift")).Outcome);
        await AssertUntouched(f);

        // A disabled card method must not block cash-only settlement.
        if (kind == "card-disabled")
            Assert.Equal(LanCashPaymentOutcome.Applied, (await f.Orders.SettlePreparedCheckoutAsync(Cash(f), "actor", "shift")).Outcome);
    }

    [Fact]
    public async Task Concurrent_same_command_has_one_commit_and_one_replay()
    {
        var f = await Fixture(true);
        var command = Cash(f);
        var results = await Task.WhenAll(
            Task.Run(() => f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift")),
            Task.Run(() => new SqliteOrderStore(f.Path).SettlePreparedCheckoutAsync(command, "actor", "shift")));
        Assert.Single(results, r => r.Outcome == LanCashPaymentOutcome.Applied);
        Assert.Single(results, r => r.Outcome == LanCashPaymentOutcome.Replayed);
        Assert.Equal(results[0].PaymentSessionId, results[1].PaymentSessionId);
        Assert.Equal(1, Rows(f.Path, "orders"));
        Assert.Equal(1, Rows(f.Path, "lan_cash_payment_commands"));
        Assert.Equal(2, Rows(f.Path, "cash_movements"));
    }

    [Fact]
    public async Task Concurrent_different_commands_have_one_winner_and_the_loser_has_no_receipt_or_money()
    {
        var f = await Fixture(true);
        var cash = Cash(f);
        var edc = Edc(f);
        var results = await Task.WhenAll(
            Task.Run(() => f.Orders.SettlePreparedCheckoutAsync(cash, "actor", "shift")),
            Task.Run(() => new SqliteOrderStore(f.Path).SettlePreparedCheckoutAsync(edc, "actor", "shift")));
        Assert.Single(results, r => r.Outcome == LanCashPaymentOutcome.Applied);
        Assert.Single(results, r => r.Outcome == LanCashPaymentOutcome.Conflict);
        Assert.Equal(1, Rows(f.Path, "orders"));
        Assert.Equal(1, Rows(f.Path, "lan_cash_payment_commands"));
        Assert.Equal(1, Rows(f.Path, "payment_sessions"));
        var winner = results[0].Outcome == LanCashPaymentOutcome.Applied ? cash : edc;
        var loser = ReferenceEquals(winner, cash) ? edc : cash;
        Assert.NotNull(await f.Orders.FindPreparedCheckoutSettlementAsync(winner, "actor", "shift"));
        Assert.Null(await f.Orders.FindPreparedCheckoutSettlementAsync(loser, "actor", "shift"));
        Assert.Equal(DiningTableStatus.NeedsCleaning, (await new SqliteDiningTableStore(f.Path).TablesAsync()).Single().Status);
    }

    [Fact]
    public async Task Cash_ledger_failure_rolls_back_order_session_bill_table_and_receipt_then_retry_applies_once()
    {
        var f = await Fixture(true);
        await f.Orders.FindPaymentSessionAsync(f.Prepared.OrderCode!); // initialise ledger tables
        var command = Cash(f);
        using (var db = new SQLiteConnection(f.Path))
            db.Execute("CREATE TRIGGER reject_ledger BEFORE INSERT ON cash_movements BEGIN SELECT RAISE(ABORT,'injected ledger failure'); END");
        await Assert.ThrowsAsync<SQLiteException>(() => f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift"));
        await AssertUntouched(f);
        Assert.Null(await f.Orders.FindPreparedCheckoutSettlementAsync(command, "actor", "shift"));
        Assert.Equal(2, Rows(f.Path, "open_bill_audit"));

        using (var db = new SQLiteConnection(f.Path)) db.Execute("DROP TRIGGER reject_ledger");
        Assert.Equal(LanCashPaymentOutcome.Applied, (await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift")).Outcome);
        Assert.Equal(1, Rows(f.Path, "orders"));
        Assert.Equal(2, Rows(f.Path, "cash_movements"));
    }

    [Theory]
    [InlineData(OrderCommitFaultPoint.BeforeTransaction)]
    [InlineData(OrderCommitFaultPoint.WithinTransaction)]
    [InlineData(OrderCommitFaultPoint.AfterCommit)]
    public async Task Commit_faults_never_duplicate_money_side_effects(OrderCommitFaultPoint point)
    {
        var fault = new OneShotFault(point, point == OrderCommitFaultPoint.AfterCommit
            ? new TransientOrderCommitException("lost acknowledgement") : new InvalidOperationException("injected rollback"));
        var f = await Fixture(true, fault);
        var command = Edc(f);
        if (point == OrderCommitFaultPoint.AfterCommit)
            Assert.Equal(LanCashPaymentOutcome.Replayed, (await f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift")).Outcome);
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => f.Orders.SettlePreparedCheckoutAsync(command, "actor", "shift"));
            await AssertUntouched(f);
            Assert.Equal(LanCashPaymentOutcome.Applied,
                (await new SqliteOrderStore(f.Path).SettlePreparedCheckoutAsync(command, "actor", "shift")).Outcome);
        }
        Assert.Equal(1, Rows(f.Path, "orders"));
        Assert.Equal(1, Rows(f.Path, "lan_cash_payment_commands"));
        var ledger = await new SqliteCashLedgerStore(f.Path).BySessionAsync("shift");
        Assert.Single(ledger, m => m.Type == CashMovementType.CashSale);
        Assert.Single(ledger, m => m.Type == CashMovementType.Change);
        var session = (await f.Orders.FindPaymentSessionAsync(f.Prepared.OrderCode!))!;
        Assert.Equal(2, session.Lines.Count);
        Assert.Equal(Total, session.PaidAmount);
    }
}
