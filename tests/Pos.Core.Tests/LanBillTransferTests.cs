using System.Text.Json;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class LanBillTransferTests
{
    private static async Task<(string Path, SqliteOpenBillStore Store, LanTransferBillCommand Command)> FixtureAsync()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"transfer-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("source", "area", "Nguồn"));
        await tables.SaveTableAsync(new("target", "area", "Đích"));
        var cart = new Cart();
        cart.AssignOrderCode("TRANSFER-1");
        cart.AttachDiningTable(new("source", "Nguồn", "area", "Trệt"));
        cart.AddConfigured(new Product("tea", "Trà", 20_000m, "Trà"), [], "ít đá", 2);
        var store = new SqliteOpenBillStore(path);
        var bill = await store.SaveAsync(OpenBill.Capture("bill", cart), "actor", "shift");
        var states = await tables.TablesAsync();
        return (path, store, new(Guid.NewGuid(), bill.Id, bill.Revision, "source",
            states.Single(x => x.Id == "source").UpdatedAt!.Value.ToString("O"), "target",
            states.Single(x => x.Id == "target").UpdatedAt!.Value.ToString("O")));
    }

    [Fact]
    public async Task Move_preserves_snapshot_releases_source_and_replays_without_moving_reassigned_tables()
    {
        var (path, store, command) = await FixtureAsync();
        var original = (await store.FindAsync("bill"))!;
        var before = await new SqliteLanWorkspaceStore(path).CaptureAsync();
        var result = await store.TransferBillAsync(command, "actor", "shift");
        Assert.Equal(LanBillEditOutcome.Applied, result.Outcome);
        Assert.Equal(command.ExpectedRevision + 1, result.Revision);
        Assert.Equal(DiningTableStatus.Available, result.SourceTable!.Status);
        Assert.Equal(DiningTableStatus.Occupied, result.TargetTable!.Status);
        var updated = (await store.FindAsync("bill"))!;
        var oldSnapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(original.CartJson)!;
        var newSnapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(updated.CartJson)!;
        Assert.Equal(JsonSerializer.Serialize(oldSnapshot with { Table = newSnapshot.Table }), updated.CartJson);
        Assert.Equal("target", newSnapshot.Table!.TableId);
        Assert.Equal(original.OrderCode, updated.OrderCode);
        var tables = new SqliteDiningTableStore(path);
        Assert.Null((await tables.TablesAsync()).Single(x => x.Id == "source").CurrentOrderCode);
        Assert.Equal(original.OrderCode, (await tables.TablesAsync()).Single(x => x.Id == "target").CurrentOrderCode);
        var audit = Assert.Single(await tables.AuditEventsAsync());
        Assert.Equal(DiningTableAuditAction.Transferred, audit.Action);
        Assert.Equal("source", audit.SourceTableId);
        Assert.Equal("target", audit.TargetTableId);
        var events = await new SqliteLanWorkspaceStore(path).ReadAsync(before.ServerEpoch, before.HighWatermark, 64);
        Assert.Contains(events.Events, x => x.Kind == "bill.transferred");
        Assert.Equal(2, events.Events.Count(x => x.Kind == "table.status_changed"));
        var receipt = (await store.FindTransferBillReceiptAsync(command, "actor", "shift"))!;
        Assert.Equal(result.SourceTable.Revision, receipt.ResultSourceTableRevision);
        Assert.Equal(result.TargetTable.Revision, receipt.ResultTargetTableRevision);
        await tables.SetTableStatusAsync("source", DiningTableStatus.Occupied, "OTHER");
        var watermark = (await new SqliteLanWorkspaceStore(path).CaptureAsync()).HighWatermark;
        var restart = new SqliteOpenBillStore(path);
        Assert.Equal(LanBillEditOutcome.Replayed, (await restart.TransferBillAsync(command, "actor", "shift")).Outcome);
        Assert.Equal("OTHER", (await tables.TablesAsync()).Single(x => x.Id == "source").CurrentOrderCode);
        Assert.Equal(watermark, (await new SqliteLanWorkspaceStore(path).CaptureAsync()).HighWatermark);
        Assert.Equal(2, (await store.AuditAsync("bill")).Count);
        Assert.Null(await restart.FindTransferBillReceiptAsync(command, "other", "shift"));
        Assert.Null(await restart.FindTransferBillReceiptAsync(command, "actor", "other"));
        Assert.Null(await restart.FindTransferBillReceiptAsync(command with { ExpectedTargetTableRevision = "different" }, "actor", "shift"));
        Assert.Equal(LanBillEditOutcome.Invalid, (await restart.TransferBillAsync(command with { ExpectedRevision = 100 }, "actor", "shift")).Outcome);
    }

    [Fact]
    public async Task Journal_fault_rolls_back_both_tables_bill_audits_receipt_and_events()
    {
        var (path, store, command) = await FixtureAsync();
        var original = await store.FindAsync("bill");
        var snapshot = await new SqliteLanWorkspaceStore(path).CaptureAsync();
        using var db = new SQLiteConnection(path);
        db.Execute("CREATE TRIGGER reject_transfer BEFORE INSERT ON lan_workspace_events WHEN NEW.Kind = 'bill.transferred' BEGIN SELECT RAISE(ABORT, 'forced transfer failure'); END");
        await Assert.ThrowsAnyAsync<Exception>(() => store.TransferBillAsync(command, "actor", "shift"));
        Assert.Equal(original, await store.FindAsync("bill"));
        var tables = await new SqliteDiningTableStore(path).TablesAsync();
        Assert.Equal(command.ExpectedSourceTableRevision, tables.Single(x => x.Id == "source").UpdatedAt!.Value.ToString("O"));
        Assert.Equal(command.ExpectedTargetTableRevision, tables.Single(x => x.Id == "target").UpdatedAt!.Value.ToString("O"));
        Assert.Single(await store.AuditAsync("bill"));
        Assert.Empty(await new SqliteDiningTableStore(path).AuditEventsAsync());
        Assert.Null(await store.FindTransferBillReceiptAsync(command, "actor", "shift"));
        Assert.Equal(snapshot.HighWatermark, (await new SqliteLanWorkspaceStore(path).CaptureAsync()).HighWatermark);
    }

    [Theory]
    [InlineData("bill-revision")]
    [InlineData("source-revision")]
    [InlineData("target-revision")]
    [InlineData("ownership")]
    [InlineData("target-busy")]
    [InlineData("target-archived")]
    [InlineData("area-archived")]
    [InlineData("reservation-columns")]
    [InlineData("deposit")]
    [InlineData("payment-lock")]
    [InlineData("payment-session")]
    [InlineData("paid-order")]
    public async Task Stale_or_unsafe_transfer_has_safe_conflict_and_no_receipt(string kind)
    {
        var (path, store, command) = await FixtureAsync();
        if (kind == "bill-revision") command = command with { ExpectedRevision = 999 };
        if (kind == "source-revision") command = command with { ExpectedSourceTableRevision = "old" };
        if (kind == "target-revision") command = command with { ExpectedTargetTableRevision = "old" };
        using (var db = new SQLiteConnection(path))
        {
            if (kind == "payment-session") db.Execute("INSERT INTO payment_sessions (Id, OrderCode) VALUES ('session', 'TRANSFER-1')");
            if (kind == "paid-order") db.Execute("INSERT INTO orders (Code) VALUES ('TRANSFER-1')");
            if (kind == "ownership") db.Execute("UPDATE dining_tables SET CurrentOrderCode = 'OTHER' WHERE Id = 'source'");
            if (kind == "target-busy") db.Execute("UPDATE dining_tables SET Status = ?, CurrentOrderCode = 'OTHER' WHERE Id = 'target'", (int)DiningTableStatus.Occupied);
            if (kind == "target-archived") db.Execute("UPDATE dining_tables SET IsArchived = 1 WHERE Id = 'target'");
            if (kind == "area-archived") db.Execute("UPDATE dining_areas SET IsArchived = 1 WHERE Id = 'area'");
            if (kind == "reservation-columns") db.Execute("UPDATE dining_tables SET ReservationActorId = 'OTHER' WHERE Id = 'target'");
        }
        if (kind == "deposit")
        {
            var bill = (await store.FindAsync("bill"))!;
            var cart = bill.RestoreCart();
            cart.AttachReservation(new("reservation", "UAT", "***123", "source", "Nguồn", "area", "Trệt", 50_000m));
            var saved = await store.SaveAsync(OpenBill.Capture(bill.Id, cart, bill.Revision), "actor", "shift");
            command = command with { ExpectedRevision = saved.Revision,
                ExpectedSourceTableRevision = (await new SqliteDiningTableStore(path).TablesAsync()).Single(x => x.Id == "source").UpdatedAt!.Value.ToString("O") };
        }
        if (kind == "payment-lock") await store.LockAsync(new LanLockBillCommand(Guid.NewGuid(), "bill", command.ExpectedRevision), "actor", "shift");
        var original = await store.FindAsync("bill");
        var result = await store.TransferBillAsync(command, "actor", "shift");
        Assert.Equal(LanBillEditOutcome.Conflict, result.Outcome);
        Assert.Equal(original!.Revision, result.CurrentBill!.Revision);
        Assert.NotNull(result.SourceTable);
        Assert.NotNull(result.TargetTable);
        Assert.Equal(original, await store.FindAsync("bill"));
        Assert.Null(await store.FindTransferBillReceiptAsync(command, "actor", "shift"));
        Assert.Empty(await new SqliteDiningTableStore(path).AuditEventsAsync());
    }

    [Fact]
    public async Task Prepared_move_adds_routing_notice_without_resending_or_rewriting_original_ticket()
    {
        var (path, store, command) = await FixtureAsync();
        var original = (await store.FindAsync("bill"))!;
        var cart = original.RestoreCart();
        cart.MarkPreparationSent(cart.Lines);
        var prepared = await store.SaveAsync(OpenBill.Capture(original.Id, cart, original.Revision), "actor", "shift");
        command = command with { ExpectedRevision = prepared.Revision,
            ExpectedSourceTableRevision = (await new SqliteDiningTableStore(path).TablesAsync()).Single(x => x.Id == "source").UpdatedAt!.Value.ToString("O") };
        var ticket = new KitchenTicket("ticket", prepared.OrderCode, "Nguồn", "bar", "Bar", KitchenTicketKind.New,
            cart.Lines.Select(KitchenTicket.ToLine).ToArray(), DateTimeOffset.UtcNow, "actor", "shift");
        var kitchen = new SqliteKitchenTicketStore(path);
        await kitchen.SaveTicketAsync(ticket);
        Assert.Equal(LanBillEditOutcome.Applied, (await store.TransferBillAsync(command, "actor", "shift")).Outcome);
        var tickets = await kitchen.RecentTicketsAsync();
        Assert.Equal(JsonSerializer.Serialize(ticket), JsonSerializer.Serialize(tickets.Single(x => x.Id == ticket.Id)));
        Assert.Equal("Đích", Assert.Single(tickets, x => x.Kind == KitchenTicketKind.Routing).TableName);
        Assert.Equal(PreparationLineStatus.Sent, (await store.FindAsync("bill"))!.RestoreCart().Lines.Single().PreparationStatus);
        Assert.Equal(LanBillEditOutcome.Replayed, (await store.TransferBillAsync(command, "actor", "shift")).Outcome);
        Assert.Equal(2, (await kitchen.RecentTicketsAsync()).Count);
        Assert.Single(await kitchen.TicketsByOrderAsync(prepared.OrderCode));
    }

    [Fact]
    public async Task Two_bills_competing_for_observed_target_commit_only_one_transfer()
    {
        var (path, store, first) = await FixtureAsync();
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveTableAsync(new("other", "area", "Khác"));
        var cart = new Cart(); cart.AssignOrderCode("TRANSFER-2");
        cart.AttachDiningTable(new("other", "Khác", "area", "Trệt"));
        cart.Add(new Product("coffee", "Cà phê", 30_000m, "Trà"));
        var bill = await store.SaveAsync(OpenBill.Capture("other-bill", cart), "actor", "shift");
        var second = new LanTransferBillCommand(Guid.NewGuid(), bill.Id, bill.Revision, "other",
            (await tables.TablesAsync()).Single(x => x.Id == "other").UpdatedAt!.Value.ToString("O"),
            first.TargetTableId, first.ExpectedTargetTableRevision);
        var results = await Task.WhenAll(store.TransferBillAsync(first, "actor", "shift"),
            new SqliteOpenBillStore(path).TransferBillAsync(second, "actor", "shift"));
        Assert.Single(results, x => x.Outcome == LanBillEditOutcome.Applied);
        Assert.Single(results, x => x.Outcome == LanBillEditOutcome.Conflict);
        var winner = results[0].Outcome == LanBillEditOutcome.Applied ? first : second;
        var loser = winner == first ? second : first;
        Assert.NotNull(await store.FindTransferBillReceiptAsync(winner, "actor", "shift"));
        Assert.Null(await store.FindTransferBillReceiptAsync(loser, "actor", "shift"));
        Assert.Equal(DiningTableStatus.Occupied, (await tables.TablesAsync()).Single(x => x.Id == loser.SourceTableId).Status);
        Assert.Single(await tables.AuditEventsAsync());
    }
}
