using System.Text.Json;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class LanBillMergeTests
{
    private static async Task<(string Path, SqliteOpenBillStore Store, LanMergeBillCommand Command)> FixtureAsync(bool prepared = false)
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"merge-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        var store = new SqliteOpenBillStore(path);
        foreach (var id in new[] { "source", "target", "third" })
        {
            await tables.SaveTableAsync(new(id, "area", id));
            var cart = new Cart();
            cart.AssignOrderCode("MERGE-" + id);
            cart.AttachDiningTable(new(id, id, "area", "Trệt"));
            cart.AddConfigured(new Product("tea", "Trà", 20_000m, "Trà"), [], id + " note", 2);
            if (prepared) cart.MarkPreparationSent(cart.Lines);
            await store.SaveAsync(OpenBill.Capture(id, cart), "actor", "shift");
        }
        var states = await tables.TablesAsync();
        return (path, store, new(Guid.NewGuid(), "source", 1, "target", 1, "source",
            states.Single(x => x.Id == "source").UpdatedAt!.Value.ToString("O"), "target",
            states.Single(x => x.Id == "target").UpdatedAt!.Value.ToString("O")));
    }

    [Fact]
    public async Task Merge_preserves_exact_lines_and_money_then_replays_without_touching_reassigned_source()
    {
        var (path, store, command) = await FixtureAsync();
        var source = (await store.FindAsync("source"))!;
        var target = (await store.FindAsync("target"))!;
        var before = await new SqliteLanWorkspaceStore(path).CaptureAsync();
        var result = await store.MergeBillAsync(command, "actor", "shift");
        Assert.Equal(LanBillEditOutcome.Applied, result.Outcome);
        Assert.Equal(OpenBillState.Merged, (await store.FindAsync("source"))!.State);
        var merged = (await store.FindAsync("target"))!;
        Assert.Equal(JsonSerializer.Serialize(target.RestoreCart().Lines.Concat(source.RestoreCart().Lines)),
            JsonSerializer.Serialize(merged.RestoreCart().Lines));
        Assert.Equal(source.RestoreCart().Total + target.RestoreCart().Total, merged.RestoreCart().Total);
        Assert.Equal(DiningTableStatus.Available, result.SourceTable!.Status);
        Assert.Equal(DiningTableStatus.Occupied, result.TargetTable!.Status);
        Assert.NotEqual(command.ExpectedTargetTableRevision, result.TargetTable.Revision);
        var hints = await new SqliteLanWorkspaceStore(path).ReadAsync(before.ServerEpoch, before.HighWatermark, 64);
        Assert.Equal(2, hints.Events.Count(x => x.Kind == "bill.merged"));
        Assert.Equal(2, hints.Events.Count(x => x.Kind == "table.status_changed"));
        Assert.Single(await new SqliteDiningTableStore(path).AuditEventsAsync());
        Assert.Equal(command, (await store.FindMergeBillReceiptAsync(command, "actor", "shift"))!.Command);
        Assert.Null(await store.FindMergeBillReceiptAsync(command, "other", "shift"));
        Assert.Null(await store.FindMergeBillReceiptAsync(command, "actor", "other"));
        Assert.Null(await store.FindMergeBillReceiptAsync(command with { ExpectedTargetRevision = 10 }, "actor", "shift"));
        Assert.Equal(LanBillEditOutcome.Invalid, (await store.MergeBillAsync(command with { ExpectedTargetRevision = 10 }, "actor", "shift")).Outcome);
        await new SqliteDiningTableStore(path).SetTableStatusAsync("source", DiningTableStatus.Occupied, "OTHER");
        var watermark = (await new SqliteLanWorkspaceStore(path).CaptureAsync()).HighWatermark;
        Assert.Equal(LanBillEditOutcome.Replayed, (await new SqliteOpenBillStore(path).MergeBillAsync(command, "actor", "shift")).Outcome);
        Assert.Equal("OTHER", (await new SqliteDiningTableStore(path).TablesAsync()).Single(x => x.Id == "source").CurrentOrderCode);
        Assert.Equal(watermark, (await new SqliteLanWorkspaceStore(path).CaptureAsync()).HighWatermark);
    }

    [Fact]
    public async Task Journal_failure_rolls_back_both_bills_tables_audits_and_receipt()
    {
        var (path, store, command) = await FixtureAsync();
        var source = await store.FindAsync("source"); var target = await store.FindAsync("target");
        var before = await new SqliteLanWorkspaceStore(path).CaptureAsync();
        using var db = new SQLiteConnection(path);
        db.Execute("CREATE TRIGGER reject_merge BEFORE INSERT ON lan_workspace_events WHEN NEW.Kind = 'bill.merged' BEGIN SELECT RAISE(ABORT, 'forced merge failure'); END");
        await Assert.ThrowsAnyAsync<Exception>(() => store.MergeBillAsync(command, "actor", "shift"));
        Assert.Equal(source, await store.FindAsync("source")); Assert.Equal(target, await store.FindAsync("target"));
        Assert.Equal(before.HighWatermark, (await new SqliteLanWorkspaceStore(path).CaptureAsync()).HighWatermark);
        var states = await new SqliteDiningTableStore(path).TablesAsync();
        Assert.Equal(command.ExpectedSourceTableRevision, states.Single(x => x.Id == "source").UpdatedAt!.Value.ToString("O"));
        Assert.Equal(command.ExpectedTargetTableRevision, states.Single(x => x.Id == "target").UpdatedAt!.Value.ToString("O"));
        Assert.Single(await store.AuditAsync("source")); Assert.Single(await store.AuditAsync("target"));
        Assert.Null(await store.FindMergeBillReceiptAsync(command, "actor", "shift"));
        Assert.Empty(await new SqliteDiningTableStore(path).AuditEventsAsync());
    }

    [Theory]
    [InlineData("source-revision")][InlineData("target-revision")][InlineData("source-table")][InlineData("target-table")]
    [InlineData("owner")][InlineData("archive")][InlineData("reservation")][InlineData("payment")][InlineData("order")]
    public async Task Stale_or_unsafe_merge_leaves_both_bills_unchanged(string kind)
    {
        var (path, store, c) = await FixtureAsync();
        using var db = new SQLiteConnection(path);
        if (kind == "source-revision") c = c with { ExpectedSourceRevision = 2 };
        if (kind == "target-revision") c = c with { ExpectedTargetRevision = 2 };
        if (kind == "source-table") c = c with { ExpectedSourceTableRevision = "stale" };
        if (kind == "target-table") c = c with { ExpectedTargetTableRevision = "stale" };
        if (kind == "owner") db.Execute("UPDATE dining_tables SET CurrentOrderCode = 'OTHER' WHERE Id = 'target'");
        if (kind == "archive") db.Execute("UPDATE dining_areas SET IsArchived = 1");
        if (kind == "reservation") db.Execute("UPDATE dining_tables SET ReservationActorId = 'other' WHERE Id = 'target'");
        if (kind == "payment") db.Execute("INSERT INTO payment_sessions (Id, OrderCode) VALUES ('session', 'MERGE-source')");
        if (kind == "order") db.Execute("INSERT INTO orders (Code) VALUES ('MERGE-target')");
        var source = await store.FindAsync("source"); var target = await store.FindAsync("target");
        var result = await store.MergeBillAsync(c, "actor", "shift");
        Assert.Equal(LanBillEditOutcome.Conflict, result.Outcome);
        Assert.NotNull(result.SourceBill); Assert.NotNull(result.TargetBill);
        Assert.Equal(source, await store.FindAsync("source")); Assert.Equal(target, await store.FindAsync("target"));
        Assert.Null(await store.FindMergeBillReceiptAsync(c, "actor", "shift"));
    }

    [Theory]
    [InlineData("vat")][InlineData("customer")][InlineData("branch")][InlineData("discount")]
    [InlineData("capacity")][InlineData("channel")][InlineData("rounding")]
    public async Task Financial_or_metadata_policy_conflict_never_silently_loses_snapshot(string kind)
    {
        var (path, store, c) = await FixtureAsync();
        using var db = new SQLiteConnection(path);
        var source = (await store.FindAsync("source"))!;
        var snapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(source.CartJson)!;
        snapshot = kind switch
        {
            "vat" => snapshot with { VatRate = 0.1m },
            "customer" => snapshot with { Customer = new("synthetic", "UAT", "***", "UAT") },
            "branch" => snapshot with { BranchId = "other" },
            "discount" => snapshot with { Adjustments = [new("discount", PriceAdjustmentSource.Manual, PriceAdjustmentKind.FixedAmount, "UAT", 1, 1)] },
            "capacity" => snapshot with { Lines = Enumerable.Repeat(snapshot.Lines[0], 1000).ToArray() },
            "channel" => snapshot with { SalesChannel = SalesChannel.Takeaway },
            "rounding" => snapshot with { Lines = [new CartLine { Product = new Product("tiny", "UAT", 2, "UAT"), Quantity = 2 }] },
            _ => snapshot
        };
        db.Execute("UPDATE open_bills SET CartJson = ? WHERE Id = 'source'", JsonSerializer.Serialize(snapshot));
        if (kind == "rounding")
        {
            var target = (await store.FindAsync("target"))!;
            var targetSnapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(target.CartJson)!;
            db.Execute("UPDATE open_bills SET CartJson = ? WHERE Id = 'target'", JsonSerializer.Serialize(targetSnapshot with { Lines = snapshot.Lines }));
        }
        var original = await store.FindAsync("source"); var destination = await store.FindAsync("target");
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.MergeBillAsync(c, "actor", "shift")).Outcome);
        Assert.Equal(original, await store.FindAsync("source")); Assert.Equal(destination, await store.FindAsync("target"));
        Assert.Null(await store.FindMergeBillReceiptAsync(c, "actor", "shift"));
    }

    [Fact]
    public async Task Two_sources_racing_same_observed_target_yield_one_commit_and_one_conflict()
    {
        var (path, store, first) = await FixtureAsync();
        var thirdTable = (await new SqliteDiningTableStore(path).TablesAsync()).Single(x => x.Id == "third");
        var second = first with { CommandId = Guid.NewGuid(), SourceBillId = "third", SourceTableId = "third",
            ExpectedSourceTableRevision = thirdTable.UpdatedAt!.Value.ToString("O") };
        var results = await Task.WhenAll(store.MergeBillAsync(first, "actor", "shift"), new SqliteOpenBillStore(path).MergeBillAsync(second, "actor", "shift"));
        Assert.Single(results, x => x.Outcome == LanBillEditOutcome.Applied);
        Assert.Single(results, x => x.Outcome == LanBillEditOutcome.Conflict);
        Assert.Equal(2, (await store.FindAsync("target"))!.Revision);
        Assert.Equal(4, (await store.FindAsync("target"))!.RestoreCart().ItemCount);
        Assert.Equal(1, new[] { await store.FindMergeBillReceiptAsync(first, "actor", "shift"), await store.FindMergeBillReceiptAsync(second, "actor", "shift") }.Count(x => x is not null));
    }

    [Fact]
    public async Task Prepared_merge_keeps_ticket_progress_and_adds_only_routing_notice()
    {
        var (path, store, c) = await FixtureAsync(true);
        var source = (await store.FindAsync("source"))!;
        var ticket = new KitchenTicket("ticket", source.OrderCode, "source", "bar", "Bar", KitchenTicketKind.New,
            source.RestoreCart().Lines.Select(KitchenTicket.ToLine).ToArray(), DateTimeOffset.UtcNow, "actor", "shift");
        var kitchen = new SqliteKitchenTicketStore(path); await kitchen.SaveTicketAsync(ticket);
        Assert.Equal(LanBillEditOutcome.Applied, (await store.MergeBillAsync(c, "actor", "shift")).Outcome);
        var tickets = await kitchen.RecentTicketsAsync();
        Assert.Equal(JsonSerializer.Serialize(ticket), JsonSerializer.Serialize(tickets.Single(t => t.Id == ticket.Id)));
        Assert.Single(tickets, t => t.Kind == KitchenTicketKind.New);
        Assert.Single(tickets, t => t.Kind == KitchenTicketKind.Routing);
        Assert.All((await store.FindAsync("target"))!.RestoreCart().Lines, l => Assert.Equal(PreparationLineStatus.Sent, l.PreparationStatus));
        await store.MergeBillAsync(c, "actor", "shift");
        Assert.Equal(2, (await kitchen.RecentTicketsAsync()).Count);
    }
}
