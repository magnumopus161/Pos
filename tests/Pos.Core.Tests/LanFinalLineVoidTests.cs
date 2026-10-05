using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class LanFinalLineVoidTests
{
    private static async Task<(string Path, SqliteOpenBillStore Store, LanVoidFinalLineCommand Command)> FixtureAsync()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"final-line-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        var cart = new Cart();
        cart.AssignOrderCode("FINAL-1");
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        cart.AddConfigured(new Product("tea", "Trà", 20_000m, "Trà"), [], "ít đá", 2);
        var store = new SqliteOpenBillStore(path);
        var bill = await store.SaveAsync(OpenBill.Capture("bill", cart), "actor", "shift");
        var table = Assert.Single(await tables.TablesAsync());
        return (path, store, new(Guid.NewGuid(), bill.Id, bill.Revision,
            LanBillLine.Fingerprint(bill.RestoreCart().Lines.Single()), table.Id, table.UpdatedAt!.Value.ToString("O")));
    }

    [Fact]
    public async Task Void_preserves_history_releases_table_and_replays_exact_receipt_after_restart()
    {
        var (path, store, command) = await FixtureAsync();
        var original = (await store.FindAsync("bill"))!;
        var before = await new SqliteLanWorkspaceStore(path).CaptureAsync();
        var applied = await store.VoidFinalLineAsync(command, "actor", "shift");
        Assert.Equal(LanBillEditOutcome.Applied, applied.Outcome);
        Assert.Equal(OpenBillState.Voided, applied.CurrentBill!.State);
        Assert.Equal(DiningTableStatus.Available, applied.CurrentTable!.Status);
        Assert.NotEqual(command.ExpectedTableRevision, applied.CurrentTable.Revision);
        var stored = (await store.FindAsync("bill"))!;
        Assert.Equal(original.CartJson, stored.CartJson);
        Assert.Equal(original.Revision + 1, stored.Revision);
        Assert.Empty(await store.ActiveAsync());
        var table = Assert.Single(await new SqliteDiningTableStore(path).TablesAsync());
        Assert.Null(table.CurrentOrderCode);
        var receipt = (await store.FindVoidFinalLineReceiptAsync(command, "actor", "shift"))!;
        Assert.Equal(command, receipt.Command);
        Assert.Equal(applied.Revision, receipt.ResultRevision);
        Assert.Equal(applied.CurrentTable.Revision, receipt.ResultTableRevision);
        var after = await new SqliteLanWorkspaceStore(path).CaptureAsync();
        Assert.Empty(after.Bills);
        Assert.Contains(after.Tombstones, x => x.BillId == "bill" && x.FinalState == OpenBillState.Voided);
        var events = await new SqliteLanWorkspaceStore(path).ReadAsync(before.ServerEpoch, before.HighWatermark, 64);
        Assert.Contains(events.Events, x => x.Kind == "bill.voided");
        Assert.Contains(events.Events, x => x.Kind == "table.status_changed");
        var restart = new SqliteOpenBillStore(path);
        Assert.Equal(LanBillEditOutcome.Replayed, (await restart.VoidFinalLineAsync(command, "actor", "shift")).Outcome);
        Assert.Equal(after.HighWatermark, (await new SqliteLanWorkspaceStore(path).CaptureAsync()).HighWatermark);
        Assert.Equal(2, (await store.AuditAsync("bill")).Count);
        var tableAudit = Assert.Single(await new SqliteDiningTableStore(path).AuditEventsAsync());
        Assert.Equal("actor", tableAudit.ActorId);
        Assert.Equal("shift", tableAudit.WorkSessionId);
        Assert.Equal("FINAL-1", tableAudit.SourceOrderCode);
        Assert.Contains("final_line_voided", tableAudit.Details);
        Assert.Null(await restart.FindVoidFinalLineReceiptAsync(command, "other", "shift"));
        Assert.Null(await restart.FindVoidFinalLineReceiptAsync(command, "actor", "other"));
        Assert.Null(await restart.FindVoidFinalLineReceiptAsync(command with { ExpectedTableRevision = "changed" }, "actor", "shift"));
        Assert.Equal(LanBillEditOutcome.Invalid, (await restart.VoidFinalLineAsync(command with { TableId = "other" }, "actor", "shift")).Outcome);
    }

    [Fact]
    public async Task Event_failure_rolls_back_bill_table_audit_and_receipt()
    {
        var (path, store, command) = await FixtureAsync();
        var original = await store.FindAsync("bill");
        var before = await new SqliteLanWorkspaceStore(path).CaptureAsync();
        using var db = new SQLiteConnection(path);
        db.Execute("CREATE TRIGGER reject_final_void BEFORE INSERT ON lan_workspace_events WHEN NEW.Kind = 'bill.voided' BEGIN SELECT RAISE(ABORT, 'forced void failure'); END");
        await Assert.ThrowsAnyAsync<Exception>(() => store.VoidFinalLineAsync(command, "actor", "shift"));
        Assert.Equal(original, await store.FindAsync("bill"));
        Assert.Equal(command.ExpectedTableRevision, Assert.Single(await new SqliteDiningTableStore(path).TablesAsync()).UpdatedAt!.Value.ToString("O"));
        Assert.Single(await store.AuditAsync("bill"));
        Assert.Empty(await new SqliteDiningTableStore(path).AuditEventsAsync());
        Assert.Null(await store.FindVoidFinalLineReceiptAsync(command, "actor", "shift"));
        Assert.Equal(before.HighWatermark, (await new SqliteLanWorkspaceStore(path).CaptureAsync()).HighWatermark);
        db.Execute("DROP TRIGGER reject_final_void");
        Assert.Equal(LanBillEditOutcome.Applied, (await store.VoidFinalLineAsync(command, "actor", "shift")).Outcome);
    }

    [Theory]
    [InlineData("revision")]
    [InlineData("table-revision")]
    [InlineData("table-id")]
    [InlineData("fingerprint")]
    [InlineData("second-line")]
    [InlineData("prepared")]
    [InlineData("payment-lock")]
    [InlineData("reservation")]
    [InlineData("ownership")]
    [InlineData("archived-table")]
    [InlineData("archived-area")]
    [InlineData("kitchen-ticket")]
    public async Task Stale_or_unsafe_intent_conflicts_with_safe_current_state_without_receipt(string kind)
    {
        var (path, store, command) = await FixtureAsync();
        if (kind == "revision") command = command with { ExpectedRevision = command.ExpectedRevision + 1 };
        if (kind == "table-revision") command = command with { ExpectedTableRevision = "stale" };
        if (kind == "table-id") command = command with { TableId = "other" };
        if (kind == "fingerprint") command = command with { ExpectedLineFingerprint = new string('F', 64) };
        if (kind is "second-line" or "prepared" or "reservation")
        {
            var bill = (await store.FindAsync("bill"))!;
            var cart = bill.RestoreCart();
            if (kind == "second-line") cart.Add(new Product("coffee", "Cà phê", 30_000m, "Cà phê"));
            else if (kind == "reservation") cart.AttachReservation(new("reservation", "UAT", "***123", "table", "Bàn 1", "area", "Trệt", 50_000m));
            else cart.MarkPreparationSent(cart.Lines);
            var changed = await store.SaveAsync(OpenBill.Capture(bill.Id, cart, bill.Revision), "actor", "shift");
            var table = Assert.Single(await new SqliteDiningTableStore(path).TablesAsync());
            command = command with { ExpectedRevision = changed.Revision, ExpectedTableRevision = table.UpdatedAt!.Value.ToString("O"),
                ExpectedLineFingerprint = LanBillLine.Fingerprint(changed.RestoreCart().Lines[0]) };
        }
        using (var db = new SQLiteConnection(path))
        {
            if (kind == "ownership") db.Execute("UPDATE dining_tables SET CurrentOrderCode = 'OTHER' WHERE Id = 'table'");
            if (kind == "archived-table") db.Execute("UPDATE dining_tables SET IsArchived = 1 WHERE Id = 'table'");
            if (kind == "archived-area") db.Execute("UPDATE dining_areas SET IsArchived = 1 WHERE Id = 'area'");
            if (kind == "kitchen-ticket") db.Execute("INSERT INTO kitchen_tickets (Id, OrderCode) VALUES ('ticket', 'FINAL-1')");
        }
        if (kind == "payment-lock") await store.LockAsync(new(Guid.NewGuid(), "bill", command.ExpectedRevision), "actor", "shift");
        var before = await store.FindAsync("bill");
        var result = await store.VoidFinalLineAsync(command, "actor", "shift");
        Assert.Equal(LanBillEditOutcome.Conflict, result.Outcome);
        Assert.Equal(before!.Revision, result.Revision);
        Assert.Equal(before.State, result.CurrentBill!.State);
        Assert.Equal(DiningTableStatus.Occupied, result.CurrentTable!.Status);
        Assert.Equal(before, await store.FindAsync("bill"));
        Assert.Null(await store.FindVoidFinalLineReceiptAsync(command, "actor", "shift"));
    }

    [Fact]
    public async Task Two_stores_on_one_revision_commit_only_one_void()
    {
        var (path, first, command) = await FixtureAsync();
        var second = new SqliteOpenBillStore(path);
        var other = command with { CommandId = Guid.NewGuid() };
        var results = await Task.WhenAll(first.VoidFinalLineAsync(command, "actor", "shift"), second.VoidFinalLineAsync(other, "actor", "shift"));
        Assert.Single(results, x => x.Outcome == LanBillEditOutcome.Applied);
        Assert.Single(results, x => x.Outcome == LanBillEditOutcome.Conflict && x.CurrentBill!.State == OpenBillState.Voided);
        Assert.Equal(2, (await first.AuditAsync("bill")).Count);
        Assert.Equal(2, (await first.FindAsync("bill"))!.Revision);
    }
}

internal static class LanVoidTestSnapshotExtensions
{
    internal static Task<LanWorkspaceSnapshot> CaptureAsync(this SqliteLanWorkspaceStore store) =>
        store.CaptureAsync(new LanActor("actor", "Actor", "shift"), new([], [], [], 64, 8, true, [], true, true, true));
}
