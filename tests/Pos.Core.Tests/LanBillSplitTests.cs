using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class LanBillSplitTests
{
    private static async Task<(string Path, SqliteOpenBillStore Store, LanSplitBillCommand Command)> SeedAsync()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"split-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Area"));
        await tables.SaveTableAsync(new("source", "area", "Source"));
        await tables.SaveTableAsync(new("target", "area", "Target"));
        var cart = new Cart(); cart.AssignOrderCode("SPLIT-SEED");
        cart.AttachDiningTable(new("source", "Source", "area", "Area"));
        cart.AddConfigured(new Product("tea", "Tea", 20000, "Tea"), [], "keep", 3);
        var store = new SqliteOpenBillStore(path);
        await store.SaveAsync(OpenBill.Capture("bill", cart), "actor", "shift");
        var observed = await tables.TablesAsync();
        return (path, store, new(Guid.NewGuid(), "bill", 1, "source",
            observed.Single(t => t.Id == "source").UpdatedAt!.Value.ToString("O"), "target",
            observed.Single(t => t.Id == "target").UpdatedAt!.Value.ToString("O"),
            [new(0, LanBillLine.Fingerprint(cart.Lines[0]), 1)]));
    }

    [Fact]
    public async Task Different_sources_competing_for_same_target_have_one_commit_and_no_loser_changes()
    {
        var f = await SeedAsync();
        var tables = new SqliteDiningTableStore(f.Path);
        await tables.SaveTableAsync(new("other-source", "area", "Other source"));
        var cart = new Cart(); cart.AssignOrderCode("SPLIT-OTHER");
        cart.AttachDiningTable(new("other-source", "Other source", "area", "Area"));
        cart.AddConfigured(new Product("tea", "Tea", 20000, "Tea"), [], "keep", 3);
        var other = new SqliteOpenBillStore(f.Path);
        await other.SaveAsync(OpenBill.Capture("other-bill", cart), "actor", "shift");
        var observed = (await tables.TablesAsync()).Single(t => t.Id == "other-source");
        var second = f.Command with { CommandId = Guid.NewGuid(), SourceBillId = "other-bill",
            SourceTableId = "other-source", ExpectedSourceTableRevision = observed.UpdatedAt!.Value.ToString("O") };
        var commands = new[] { f.Command, second };
        var results = await Task.WhenAll(f.Store.SplitBillAsync(commands[0], "actor", "shift"),
            other.SplitBillAsync(commands[1], "actor", "shift"));
        Assert.Single(results, r => r.Outcome == LanBillEditOutcome.Applied);
        Assert.Single(results, r => r.Outcome == LanBillEditOutcome.Conflict);
        var loser = Array.FindIndex(results, r => r.Outcome == LanBillEditOutcome.Conflict);
        var unchanged = (await f.Store.FindAsync(commands[loser].SourceBillId))!;
        Assert.Equal(1, unchanged.Revision);
        Assert.Equal(3, unchanged.RestoreCart().Lines.Single().Quantity);
        Assert.Null(await f.Store.FindSplitBillReceiptAsync(commands[loser], "actor", "shift"));
        Assert.Equal(3, (await f.Store.ActiveAsync()).Count);
        var target = (await tables.TablesAsync()).Single(t => t.Id == "target");
        Assert.Equal(results[1 - loser].TargetBill!.OrderCode, target.CurrentOrderCode);
        Assert.Equal(DiningTableStatus.Occupied, target.Status);
        Assert.Equal(DiningTableStatus.Occupied, results[loser].TargetTable!.Status);
    }

    [Theory]
    [InlineData(20000, false)]
    [InlineData(1, true)]
    public async Task Vat_is_preserved_and_rounding_drift_rejects_without_writes(int price, bool rejects)
    {
        var f = await SeedAsync();
        var original = (await f.Store.FindAsync("bill"))!;
        var cart = original.RestoreCart();
        cart.Clear(); cart.AssignOrderCode(original.OrderCode);
        cart.AttachDiningTable(new("source", "Source", "area", "Area"));
        cart.SetVatRate(0.20m);
        cart.AddConfigured(new Product("tea", "Tea", price, "Tea"), [], "keep", 3);
        var saved = await f.Store.SaveAsync(OpenBill.Capture("bill", cart, original.Revision), "actor", "shift");
        var table = (await new SqliteDiningTableStore(f.Path).TablesAsync()).Single(t => t.Id == "source");
        var command = f.Command with { ExpectedSourceRevision = saved.Revision,
            ExpectedSourceTableRevision = table.UpdatedAt!.Value.ToString("O"),
            Lines = [new(0, LanBillLine.Fingerprint(cart.Lines[0]), 1)] };
        var result = await f.Store.SplitBillAsync(command, "actor", "shift");
        if (rejects)
        {
            Assert.Equal(LanBillEditOutcome.Conflict, result.Outcome);
            Assert.Equal(saved, await f.Store.FindAsync("bill"));
            Assert.Single(await f.Store.ActiveAsync());
            Assert.Null(await f.Store.FindSplitBillReceiptAsync(command, "actor", "shift"));
            return;
        }
        Assert.Equal(LanBillEditOutcome.Applied, result.Outcome);
        var source = (await f.Store.FindAsync("bill"))!.RestoreCart();
        var target = (await f.Store.FindAsync(result.TargetBill!.Id))!.RestoreCart();
        Assert.Equal(cart.VatRate, target.VatRate); Assert.Equal(cart.VatRate, source.VatRate);
        Assert.Equal(cart.Tax, source.Tax + target.Tax);
        Assert.Equal(cart.Total, source.Total + target.Total);
    }

    [Fact]
    public async Task Two_stores_on_same_revision_have_one_winner_and_no_loser_receipt()
    {
        var f = await SeedAsync();
        var other = new SqliteOpenBillStore(f.Path);
        var second = f.Command with { CommandId = Guid.NewGuid() };
        var results = await Task.WhenAll(f.Store.SplitBillAsync(f.Command, "actor", "shift"),
            other.SplitBillAsync(second, "actor", "shift"));
        Assert.Single(results, r => r.Outcome == LanBillEditOutcome.Applied);
        var conflict = Assert.Single(results, r => r.Outcome == LanBillEditOutcome.Conflict);
        Assert.Equal(2, conflict.Revision);
        var loser = results[0].Outcome == LanBillEditOutcome.Conflict ? f.Command : second;
        Assert.Null(await f.Store.FindSplitBillReceiptAsync(loser, "actor", "shift"));
        Assert.Equal(2, (await f.Store.ActiveAsync()).Count);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Stale_fingerprint_all_quantity_and_duplicate_selector_leave_state_unchanged(int mode)
    {
        var f = await SeedAsync();
        var before = await f.Store.FindAsync("bill");
        var command = mode switch
        {
            0 => f.Command with { Lines = [f.Command.Lines[0] with { ExpectedLineFingerprint = new string('A', 64) }] },
            1 => f.Command with { Lines = [f.Command.Lines[0] with { Quantity = 3 }] },
            _ => f.Command with { Lines = [f.Command.Lines[0], f.Command.Lines[0]] }
        };
        Assert.Equal(mode == 2 ? LanBillEditOutcome.Invalid : LanBillEditOutcome.Conflict,
            (await f.Store.SplitBillAsync(command, "actor", "shift")).Outcome);
        Assert.Equal(before, await f.Store.FindAsync("bill"));
        Assert.Single(await f.Store.ActiveAsync());
        Assert.Null(await f.Store.FindSplitBillReceiptAsync(command, "actor", "shift"));
        Assert.Equal(DiningTableStatus.Available,
            (await new SqliteDiningTableStore(f.Path).TablesAsync()).Single(t => t.Id == "target").Status);
    }

    [Fact]
    public async Task Configured_sent_line_keeps_option_prices_note_and_preparation_snapshot()
    {
        var f = await SeedAsync();
        var original = (await f.Store.FindAsync("bill"))!;
        var cart = new Cart(); cart.AssignOrderCode(original.OrderCode);
        cart.AttachDiningTable(original.RestoreCart().DiningTable!);
        cart.AddConfigured(new Product("tea", "Tea", 20000, "Tea"),
            [new CartSelectedOption("size", "Size", "large", "Large", 5000)], "less ice", 3);
        cart.MarkPreparationSent(cart.Lines);
        var saved = await f.Store.SaveAsync(OpenBill.Capture("bill", cart, original.Revision), "actor", "shift");
        var sourceTable = (await new SqliteDiningTableStore(f.Path).TablesAsync()).Single(t => t.Id == "source");
        var command = f.Command with { ExpectedSourceRevision = saved.Revision,
            ExpectedSourceTableRevision = sourceTable.UpdatedAt!.Value.ToString("O"),
            Lines = [new(0, LanBillLine.Fingerprint(cart.Lines[0]), 1)] };
        var result = await f.Store.SplitBillAsync(command, "actor", "shift");
        Assert.Equal(LanBillEditOutcome.Applied, result.Outcome);
        var source = (await f.Store.FindAsync("bill"))!.RestoreCart();
        var target = (await f.Store.FindAsync(result.TargetBill!.Id))!.RestoreCart();
        foreach (var line in new[] { Assert.Single(source.Lines), Assert.Single(target.Lines) })
        {
            Assert.Equal(cart.Lines[0].SelectedOptions, line.SelectedOptions);
            Assert.Equal(cart.Lines[0].PreparationStatus, line.PreparationStatus);
            Assert.Equal("less ice", line.Note);
            Assert.Equal(25000m, line.UnitPrice);
        }
        Assert.Equal(cart.Total, source.Total + target.Total);
        Assert.Equal(3, source.Lines[0].Quantity + target.Lines[0].Quantity);
        Assert.Null(await f.Store.FindSplitBillReceiptAsync(command, "actor", "other-shift"));
        Assert.Equal(LanBillEditOutcome.Invalid,
            (await f.Store.SplitBillAsync(command with { Lines = [command.Lines[0] with { Quantity = 2 }] }, "actor", "shift")).Outcome);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Sent_kitchen_quantities_move_without_resending_or_rewriting_original_progress(bool cancelledHistory)
    {
        var f = await SeedAsync();
        var original = (await f.Store.FindAsync("bill"))!;
        var kitchen = new SqliteKitchenTicketStore(f.Path);
        var stations = new[] { new KitchenStation("bar", "Bar", [], true) };
        var ticket = Assert.Single(KitchenTicket.FromCart(original.RestoreCart(), stations, original.OrderCode, "actor", "shift"));
        if (cancelledHistory)
        {
            ticket = ticket with { Lines = [ticket.Lines[0] with { Quantity = 4 }] };
            await kitchen.SaveTicketAsync(ticket);
            await kitchen.SaveTicketAsync(ticket with { Id = "cancel-history", Kind = KitchenTicketKind.Cancel,
                Lines = [ticket.Lines[0] with { Quantity = 1, Status = PreparationLineStatus.Cancelled }] });
            await kitchen.SaveTicketAsync(ticket.ReprintCopy("actor"));
        }
        else await kitchen.SaveTicketAsync(ticket);
        await kitchen.SetLineProgressAsync(ticket.Id, ticket.Lines[0].Id, PreparationLineStatus.InProgress, "cook", "shift");
        var beforeProgress = await kitchen.ProgressAsync(ticket.Id);
        using var db = new SQLite.SQLiteConnection(f.Path);
        var rawBefore = db.ExecuteScalar<string>("SELECT LinesJson FROM kitchen_tickets WHERE Id = ?", ticket.Id);
        var result = await f.Store.SplitBillAsync(f.Command, "actor", "shift");
        Assert.Equal(LanBillEditOutcome.Applied, result.Outcome);
        kitchen = new SqliteKitchenTicketStore(f.Path);
        var source = (await f.Store.FindAsync("bill"))!;
        var target = (await f.Store.FindAsync(result.TargetBill!.Id))!;
        var sourceHistory = await kitchen.TicketsByOrderAsync(source.OrderCode);
        var targetHistory = await kitchen.TicketsByOrderAsync(target.OrderCode);
        Assert.Equal(2, sourceHistory.Sum(t => t.Lines.Sum(l => l.Quantity)));
        Assert.Equal(1, targetHistory.Sum(t => t.Lines.Sum(l => l.Quantity)));
        Assert.Empty(KitchenTicket.FromCart(source.RestoreCart(), stations, source.OrderCode, "actor", history: sourceHistory));
        Assert.Empty(KitchenTicket.FromCart(target.RestoreCart(), stations, target.OrderCode, "actor", history: targetHistory));
        Assert.Equal(beforeProgress, await kitchen.ProgressAsync(ticket.Id));
        Assert.Equal(rawBefore, db.ExecuteScalar<string>("SELECT LinesJson FROM kitchen_tickets WHERE Id = ?", ticket.Id));
        var count = db.ExecuteScalar<int>("SELECT COUNT(*) FROM kitchen_tickets");
        Assert.Equal(cancelledHistory ? 4 : 2, count);
        Assert.Equal(LanBillEditOutcome.Replayed, (await f.Store.SplitBillAsync(f.Command, "actor", "shift")).Outcome);
        Assert.Equal(count, db.ExecuteScalar<int>("SELECT COUNT(*) FROM kitchen_tickets"));
    }

    [Fact]
    public async Task Receipt_failure_rolls_back_bills_tables_and_events()
    {
        var f = await SeedAsync();
        // Initialize lazy receipt ledger before injecting a failure at the transaction's last write.
        await f.Store.FindSplitBillReceiptAsync(f.Command, "actor", "shift");
        using var db = new SQLite.SQLiteConnection(f.Path);
        db.Execute("CREATE TRIGGER reject_split BEFORE INSERT ON lan_bill_split_commands BEGIN SELECT RAISE(ABORT, 'split rollback'); END");
        var tables = new SqliteDiningTableStore(f.Path);
        var beforeTables = await tables.TablesAsync();
        var beforeBill = await f.Store.FindAsync("bill");
        var kitchen = new SqliteKitchenTicketStore(f.Path);
        await kitchen.SaveTicketAsync(Assert.Single(KitchenTicket.FromCart(beforeBill!.RestoreCart(),
            [new KitchenStation("bar", "Bar", [], true)], beforeBill.OrderCode, "actor", "shift")));
        var tickets = db.ExecuteScalar<int>("SELECT COUNT(*) FROM kitchen_tickets");
        var baselines = db.ExecuteScalar<int>("SELECT COUNT(*) FROM kitchen_bill_baselines");
        var events = db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_workspace_events");
        await Assert.ThrowsAnyAsync<Exception>(() => f.Store.SplitBillAsync(f.Command, "actor", "shift"));
        Assert.Equal(beforeBill, await f.Store.FindAsync("bill"));
        Assert.Equal(beforeTables, await tables.TablesAsync());
        Assert.Single(await f.Store.ActiveAsync());
        Assert.Equal(events, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_workspace_events"));
        Assert.Equal(tickets, db.ExecuteScalar<int>("SELECT COUNT(*) FROM kitchen_tickets"));
        Assert.Equal(baselines, db.ExecuteScalar<int>("SELECT COUNT(*) FROM kitchen_bill_baselines"));
        Assert.Null(await f.Store.FindSplitBillReceiptAsync(f.Command, "actor", "shift"));
    }

    [Fact]
    public async Task Split_preserves_note_quantity_money_and_replays_exact_actor_scoped_receipt()
    {
        var path = Path.Combine(Path.GetTempPath(), $"split-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Area"));
        await tables.SaveTableAsync(new("source", "area", "Source"));
        await tables.SaveTableAsync(new("target", "area", "Target"));
        var cart = new Cart(); cart.AssignOrderCode("SPLIT-UAT");
        cart.AttachDiningTable(new("source", "Source", "area", "Area"));
        cart.AddConfigured(new Product("tea", "Tea", 20000, "Tea"), [], "keep", 3);
        var store = new SqliteOpenBillStore(path);
        await store.SaveAsync(OpenBill.Capture("source-bill", cart), "actor", "shift");
        var observed = await tables.TablesAsync();
        var command = new LanSplitBillCommand(Guid.NewGuid(), "source-bill", 1, "source",
            observed.Single(t => t.Id == "source").UpdatedAt!.Value.ToString("O"), "target",
            observed.Single(t => t.Id == "target").UpdatedAt!.Value.ToString("O"),
            [new(0, LanBillLine.Fingerprint(cart.Lines[0]), 1)]);
        var result = await store.SplitBillAsync(command, "actor", "shift");
        Assert.Equal(LanBillEditOutcome.Applied, result.Outcome);
        var source = (await store.FindAsync("source-bill"))!.RestoreCart();
        var target = (await store.FindAsync(result.TargetBill!.Id))!.RestoreCart();
        Assert.Equal(2, source.Lines.Single().Quantity); Assert.Equal(1, target.Lines.Single().Quantity);
        Assert.Equal("keep", target.Lines.Single().Note);
        Assert.Equal(cart.Total, source.Total + target.Total);
        Assert.Equal("target", target.DiningTable!.TableId);
        Assert.NotEqual(command.ExpectedSourceTableRevision, result.SourceTable!.Revision);
        Assert.Equal(LanBillEditOutcome.Replayed, (await store.SplitBillAsync(command, "actor", "shift")).Outcome);
        Assert.NotNull(await store.FindSplitBillReceiptAsync(command, "actor", "shift"));
        Assert.Null(await store.FindSplitBillReceiptAsync(command, "other", "shift"));
        Assert.Null(await store.FindSplitBillReceiptAsync(command with { Lines = [new(0, command.Lines[0].ExpectedLineFingerprint, 2)] }, "actor", "shift"));
        Assert.Equal(LanBillEditOutcome.Conflict, (await store.SplitBillAsync(command with { CommandId = Guid.NewGuid() }, "actor", "shift")).Outcome);
    }
}
