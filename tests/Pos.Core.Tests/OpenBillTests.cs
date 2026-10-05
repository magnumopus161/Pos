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
    public async Task Lan_addition_resolves_prices_rolls_back_and_replays_exact_actor_intent()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-add-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var product = new Product("tea", "Trà", 20_000m, "Trà");
        await new SqliteProductStore(path).SaveAsync(product);
        await new SqliteOptionGroupStore(path).SaveAsync(new("size", "Size", OptionSelectionMode.Single, 1, 1, 0,
            Values: [new("large", "Large", 5000m, 0)]));
        await new SqliteProductOptionAssignmentStore(path).SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-ADD");
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        cart.Add(new Product("coffee", "Cà phê", 30_000m, "Cà phê"));
        var store = new SqliteOpenBillStore(path);
        var saved = await store.SaveAsync(OpenBill.Capture("bill-add", cart), "cashier", "shift");
        var command = new LanAddBillLineCommand(Guid.NewGuid(), saved.Id, saved.Revision, "tea", 2, " ít đá ", [new("size", "large")]);
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.AddLineAsync(command with { Selections = [] }, "cashier", "shift")).Outcome);
        var workspace = new SqliteLanWorkspaceStore(path);
        var before = (await workspace.ReadAsync(null, 0, 64)).Events.Count;
        using (var fault = new SQLite.SQLiteConnection(path))
        {
            fault.Execute("CREATE TRIGGER reject_add_event BEFORE INSERT ON lan_workspace_events WHEN NEW.Domain = 'bill' BEGIN SELECT RAISE(ABORT, 'forced add failure'); END");
            await Assert.ThrowsAsync<SQLite.SQLiteException>(() => store.AddLineAsync(command, "cashier", "shift"));
            Assert.Equal(saved.CartJson, (await store.FindAsync(saved.Id))!.CartJson);
            Assert.Single(await store.AuditAsync(saved.Id));
            Assert.Null(await store.FindAddLineReceiptAsync(command, "cashier", "shift"));
            Assert.Equal(before, (await workspace.ReadAsync(null, 0, 64)).Events.Count);
            fault.Execute("DROP TRIGGER reject_add_event");
        }
        Assert.Equal(LanBillEditOutcome.Applied, (await store.AddLineAsync(command, "cashier", "shift")).Outcome);
        var updated = (await store.FindAsync(saved.Id))!;
        var added = updated.RestoreCart().Lines.Single(line => line.Product.Id == "tea");
        Assert.Equal(25_000m, added.UnitPrice);
        Assert.Equal(2, added.Quantity);
        Assert.Equal("ít đá", added.Note);
        Assert.Equal(saved.Revision + 1, updated.Revision);
        Assert.Equal(LanBillEditOutcome.Replayed, (await store.AddLineAsync(command, "cashier", "shift")).Outcome);
        Assert.Equal(before + 2, (await workspace.ReadAsync(null, 0, 64)).Events.Count);
        Assert.NotNull(await store.FindAddLineReceiptAsync(command, "cashier", "shift"));
        Assert.Null(await store.FindAddLineReceiptAsync(command, "other", "shift"));
        Assert.Null(await store.FindAddLineReceiptAsync(command, "cashier", "other-shift"));
        Assert.Null(await store.FindAddLineReceiptAsync(command with { Quantity = 3 }, "cashier", "shift"));
        Assert.Equal(LanBillEditOutcome.Invalid, (await store.AddLineAsync(command with { Quantity = 3 }, "cashier", "shift")).Outcome);
        var conflict = await store.AddLineAsync(command with { CommandId = Guid.NewGuid() }, "cashier", "shift");
        Assert.Equal(LanBillEditOutcome.Conflict, conflict.Outcome);
        Assert.Equal(updated.Revision, conflict.Revision);
        Assert.Equal(2, (await store.AuditAsync(saved.Id)).Count);
        Assert.Equal(LanBillEditOutcome.Invalid, (await store.AddLineAsync(command with { CommandId = Guid.NewGuid(), Quantity = 0 }, "cashier", "shift")).Outcome);
        var first = command with { CommandId = Guid.NewGuid(), ExpectedRevision = updated.Revision, Note = "first" };
        var second = command with { CommandId = Guid.NewGuid(), ExpectedRevision = updated.Revision, Note = "second" };
        var concurrent = await Task.WhenAll(store.AddLineAsync(first, "cashier", "shift"),
            new SqliteOpenBillStore(path).AddLineAsync(second, "cashier", "shift"));
        Assert.Single(concurrent, outcome => outcome.Outcome == LanBillEditOutcome.Applied);
        Assert.Single(concurrent, outcome => outcome.Outcome == LanBillEditOutcome.Conflict);
        Assert.Equal(updated.Revision + 1, (await store.FindAsync(saved.Id))!.Revision);
        Assert.Equal(3, (await store.AuditAsync(saved.Id)).Count);
        Assert.Equal(before + 4, (await workspace.ReadAsync(null, 0, 64)).Events.Count);
        Assert.Equal(1, (await store.FindAddLineReceiptAsync(first, "cashier", "shift") is null ? 0 : 1) +
            (await store.FindAddLineReceiptAsync(second, "cashier", "shift") is null ? 0 : 1));
    }

    [Fact]
    public async Task Lan_options_commit_replay_and_stale_conflict_use_authoritative_prices()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-options-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var product = new Product("tea", "Trà", 20_000m, "Trà");
        await new SqliteProductStore(path).SaveAsync(product);
        await new SqliteOptionGroupStore(path).SaveAsync(new("size", "Size", OptionSelectionMode.Single, 1, 1, 0,
            Values: [new("large", "Large", 5000m, 0)]));
        await new SqliteProductOptionAssignmentStore(path).SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-OPTIONS");
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        cart.Add(product);
        var store = new SqliteOpenBillStore(path);
        var saved = await store.SaveAsync(OpenBill.Capture("bill-options", cart), "cashier", "shift");
        var command = new LanChangeBillLineOptionsCommand(Guid.NewGuid(), saved.Id, saved.Revision, 0,
            LanBillLine.Fingerprint(saved.RestoreCart().Lines[0]), [new("size", "large")]);
        var workspace = new SqliteLanWorkspaceStore(path);
        var beforeEvents = (await workspace.ReadAsync(null, 0, 64)).Events.Count;
        using (var fault = new SQLite.SQLiteConnection(path))
        {
            fault.Execute("CREATE TRIGGER reject_option_event BEFORE INSERT ON lan_workspace_events WHEN NEW.Domain = 'bill' BEGIN SELECT RAISE(ABORT, 'forced option event failure'); END");
            await Assert.ThrowsAsync<SQLite.SQLiteException>(() => store.ChangeLineOptionsAsync(command, "cashier", "shift"));
            Assert.Equal(saved.Revision, (await store.FindAsync(saved.Id))!.Revision);
            Assert.Equal(saved.CartJson, (await store.FindAsync(saved.Id))!.CartJson);
            Assert.Single(await store.AuditAsync(saved.Id));
            Assert.Null(await store.FindLineOptionsReceiptAsync(command, "cashier", "shift"));
            Assert.Equal(beforeEvents, (await workspace.ReadAsync(null, 0, 64)).Events.Count);
            fault.Execute("DROP TRIGGER reject_option_event");
        }
        Assert.Equal(LanBillEditOutcome.Applied, (await store.ChangeLineOptionsAsync(command, "cashier", "shift")).Outcome);
        // Audit journal hint plus explicit bill.refetch; replay must append neither.
        Assert.Equal(beforeEvents + 2, (await workspace.ReadAsync(null, 0, 64)).Events.Count);
        var updated = (await store.FindAsync(saved.Id))!;
        Assert.Equal(25_000m, updated.RestoreCart().Lines[0].UnitPrice);
        Assert.Equal(saved.Revision + 1, updated.Revision);
        Assert.Equal(LanBillEditOutcome.Replayed, (await store.ChangeLineOptionsAsync(command, "cashier", "shift")).Outcome);
        Assert.Equal(beforeEvents + 2, (await workspace.ReadAsync(null, 0, 64)).Events.Count);
        Assert.NotNull(await store.FindLineOptionsReceiptAsync(command, "cashier", "shift"));
        Assert.Null(await store.FindLineOptionsReceiptAsync(command, "other", "shift"));
        Assert.Null(await store.FindLineOptionsReceiptAsync(command with { Selections = [] }, "cashier", "shift"));
        var stale = command with { CommandId = Guid.NewGuid() };
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.ChangeLineOptionsAsync(stale, "cashier", "shift")).Outcome);
        Assert.Null(await store.FindLineOptionsReceiptAsync(stale, "cashier", "shift"));
        Assert.Equal(2, (await store.AuditAsync(saved.Id)).Count);

        var concurrent = command with { CommandId = Guid.NewGuid(), ExpectedRevision = updated.Revision,
            ExpectedLineFingerprint = LanBillLine.Fingerprint(updated.RestoreCart().Lines[0]) };
        var competing = concurrent with { CommandId = Guid.NewGuid() };
        var secondStore = new SqliteOpenBillStore(path);
        var outcomes = await Task.WhenAll(
            store.ChangeLineOptionsAsync(concurrent, "cashier", "shift"),
            secondStore.ChangeLineOptionsAsync(competing, "cashier", "shift"));
        Assert.Single(outcomes, x => x.Outcome == LanBillEditOutcome.Applied);
        Assert.Single(outcomes, x => x.Outcome == LanBillEditOutcome.Conflict);
        var authoritative = (await store.FindAsync(saved.Id))!;
        Assert.Equal(updated.Revision + 1, authoritative.Revision);
        Assert.Equal(authoritative.Revision, outcomes.Single(x => x.Outcome == LanBillEditOutcome.Conflict).Revision);
        var receipts = await Task.WhenAll(store.FindLineOptionsReceiptAsync(concurrent, "cashier", "shift"),
            secondStore.FindLineOptionsReceiptAsync(competing, "cashier", "shift"));
        Assert.Single(receipts, x => x is not null);
        Assert.Equal(3, (await store.AuditAsync(saved.Id)).Count);
        Assert.Equal(beforeEvents + 4, (await workspace.ReadAsync(null, 0, 64)).Events.Count);
    }

    [Fact]
    public async Task Lan_line_removal_is_atomic_exact_and_never_removes_final_line()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-remove-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var store = new SqliteOpenBillStore(path);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-REMOVE");
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        var tea = new Product("tea", "Trà", 20_000m, "Trà");
        cart.AddConfigured(tea, [new("sugar", "Đường", "less", "Ít", 0m)], "ít đá", 2);
        cart.AddConfigured(tea, [new("sugar", "Đường", "full", "Đủ", 1_000m)], quantity: 1);
        var bill = await store.SaveAsync(OpenBill.Capture("bill-remove", cart), "cashier", "shift");
        var command = new LanRemoveBillLineCommand(Guid.NewGuid(), bill.Id, bill.Revision, 0,
            LanBillLine.Fingerprint(bill.RestoreCart().Lines[0]));
        var workspace = new SqliteLanWorkspaceStore(path);
        var events = (await workspace.ReadAsync(null, 0, 64)).Events.Count;
        using (var fault = new SQLite.SQLiteConnection(path))
        {
            fault.Execute("CREATE TRIGGER reject_removal_event BEFORE INSERT ON lan_workspace_events WHEN NEW.Domain = 'bill' BEGIN SELECT RAISE(ABORT, 'forced removal event failure'); END");
            await Assert.ThrowsAsync<SQLite.SQLiteException>(() => store.RemoveLineAsync(command, "cashier", "shift"));
            Assert.Equal(bill.CartJson, (await store.FindAsync(bill.Id))!.CartJson);
            Assert.Single(await store.AuditAsync(bill.Id));
            Assert.Null(await store.FindRemoveLineReceiptAsync(command, "cashier", "shift"));
            Assert.Equal(events, (await workspace.ReadAsync(null, 0, 64)).Events.Count);
            fault.Execute("DROP TRIGGER reject_removal_event");
        }
        Assert.Equal(LanBillEditOutcome.Applied, (await store.RemoveLineAsync(command, "cashier", "shift")).Outcome);
        var updated = (await store.FindAsync(bill.Id))!;
        Assert.Equal(bill.Revision + 1, updated.Revision);
        Assert.Equal("full", Assert.Single(updated.RestoreCart().Lines).SelectedOptions.Single().ValueId);
        Assert.Equal(LanBillEditOutcome.Replayed, (await store.RemoveLineAsync(command, "cashier", "shift")).Outcome);
        Assert.NotNull(await store.FindRemoveLineReceiptAsync(command, "cashier", "shift"));
        Assert.Null(await store.FindRemoveLineReceiptAsync(command, "other", "shift"));
        Assert.Null(await store.FindRemoveLineReceiptAsync(command with { LineIndex = 1 }, "cashier", "shift"));
        Assert.Equal(LanBillEditOutcome.Invalid, (await store.RemoveLineAsync(command with { LineIndex = 1 }, "cashier", "shift")).Outcome);
        var stale = command with { CommandId = Guid.NewGuid() };
        Assert.Equal(updated.Revision, (await store.RemoveLineAsync(stale, "cashier", "shift")).Revision);
        var final = stale with { ExpectedRevision = updated.Revision,
            ExpectedLineFingerprint = LanBillLine.Fingerprint(updated.RestoreCart().Lines[0]) };
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.RemoveLineAsync(final, "cashier", "shift")).Outcome);
        Assert.Null(await store.FindRemoveLineReceiptAsync(final, "cashier", "shift"));
        Assert.Equal(2, (await store.AuditAsync(bill.Id)).Count);
        Assert.Equal(events + 2, (await workspace.ReadAsync(null, 0, 64)).Events.Count);
    }

    [Fact]
    public async Task Lan_line_note_edit_uses_revision_index_fingerprint_and_exact_receipt()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-note-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var store = new SqliteOpenBillStore(path);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-NOTE");
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        var product = new Product("tea", "Trà", 20_000m, "Trà");
        cart.AddConfigured(product, [new("sugar", "Đường", "less", "Ít", 0m)], quantity: 1);
        cart.AddConfigured(product, [new("sugar", "Đường", "full", "Đủ", 0m)], quantity: 1);
        var saved = await store.SaveAsync(OpenBill.Capture("bill-note", cart), "cashier", "shift");
        var lines = saved.RestoreCart().Lines;
        var staleFingerprint = LanBillLine.Fingerprint(lines[0]);
        var fingerprint = LanBillLine.Fingerprint(lines[1]);

        var stale = new LanChangeBillLineNoteCommand(Guid.NewGuid(), saved.Id, saved.Revision, 1, staleFingerprint, "không đá");
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.ChangeLineNoteAsync(stale, "cashier", "shift")).Outcome);
        Assert.All((await store.FindAsync(saved.Id))!.RestoreCart().Lines, line => Assert.Equal(string.Empty, line.Note));

        var command = new LanChangeBillLineNoteCommand(Guid.NewGuid(), saved.Id, saved.Revision, 1, fingerprint, "  không   đá  ");
        var applied = await store.ChangeLineNoteAsync(command, "cashier", "shift");
        Assert.Equal(LanBillEditOutcome.Applied, applied.Outcome);
        Assert.Equal(saved.Revision + 1, applied.Revision);
        var updated = (await store.FindAsync(saved.Id))!.RestoreCart();
        Assert.Equal(string.Empty, updated.Lines[0].Note);
        Assert.Equal("không đá", updated.Lines[1].Note);
        var workspaceEvents = (await new SqliteLanWorkspaceStore(path).ReadAsync(null, 0, 64)).Events;
        Assert.Contains(workspaceEvents, item => item.Domain == "bill" && item.EntityId == saved.Id &&
            item.Revision == applied.Revision!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
            item.Kind == "bill.refetch");
        Assert.Equal(LanBillEditOutcome.Replayed, (await store.ChangeLineNoteAsync(command, "cashier", "shift")).Outcome);
        var replayWorkspaceEvents = (await new SqliteLanWorkspaceStore(path).ReadAsync(null, 0, 64)).Events;
        Assert.Equal(workspaceEvents.Count, replayWorkspaceEvents.Count);
        Assert.NotNull(await store.FindLineNoteReceiptAsync(command, "cashier", "shift"));
        Assert.Null(await store.FindLineNoteReceiptAsync(command with { Note = "đổi ý" }, "cashier", "shift"));
        Assert.Equal(LanBillEditOutcome.Invalid,
            (await store.ChangeLineNoteAsync(command with { Note = "đổi ý" }, "cashier", "shift")).Outcome);
        var journal = await new SqliteLanBillEventJournal(path).ReadAsync(null, 0);
        Assert.Contains(journal.Events, item => item.BillId == saved.Id && item.Kind == "note_changed");
    }

    [Fact]
    public async Task Lan_line_note_edit_rejects_unowned_bill()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-note-no-table-{Guid.NewGuid():N}.db");
        var store = new SqliteOpenBillStore(path);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-NOTE-NO-TABLE");
        cart.Add(new Product("tea", "Trà", 20_000m, "Trà"));
        var saved = await store.SaveAsync(OpenBill.Capture("bill-note-no-table", cart), "cashier", "shift");
        var command = new LanChangeBillLineNoteCommand(Guid.NewGuid(), saved.Id, saved.Revision, 0,
            LanBillLine.Fingerprint(saved.RestoreCart().Lines[0]), "ít đá");

        var result = await store.ChangeLineNoteAsync(command, "cashier", "shift");

        Assert.Equal(LanBillEditOutcome.Conflict, result.Outcome);
        Assert.Equal(saved.Revision, result.Revision);
        Assert.Equal(string.Empty, (await store.FindAsync(saved.Id))!.RestoreCart().Lines[0].Note);
        Assert.Null(await store.FindLineNoteReceiptAsync(command, "cashier", "shift"));
    }

    [Fact]
    public async Task Lan_line_note_edit_rejects_merge_into_prepared_line()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-note-merge-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var store = new SqliteOpenBillStore(path);
        var cart = new Cart();
        cart.AssignOrderCode("ORD-NOTE-MERGE");
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        var product = new Product("tea", "Trà", 20_000m, "Trà");
        cart.AddConfigured(product, [], quantity: 1);
        cart.AddConfigured(product, [], "merge", quantity: 1);
        cart.MarkPreparationSent([cart.Lines[1]]);
        var saved = await store.SaveAsync(OpenBill.Capture("bill-note-merge", cart), "cashier", "shift");
        var command = new LanChangeBillLineNoteCommand(Guid.NewGuid(), saved.Id, saved.Revision, 0,
            LanBillLine.Fingerprint(saved.RestoreCart().Lines[0]), "merge");

        var result = await store.ChangeLineNoteAsync(command, "cashier", "shift");

        Assert.Equal(LanBillEditOutcome.Conflict, result.Outcome);
        var restored = (await store.FindAsync(saved.Id))!.RestoreCart();
        Assert.Equal(2, restored.Lines.Count);
        Assert.Equal(PreparationLineStatus.New, restored.Lines[0].PreparationStatus);
        Assert.Equal(PreparationLineStatus.Sent, restored.Lines[1].PreparationStatus);
        Assert.Null(await store.FindLineNoteReceiptAsync(command, "cashier", "shift"));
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
    public async Task Lan_release_payment_reopens_bill_deletes_empty_session_updates_table_and_replays_once()
    {
        var path = Path.Combine(Path.GetTempPath(), $"open-bills-release-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var products = new SqliteProductStore(path);
        await products.SaveAsync(new Product("tea", "TrÃ ", 20_000m, "TrÃ "));
        var tables = new SqliteDiningTableStore(path);
        var tableRevision = (await tables.TablesAsync()).Single(table => table.Id == "table").UpdatedAt!.Value.ToString("O");
        var bills = new SqliteOpenBillStore(path);
        var created = await bills.CreatePlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", tableRevision, [new("tea", 1)]),
            "cashier", "shift");
        Assert.Equal(LanCreateBillOutcome.Applied, created.Outcome);
        var locked = await bills.LockAsync(new LanLockBillCommand(Guid.NewGuid(), created.BillId!, created.Revision!.Value), "cashier", "shift");
        Assert.Equal(LanBillLockOutcome.Applied, locked.Outcome);
        var lockedBill = (await bills.FindAsync(created.BillId!))!;
        var session = PaymentSession.Create(lockedBill.OrderCode, lockedBill.RestoreCart().Total, "cashier", "Thu ngÃ¢n", "shift",
            snapshotKey: lockedBill.RestoreCart().PaymentSnapshotKey());
        await new SqliteOrderStore(path).SavePaymentSessionAsync(session);
        var beforeTable = (await tables.TablesAsync()).Single(table => table.Id == "table");
        var command = new LanReleasePaymentCommand(Guid.NewGuid(), created.BillId!, locked.Revision!.Value,
            "table", beforeTable.UpdatedAt!.Value.ToString("O"));

        var result = await bills.ReleasePaymentAsync(command, "manager", "shift");

        Assert.Equal(LanReleasePaymentOutcome.Applied, result.Outcome);
        Assert.Equal(created.BillId, result.BillId);
        Assert.Equal(locked.Revision + 1, result.BillRevision);
        Assert.Equal(OpenBillState.Open, result.BillState);
        Assert.Equal("table", result.TableId);
        Assert.Equal(DiningTableStatus.Occupied, result.TableStatus);
        Assert.Null(await new SqliteOrderStore(path).FindPaymentSessionAsync(lockedBill.OrderCode));
        var reopened = (await bills.FindAsync(created.BillId!))!;
        Assert.Equal(OpenBillState.Open, reopened.State);
        Assert.Equal(locked.Revision + 1, reopened.Revision);
        var afterTable = (await tables.TablesAsync()).Single(table => table.Id == "table");
        Assert.Equal(DiningTableStatus.Occupied, afterTable.Status);
        Assert.Equal(lockedBill.OrderCode, afterTable.CurrentOrderCode);
        Assert.NotEqual(beforeTable.UpdatedAt, afterTable.UpdatedAt);
        var auditCount = (await bills.AuditAsync(created.BillId!)).Count;
        var workspaceEvents = (await new SqliteLanWorkspaceStore(path).ReadAsync(null, 0, 64)).Events
            .Where(item => item.EntityId == created.BillId || item.EntityId == "table").ToArray();
        Assert.Contains(workspaceEvents, item => item.Domain == "bill" && item.Kind == "bill.refetch");
        Assert.Contains(workspaceEvents, item => item.Domain == "table" && item.Kind == "table.status_changed");

        Assert.Equal(result with { Outcome = LanReleasePaymentOutcome.Replayed },
            await new SqliteOpenBillStore(path).ReleasePaymentAsync(command, "manager", "shift"));
        Assert.Equal(auditCount, (await bills.AuditAsync(created.BillId!)).Count);
        Assert.Equal(afterTable.UpdatedAt, (await tables.TablesAsync()).Single(table => table.Id == "table").UpdatedAt);
        var replayEvents = (await new SqliteLanWorkspaceStore(path).ReadAsync(null, 0, 64)).Events
            .Where(item => item.EntityId == created.BillId || item.EntityId == "table").ToArray();
        Assert.Equal(workspaceEvents.Length, replayEvents.Length);
        var receipt = await bills.FindReleasePaymentReceiptAsync(command, "manager", "shift");
        Assert.NotNull(receipt);
        Assert.Equal(command, receipt.Command);
        Assert.Equal("manager", receipt.ActorId);
        Assert.Null(await bills.FindReleasePaymentReceiptAsync(command, "cashier", "shift"));
        Assert.Null(await bills.FindReleasePaymentReceiptAsync(command with { ExpectedBillRevision = command.ExpectedBillRevision - 1 }, "manager", "shift"));
        Assert.Equal(LanReleasePaymentOutcome.ChangedIntent,
            (await bills.ReleasePaymentAsync(command with { ExpectedTableRevision = beforeTable.UpdatedAt!.Value.AddTicks(1).ToString("O") }, "manager", "shift")).Outcome);
        Assert.Equal(LanReleasePaymentOutcome.ChangedIntent,
            (await bills.ReleasePaymentAsync(command, "manager", "other-shift")).Outcome);
    }

    [Fact]
    public async Task Lan_release_payment_rejects_stale_nonempty_missing_or_changed_table_state_with_safe_state()
    {
        var missingPath = Path.Combine(Path.GetTempPath(), $"open-bills-release-missing-{Guid.NewGuid():N}.db");
        var missing = await new SqliteOpenBillStore(missingPath).ReleasePaymentAsync(
            new LanReleasePaymentCommand(Guid.NewGuid(), "missing", 1, null, null), "cashier", "shift");
        Assert.Equal(LanReleasePaymentOutcome.Missing, missing.Outcome);

        var path = Path.Combine(Path.GetTempPath(), $"open-bills-release-conflict-{Guid.NewGuid():N}.db");
        await SeedTablesAsync(path);
        var products = new SqliteProductStore(path);
        await products.SaveAsync(new Product("tea", "TrÃ ", 20_000m, "TrÃ "));
        var tables = new SqliteDiningTableStore(path);
        var tableRevision = (await tables.TablesAsync()).Single(table => table.Id == "table").UpdatedAt!.Value.ToString("O");
        var bills = new SqliteOpenBillStore(path);
        var created = await bills.CreatePlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", tableRevision, [new("tea", 1)]),
            "cashier", "shift");
        var locked = await bills.LockAsync(new LanLockBillCommand(Guid.NewGuid(), created.BillId!, created.Revision!.Value), "cashier", "shift");
        var lockedBill = (await bills.FindAsync(created.BillId!))!;
        var currentTable = (await tables.TablesAsync()).Single(table => table.Id == "table");
        var command = new LanReleasePaymentCommand(Guid.NewGuid(), created.BillId!, locked.Revision!.Value,
            "table", currentTable.UpdatedAt!.Value.ToString("O"));

        var stale = await bills.ReleasePaymentAsync(command with { CommandId = Guid.NewGuid(), ExpectedBillRevision = locked.Revision!.Value - 1 }, "cashier", "shift");
        Assert.Equal(LanReleasePaymentOutcome.Conflict, stale.Outcome);
        Assert.Equal(locked.Revision, stale.BillRevision);
        Assert.Equal(OpenBillState.PaymentInProgress, stale.BillState);
        Assert.Equal("table", stale.TableId);
        Assert.Equal(currentTable.UpdatedAt!.Value.ToString("O"), stale.TableRevision);

        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET UpdatedAt = ? WHERE Id = ?", DateTimeOffset.UtcNow.AddMinutes(1).ToString("O"), "table");
        var tableMismatch = await bills.ReleasePaymentAsync(command with { CommandId = Guid.NewGuid() }, "cashier", "shift");
        Assert.Equal(LanReleasePaymentOutcome.Conflict, tableMismatch.Outcome);
        Assert.Equal(locked.Revision, tableMismatch.BillRevision);
        Assert.Equal("table", tableMismatch.TableId);
        Assert.NotEqual(command.ExpectedTableRevision, tableMismatch.TableRevision);

        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET UpdatedAt = ?, CurrentOrderCode = ? WHERE Id = ?", command.ExpectedTableRevision, "OTHER", "table");
        var reassigned = await bills.ReleasePaymentAsync(command with { CommandId = Guid.NewGuid() }, "cashier", "shift");
        Assert.Equal(LanReleasePaymentOutcome.Conflict, reassigned.Outcome);
        Assert.Null(reassigned.TableId);

        using (var db = new SQLite.SQLiteConnection(path))
        {
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ?, Status = ?, UpdatedAt = ? WHERE Id = ?",
                lockedBill.OrderCode, (int)DiningTableStatus.AwaitingPayment, command.ExpectedTableRevision, "table");
            db.Execute("UPDATE dining_areas SET IsArchived = 1 WHERE Id = ?", "area");
        }
        var archivedArea = await bills.ReleasePaymentAsync(command with { CommandId = Guid.NewGuid() }, "cashier", "shift");
        Assert.Equal(LanReleasePaymentOutcome.Conflict, archivedArea.Outcome);
        Assert.Null(archivedArea.TableId);

        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_areas SET IsArchived = 0 WHERE Id = ?", "area");
        var session = PaymentSession.Create(lockedBill.OrderCode, lockedBill.RestoreCart().Total, "cashier", "Thu ngÃ¢n", "shift",
            snapshotKey: lockedBill.RestoreCart().PaymentSnapshotKey())
            .AddSucceededCash(lockedBill.RestoreCart().Total, lockedBill.RestoreCart().Total, DateTimeOffset.UtcNow);
        await new SqliteOrderStore(path).SavePaymentSessionAsync(session);
        var nonEmpty = await bills.ReleasePaymentAsync(command with { CommandId = Guid.NewGuid() }, "cashier", "shift");
        Assert.Equal(LanReleasePaymentOutcome.Conflict, nonEmpty.Outcome);
        Assert.NotNull(await new SqliteOrderStore(path).FindPaymentSessionAsync(lockedBill.OrderCode));
        Assert.Null(await bills.FindReleasePaymentReceiptAsync(command, "cashier", "shift"));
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
