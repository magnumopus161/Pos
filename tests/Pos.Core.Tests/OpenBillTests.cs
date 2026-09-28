using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class OpenBillTests
{
    private static async Task SeedTablesAsync(string path)
    {
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        await tables.SaveTableAsync(new("table-2", "area", "Bàn 2"));
    }

    private static Cart CreateCart()
    {
        var cart = new Cart();
        cart.AssignOrderCode("ORD-1");
        cart.SetVatRate(.1m);
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        cart.AttachCustomer(new("customer", "An", "***123", "Gold"));
        cart.AddConfigured(new Product("tea", "Trà", 20_000m, "Trà"),
            [new("size", "Size", "l", "L", 5_000m)], "ít đá", 2);
        cart.AddCombo(new ComboProduct("combo", "Hai ly", 45_000m, 0),
            [new("drink", "Ly", "tea", "Trà", 20_000m, Note: "nóng")]);
        cart.MarkPreparationSent(cart.Lines);
        cart.ApplyAdjustment(new("discount", PriceAdjustmentSource.Manual, PriceAdjustmentKind.FixedAmount,
            "Giảm", 1000, 1000, "Khách quen", "cashier"));
        return cart;
    }

    [Fact]
    public void Snapshot_roundtrip_preserves_options_combo_customer_table_discount_tax_and_is_isolated()
    {
        var cart = CreateCart();
        var bill = OpenBill.Capture("bill-1", cart);
        var restored = bill.RestoreCart();
        Assert.Equal(cart.PaymentSnapshotKey(), restored.PaymentSnapshotKey());
        Assert.Equal(cart.OrderCode, restored.OrderCode);
        Assert.Equal(cart.Total, restored.Total);
        Assert.All(restored.Lines, line => Assert.Equal(PreparationLineStatus.Sent, line.PreparationStatus));
        restored.Change(restored.Lines[0], 1);
        Assert.Equal(2, cart.Lines[0].Quantity);
        Assert.Equal(cart.PaymentSnapshotKey(), bill.RestoreCart().PaymentSnapshotKey());
    }

    [Fact]
    public async Task Restart_retains_draft_and_audit_and_rejects_stale_or_payment_locked_writes()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-{Guid.NewGuid():N}.db");
        var store = new SqliteOpenBillStore(path);
        await SeedTablesAsync(path);
        var saved = await store.SaveAsync(OpenBill.Capture("bill", CreateCart()), "cashier", "shift");
        var restarted = new SqliteOpenBillStore(path);
        Assert.Equal(saved, await restarted.FindAsync("bill"));
        Assert.Equal(saved, Assert.Single(await restarted.ActiveAsync()));
        var updated = await restarted.SaveAsync(saved, "cashier", "shift");
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(saved, "stale"));
        var locked = await store.TransitionAsync("bill", updated.Revision, OpenBillState.PaymentInProgress, "cashier");
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SaveAsync(updated, "cashier"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(locked with { State = OpenBillState.Open }, "cashier"));
        var paid = await restarted.TransitionAsync("bill", locked.Revision, OpenBillState.Paid, "cashier");
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TransitionAsync("bill", paid.Revision, OpenBillState.Open, "cashier"));
        Assert.Empty(await store.ActiveAsync());
        var audit = await store.AuditAsync("bill");
        Assert.Equal(4, audit.Count);
        Assert.Equal("shift", audit[0].WorkSessionId);
        Assert.Equal("cashier", audit[0].ActorId);
        Assert.Equal(saved.CartJson, (await store.FindAsync("bill"))!.CartJson);
    }

    [Fact]
    public async Task Plain_bill_creation_reserves_table_atomically_and_replays_only_original_intent()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-reserve-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var products = new SqliteProductStore(path);
        await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
        var tables = new SqliteDiningTableStore(path);
        var revision = (await tables.TablesAsync()).Single(table => table.Id == "table").UpdatedAt!.Value.ToString("O");
        var left = new SqliteOpenBillStore(path);
        var right = new SqliteOpenBillStore(path);
        var command = new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision,
            [new("tea", 2)]);
        var competing = command with { CommandId = Guid.NewGuid() };
        var outcomes = await Task.WhenAll(left.CreatePlainBillAsync(command, "cashier", "shift"),
            right.CreatePlainBillAsync(competing, "cashier", "shift"));
        Assert.Single(outcomes, outcome => outcome.Outcome == LanCreateBillOutcome.Applied);
        Assert.Single(outcomes, outcome => outcome.Outcome == LanCreateBillOutcome.Conflict);
        var winner = outcomes[0].Outcome == LanCreateBillOutcome.Applied ? command : competing;
        var applied = outcomes[0].Outcome == LanCreateBillOutcome.Applied ? outcomes[0] : outcomes[1];
        Assert.Equal(applied with { Outcome = LanCreateBillOutcome.Replayed },
            await right.CreatePlainBillAsync(winner, "cashier", "shift"));
        Assert.Equal(applied with { Outcome = LanCreateBillOutcome.Replayed },
            await left.FindCommittedPlainBillAsync(winner, "cashier", "shift"));
        Assert.Null(await left.FindCommittedPlainBillAsync(winner with { Lines = [new("tea", 3)] }, "cashier", "shift"));
        Assert.Null(await left.FindCommittedPlainBillAsync(winner, "other", "shift"));
        Assert.Null(await left.FindCommittedPlainBillAsync(winner, "cashier", "other-shift"));
        Assert.Equal(LanCreateBillOutcome.Invalid,
            (await left.CreatePlainBillAsync(winner with { Lines = [new("tea", 3)] }, "cashier", "shift")).Outcome);
        Assert.Equal(LanCreateBillOutcome.Invalid,
            (await left.CreatePlainBillAsync(winner, "other", "shift")).Outcome);
        Assert.Equal(LanCreateBillOutcome.Invalid,
            (await left.CreatePlainBillAsync(winner, "cashier", "other-shift")).Outcome);
        var table = (await tables.TablesAsync()).Single(item => item.Id == "table");
        Assert.Equal(DiningTableStatus.Occupied, table.Status);
        Assert.Equal(applied.OrderCode, table.CurrentOrderCode);
        var bill = (await left.ActiveAsync()).Single();
        Assert.Equal(applied.BillId, bill.Id);
        Assert.Equal(40_000m, bill.RestoreCart().NetSubtotal);
        Assert.Equal(20_000m, bill.RestoreCart().Lines.Single().Product.Price);
        Assert.Single(await left.AuditAsync(bill.Id));
        var committed = Assert.Single((await new SqliteLanBillEventJournal(path).ReadAsync(null, 0)).Events);
        Assert.Equal(new LanBillEvent(1, bill.Id, 1, "created"), committed);
    }

    [Fact]
    public async Task Plain_bill_creation_rejects_stale_reservation_and_unavailable_products_without_writes()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-reserve-deny-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var tables = new SqliteDiningTableStore(path);
        var revision = (await tables.TablesAsync()).Single(table => table.Id == "table").UpdatedAt!.Value.ToString("O");
        var store = new SqliteOpenBillStore(path);
        var command = new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("missing", 1)]);
        Assert.Equal(LanCreateBillOutcome.Conflict,
            (await store.CreatePlainBillAsync(command, "cashier", "shift")).Outcome);
        Assert.Empty(await store.ActiveAsync());
        Assert.Null(await store.FindCommittedPlainBillAsync(command, "cashier", "shift"));
        Assert.Equal(DiningTableStatus.Available,
            (await tables.TablesAsync()).Single(table => table.Id == "table").Status);
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 25_000m, "Trà"));
        var valid = command with { Lines = [new("tea", 1)] };
        Assert.Equal(LanCreateBillOutcome.Applied,
            (await store.CreatePlainBillAsync(valid, "cashier", "shift")).Outcome);
        Assert.Equal(LanCreateBillOutcome.Conflict,
            (await store.CreatePlainBillAsync(command with { CommandId = Guid.NewGuid(), Lines = [new("tea", 1)] },
                "cashier", "shift")).Outcome);
        Assert.Equal(25_000m, (await store.ActiveAsync()).Single().RestoreCart().Lines.Single().Product.Price);
    }

    [Fact]
    public async Task Plain_bill_refuses_assigned_options_and_disabled_categories_without_reserving_table()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-plain-options-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var products = new SqliteProductStore(path);
        await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Trà", categoryId: "cat"));
        var categories = new SqliteCategoryStore(path);
        await categories.SaveAsync(new Category("cat", "Trà", IsActive: false));
        var tables = new SqliteDiningTableStore(path);
        var revision = (await tables.TablesAsync()).Single(table => table.Id == "table").UpdatedAt!.Value.ToString("O");
        var store = new SqliteOpenBillStore(path);
        var command = new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("tea", 1)]);
        Assert.Equal(LanCreateBillOutcome.Conflict,
            (await store.CreatePlainBillAsync(command, "cashier", "shift")).Outcome);
        await categories.SaveAsync(new Category("cat", "Trà"));
        var options = new SqliteProductOptionAssignmentStore(path);
        await options.SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
        Assert.Equal(LanCreateBillOutcome.Conflict,
            (await store.CreatePlainBillAsync(command, "cashier", "shift")).Outcome);
        Assert.Empty(await store.ActiveAsync());
        Assert.Null(await store.FindCommittedPlainBillAsync(command, "cashier", "shift"));
        Assert.Equal(DiningTableStatus.Available,
            (await tables.TablesAsync()).Single(table => table.Id == "table").Status);
        await options.SaveForProductAsync("tea", []);
        var applied = await store.CreatePlainBillAsync(command, "cashier", "shift");
        Assert.Equal(LanCreateBillOutcome.Applied, applied.Outcome);
        await options.SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
        var increment = new LanChangeBillQuantityCommand(Guid.NewGuid(), applied.BillId!, 1, "tea", 1);
        Assert.Equal(LanBillEditOutcome.Conflict,
            (await store.ChangeQuantityAsync(increment, "cashier", "shift")).Outcome);
        Assert.Null(await store.FindQuantityReceiptAsync(increment.CommandId, "cashier", "shift"));
        Assert.Single(await store.AuditAsync(applied.BillId!));
        await options.SaveForProductAsync("tea", []);
        Assert.Equal(LanBillEditOutcome.Applied,
            (await store.ChangeQuantityAsync(increment, "cashier", "shift")).Outcome);
    }

    [Fact]
    public async Task Restricted_bill_events_commit_with_receipts_and_replay_without_duplicates_across_restart()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-bill-events-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
        var journal = new SqliteLanBillEventJournal(path);
        Assert.Empty((await journal.ReadAsync(null, 0)).Events);
        var revision = (await new SqliteDiningTableStore(path).TablesAsync()).Single(t => t.Id == "table")
            .UpdatedAt!.Value.ToString("O");
        var store = new SqliteOpenBillStore(path);
        var create = new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("tea", 1)]);
        Assert.Equal(LanCreateBillOutcome.Conflict,
            (await store.CreatePlainBillAsync(create with { Lines = [new("missing", 1)] }, "admin", "shift")).Outcome);
        var initial = await journal.ReadAsync(null, 0);
        Assert.Null(initial.Epoch);
        Assert.Empty(initial.Events);
        Assert.Equal(new LanActiveBillCursorSnapshot(null, 0, []), await journal.ActiveBillSnapshotAsync());
        var applied = await store.CreatePlainBillAsync(create, "admin", "shift");
        Assert.Equal(LanCreateBillOutcome.Applied, applied.Outcome);
        var page = await journal.ReadAsync(null, 0, 1);
        Assert.False(page.ResyncRequired);
        Assert.Single(page.Events);
        Assert.Equal(new LanBillEvent(1, applied.BillId!, 1, "created"), page.Events[0]);
        Assert.Equal(LanCreateBillOutcome.Replayed, (await store.CreatePlainBillAsync(create, "admin", "shift")).Outcome);
        Assert.Empty((await journal.ReadAsync(page.Epoch, 1)).Events);
        var quantity = new LanChangeBillQuantityCommand(Guid.NewGuid(), applied.BillId!, 1, "tea", 1);
        Assert.Equal(LanBillEditOutcome.Applied, (await store.ChangeQuantityAsync(quantity, "admin", "shift")).Outcome);
        Assert.Equal(LanBillEditOutcome.Replayed, (await store.ChangeQuantityAsync(quantity, "admin", "shift")).Outcome);
        var lockCommand = new LanLockBillCommand(Guid.NewGuid(), applied.BillId!, 2);
        Assert.Equal(LanBillLockOutcome.Applied, (await store.LockAsync(lockCommand, "admin", "shift")).Outcome);
        Assert.Equal(LanBillLockOutcome.Replayed, (await store.LockAsync(lockCommand, "admin", "shift")).Outcome);
        var restarted = new SqliteLanBillEventJournal(path);
        var rest = await restarted.ReadAsync(page.Epoch, 1, 1);
        Assert.Equal(page.Epoch, rest.Epoch);
        Assert.Equal(3, rest.HighWatermark);
        Assert.Equal(new LanBillEvent(2, applied.BillId!, 2, "quantity"), Assert.Single(rest.Events));
        Assert.Equal(new LanBillEvent(3, applied.BillId!, 3, "lock"),
            Assert.Single((await restarted.ReadAsync(page.Epoch, 2, 1)).Events));
        var snapshot = await restarted.ActiveBillSnapshotAsync();
        Assert.Equal(page.Epoch, snapshot.Epoch);
        Assert.Equal(3, snapshot.HighWatermark);
        Assert.Equal(new LanBillSummary(applied.BillId!, applied.OrderCode!, 3,
            OpenBillState.PaymentInProgress), Assert.Single(snapshot.Bills));
        Assert.Empty((await restarted.ReadAsync(snapshot.Epoch, snapshot.HighWatermark)).Events);
        Assert.True((await restarted.ReadAsync("different-epoch", 0)).ResyncRequired);
        Assert.True((await restarted.ReadAsync(page.Epoch, 4)).ResyncRequired);
        Assert.True((await restarted.ReadAsync(null, 1)).ResyncRequired);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => restarted.ReadAsync(page.Epoch, -1));
    }

    [Fact]
    public async Task Failed_event_append_rolls_back_bill_table_audit_and_receipt()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-bill-event-failure-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
        var revision = (await new SqliteDiningTableStore(path).TablesAsync()).Single(t => t.Id == "table")
            .UpdatedAt!.Value.ToString("O");
        var command = new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("tea", 1)]);
        var store = new SqliteOpenBillStore(path);
        // Create lazily managed tables without appending. A failed journal write must
        // abort the whole bill transaction rather than publish an unobservable mutation.
        await new SqliteLanBillEventJournal(path).ReadAsync(null, 0);
        using var db = new SQLite.SQLiteConnection(path);
        db.Execute("CREATE TRIGGER reject_lan_event BEFORE INSERT ON lan_bill_events BEGIN SELECT RAISE(ABORT, 'journal unavailable'); END");
        await Assert.ThrowsAnyAsync<Exception>(() => store.CreatePlainBillAsync(command, "admin", "shift"));
        Assert.Empty(await store.ActiveAsync());
        Assert.Null(await store.FindCommittedPlainBillAsync(command, "admin", "shift"));
        Assert.Equal(DiningTableStatus.Available,
            (await new SqliteDiningTableStore(path).TablesAsync()).Single(t => t.Id == "table").Status);
        var page = await new SqliteLanBillEventJournal(path).ReadAsync(null, 0);
        Assert.Null(page.Epoch);
        Assert.Empty(page.Events);
        db.Execute("DROP TRIGGER reject_lan_event");
        Assert.Equal(LanCreateBillOutcome.Applied,
            (await store.CreatePlainBillAsync(command, "admin", "shift")).Outcome);
        Assert.Single((await new SqliteLanBillEventJournal(path).ReadAsync(null, 0)).Events);
    }

    [Fact]
    public async Task Two_clients_editing_same_bill_revision_get_one_commit_and_one_conflict()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-race-{Guid.NewGuid():N}.db");
        var tea = new Product("tea", "Trà", 20_000m, "Trà");
        await new SqliteProductStore(path).SaveAsync(tea);
        var first = new SqliteOpenBillStore(path);
        var second = new SqliteOpenBillStore(path);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-RACE");
        cart.Add(tea);
        var saved = await first.SaveAsync(OpenBill.Capture("race", cart), "admin", "shift");
        var left = new LanChangeBillQuantityCommand(Guid.NewGuid(), saved.Id, saved.Revision, tea.Id, 1);
        var right = left with { CommandId = Guid.NewGuid(), Delta = 2 };
        var outcomes = await Task.WhenAll(
            first.ChangeQuantityAsync(left, "admin", "shift"),
            second.ChangeQuantityAsync(right, "admin", "shift"));
        Assert.Single(outcomes, outcome => outcome.Outcome == LanBillEditOutcome.Applied);
        Assert.Single(outcomes, outcome => outcome.Outcome == LanBillEditOutcome.Conflict);
        var current = (await first.FindAsync(saved.Id))!;
        Assert.Equal(saved.Revision + 1, current.Revision);
        Assert.Equal(outcomes[0].Outcome == LanBillEditOutcome.Applied ? 2 : 3,
            Assert.Single(current.RestoreCart().Lines).Quantity);
        Assert.Equal(2, (await first.AuditAsync(saved.Id)).Count);
        Assert.NotNull(await first.FindQuantityReceiptAsync(
            outcomes[0].Outcome == LanBillEditOutcome.Applied ? left.CommandId : right.CommandId, "admin", "shift"));
        Assert.Null(await first.FindQuantityReceiptAsync(
            outcomes[0].Outcome == LanBillEditOutcome.Applied ? right.CommandId : left.CommandId, "admin", "shift"));
    }

    [Fact]
    public async Task Lan_plain_quantity_change_commits_once_and_rejects_stale_or_unsafe_writes()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-quantity-{Guid.NewGuid():N}.db");
        var products = new SqliteProductStore(path);
        var tea = new Product("tea", "Trà", 20_000m, "Trà");
        await products.SaveAsync(tea);
        var store = new SqliteOpenBillStore(path);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-QTY");
        cart.Add(tea);
        var bill = await store.SaveAsync(OpenBill.Capture("bill", cart), "cashier", "shift");
        var intent = new LanChangeBillQuantityCommand(Guid.NewGuid(), bill.Id, bill.Revision, "tea", 2);
        Assert.Equal(LanBillEditOutcome.Applied, (await store.ChangeQuantityAsync(intent, "cashier", "shift")).Outcome);
        var restarted = new SqliteOpenBillStore(path);
        Assert.Equal(LanBillEditOutcome.Replayed, (await restarted.ChangeQuantityAsync(intent, "cashier", "shift")).Outcome);
        Assert.Equal(3, Assert.Single((await restarted.FindAsync(bill.Id))!.RestoreCart().Lines).Quantity);
        Assert.Equal(2, (await restarted.AuditAsync(bill.Id)).Count);
        Assert.Equal(intent, (await restarted.FindQuantityReceiptAsync(intent.CommandId, "cashier", "shift"))!.Command);
        Assert.Null(await restarted.FindQuantityReceiptAsync(intent.CommandId, "other", "shift"));
        Assert.Equal(LanBillEditOutcome.Invalid, (await restarted.ChangeQuantityAsync(intent, "cashier", "other-shift")).Outcome);
        Assert.Equal(LanBillEditOutcome.Invalid, (await restarted.ChangeQuantityAsync(intent with { Delta = -1 }, "cashier", "shift")).Outcome);
        Assert.Equal(LanBillEditOutcome.Conflict, (await restarted.ChangeQuantityAsync(
            new(Guid.NewGuid(), bill.Id, bill.Revision, "tea", 1), "cashier", "shift")).Outcome);
        await products.SaveAsync(tea with { Price = 25_000m });
        Assert.Equal(LanBillEditOutcome.Conflict, (await restarted.ChangeQuantityAsync(
            new(Guid.NewGuid(), bill.Id, bill.Revision + 1, "tea", 1), "cashier", "shift")).Outcome);
        var lockIntent = new LanLockBillCommand(Guid.NewGuid(), bill.Id, bill.Revision + 1);
        Assert.Equal(LanBillLockOutcome.Applied, (await restarted.LockAsync(lockIntent, "cashier", "shift")).Outcome);
        Assert.Equal(LanBillEditOutcome.Conflict, (await restarted.ChangeQuantityAsync(
            new(Guid.NewGuid(), bill.Id, bill.Revision + 2, "tea", -1), "cashier", "shift")).Outcome);
        Assert.Equal(3, (await restarted.AuditAsync(bill.Id)).Count);
    }

    [Fact]
    public async Task Lan_commands_refuse_reassigned_or_payment_reserved_table_without_audit_or_receipt()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-lan-table-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var tea = new Product("tea", "Trà", 20_000m, "Trà");
        await new SqliteProductStore(path).SaveAsync(tea);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-LAN-TABLE");
        cart.Add(tea);
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        var store = new SqliteOpenBillStore(path);
        var saved = await store.SaveAsync(OpenBill.Capture("bill", cart), "cashier", "shift");
        var change = new LanChangeBillQuantityCommand(Guid.NewGuid(), saved.Id, saved.Revision, tea.Id, 1);
        var lockBill = new LanLockBillCommand(Guid.NewGuid(), saved.Id, saved.Revision);
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ? WHERE Id = ?", "OTHER", "table");
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.ChangeQuantityAsync(change, "cashier", "shift")).Outcome);
        Assert.Equal(LanBillLockOutcome.Conflict, (await store.LockAsync(lockBill, "cashier", "shift")).Outcome);
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ?, Status = ? WHERE Id = ?",
                saved.OrderCode, (int)DiningTableStatus.AwaitingPayment, "table");
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.ChangeQuantityAsync(change, "cashier", "shift")).Outcome);
        Assert.Equal(LanBillLockOutcome.Conflict, (await store.LockAsync(lockBill, "cashier", "shift")).Outcome);
        using (var db = new SQLite.SQLiteConnection(path))
        {
            db.Execute("UPDATE dining_tables SET Status = ? WHERE Id = ?", (int)DiningTableStatus.Occupied, "table");
            db.Execute("UPDATE dining_areas SET IsArchived = 1 WHERE Id = ?", "area");
        }
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.ChangeQuantityAsync(change, "cashier", "shift")).Outcome);
        Assert.Equal(LanBillLockOutcome.Conflict, (await store.LockAsync(lockBill, "cashier", "shift")).Outcome);
        Assert.Equal(saved, await store.FindAsync(saved.Id));
        Assert.Single(await store.AuditAsync(saved.Id));
        Assert.Null(await store.FindQuantityReceiptAsync(change.CommandId, "cashier", "shift"));
        Assert.Null(await store.FindCommittedAsync(lockBill.CommandId, "cashier", "shift"));
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_areas SET IsArchived = 0 WHERE Id = ?", "area");
        Assert.Equal(LanBillEditOutcome.Applied, (await store.ChangeQuantityAsync(change, "cashier", "shift")).Outcome);
        Assert.Equal(LanBillLockOutcome.Conflict, (await store.LockAsync(lockBill, "cashier", "shift")).Outcome);
    }

    [Fact]
    public async Task Lan_removing_last_plain_line_returns_conflict_without_mutation()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-lan-empty-{Guid.NewGuid():N}.db");
        var tea = new Product("tea", "Trà", 20_000m, "Trà");
        await new SqliteProductStore(path).SaveAsync(tea);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-LAN-EMPTY");
        cart.Add(tea);
        var store = new SqliteOpenBillStore(path);
        var saved = await store.SaveAsync(OpenBill.Capture("bill", cart), "cashier", "shift");
        var intent = new LanChangeBillQuantityCommand(Guid.NewGuid(), saved.Id, saved.Revision, tea.Id, -1);
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.ChangeQuantityAsync(intent, "cashier", "shift")).Outcome);
        Assert.Equal(saved, await store.FindAsync(saved.Id));
        Assert.Single(await store.AuditAsync(saved.Id));
        Assert.Null(await store.FindQuantityReceiptAsync(intent.CommandId, "cashier", "shift"));
    }

    [Fact]
    public async Task Concurrent_remote_edit_and_payment_lock_cannot_both_commit_the_same_revision()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-lan-lock-race-{Guid.NewGuid():N}.db");
        var tea = new Product("tea", "Trà", 20_000m, "Trà");
        await new SqliteProductStore(path).SaveAsync(tea);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-LAN-RACE");
        cart.Add(tea);
        var editor = new SqliteOpenBillStore(path);
        var locker = new SqliteOpenBillStore(path);
        var saved = await editor.SaveAsync(OpenBill.Capture("bill", cart), "cashier", "shift");
        var edit = new LanChangeBillQuantityCommand(Guid.NewGuid(), saved.Id, saved.Revision, tea.Id, 1);
        var hold = new LanLockBillCommand(Guid.NewGuid(), saved.Id, saved.Revision);
        var editTask = Task.Run(() => editor.ChangeQuantityAsync(edit, "cashier", "shift"));
        var lockTask = Task.Run(() => locker.LockAsync(hold, "cashier", "shift"));
        await Task.WhenAll(editTask, lockTask);
        var editOutcome = await editTask;
        var lockOutcome = await lockTask;
        var editWon = editOutcome.Outcome == LanBillEditOutcome.Applied;
        Assert.Equal(editWon ? LanBillLockOutcome.Conflict : LanBillLockOutcome.Applied, lockOutcome.Outcome);
        Assert.Equal(editWon ? LanBillEditOutcome.Applied : LanBillEditOutcome.Conflict, editOutcome.Outcome);
        var current = (await locker.FindAsync(saved.Id))!;
        Assert.Equal(saved.Revision + 1, current.Revision);
        Assert.Equal(editWon ? OpenBillState.Open : OpenBillState.PaymentInProgress, current.State);
        Assert.Equal(editWon ? 2 : 1, Assert.Single(current.RestoreCart().Lines).Quantity);
        Assert.Equal(2, (await editor.AuditAsync(saved.Id)).Count);
        Assert.Equal(editWon, await editor.FindQuantityReceiptAsync(edit.CommandId, "cashier", "shift") is not null);
        Assert.Equal(!editWon, await locker.FindCommittedAsync(hold.CommandId, "cashier", "shift") is not null);
    }

    [Fact]
    public async Task Lan_lock_refuses_a_paid_bill_even_with_current_revision()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-lock-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var store = new SqliteOpenBillStore(path);
        var bill = await store.SaveAsync(OpenBill.Capture("bill", CreateCart()), "cashier", "shift");
        var locked = await store.TransitionAsync(bill.Id, bill.Revision, OpenBillState.PaymentInProgress, "cashier");
        var paid = await store.TransitionAsync(bill.Id, locked.Revision, OpenBillState.Paid, "cashier");
        var command = new LanLockBillCommand(Guid.NewGuid(), paid.Id, paid.Revision);
        Assert.Equal(LanBillLockOutcome.Conflict, (await store.LockAsync(command, "cashier", "shift")).Outcome);
        Assert.Null(await store.FindCommittedAsync(command.CommandId, "cashier", "shift"));
        Assert.Equal(3, (await store.AuditAsync(paid.Id)).Count);
    }

    [Fact]
    public async Task Invalid_actor_duplicate_code_and_illegal_state_do_not_write_audit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-{Guid.NewGuid():N}.db");
        var store = new SqliteOpenBillStore(path);
        await SeedTablesAsync(path);
        var draft = OpenBill.Capture("bill", CreateCart());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => store.SaveAsync(draft, ""));
        Assert.Empty(await store.ActiveAsync());
        var saved = await store.SaveAsync(draft, "cashier");
        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveAsync(draft with { Id = "duplicate" }, "cashier"));
        Assert.Null(await store.FindAsync("duplicate"));
        Assert.Empty(await store.AuditAsync("duplicate"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TransitionAsync(saved.Id, saved.Revision, OpenBillState.Paid, "cashier"));
        Assert.Single(await store.AuditAsync(saved.Id));
    }
}
