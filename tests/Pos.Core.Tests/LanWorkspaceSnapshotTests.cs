using System.Text.RegularExpressions;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class LanWorkspaceSnapshotTests
{
    [Fact]
    public async Task Options_catalogue_changes_refresh_workspace_revision_and_journal()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-options-snapshot-{Guid.NewGuid():N}.db");
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
        var options = new SqliteOptionGroupStore(path);
        var group = new MenuOptionGroup("size", "Cỡ", OptionSelectionMode.Single, 1, 1, 0,
            Values: [new("large", "Lớn", 5_000m, 0)]);
        await options.SaveAsync(group);
        var assignments = new SqliteProductOptionAssignmentStore(path);
        await assignments.SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
        var workspace = new SqliteLanWorkspaceStore(path);
        var actor = new LanActor("cashier", "Cashier", "shift");
        var before = await workspace.CaptureAsync(actor, Capabilities());
        Assert.True(Assert.Single(before.Menu.OptionAssignments!).IsRequired);
        Assert.Equal(5_000m, Assert.Single(Assert.Single(before.Menu.OptionGroups!).Values).PriceAdjustment);
        await options.SaveAsync(group with { Values = [new("large", "Lớn", 7_000m, 0)] });
        var after = await workspace.CaptureAsync(actor, Capabilities());
        Assert.NotEqual(before.Menu.Revision, after.Menu.Revision);
        Assert.Contains((await workspace.ReadAsync(before.ServerEpoch, before.HighWatermark, 64)).Events,
            e => e.Domain == "menu.options");
        await options.ArchiveAsync("size");
        var archived = await workspace.CaptureAsync(actor, Capabilities());
        Assert.True(Assert.Single(archived.Menu.OptionGroups!).IsArchived);
        Assert.NotEqual(after.Menu.Revision, archived.Menu.Revision);
        await options.DeleteAsync("size");
        var deleted = await workspace.CaptureAsync(actor, Capabilities());
        Assert.Empty(deleted.Menu.OptionGroups!);
        Assert.Single(deleted.Menu.OptionAssignments!); // Missing required group must fail closed.
        await assignments.SaveForProductAsync("tea", []);
        var cleared = await workspace.CaptureAsync(actor, Capabilities());
        Assert.Empty(cleared.Menu.OptionAssignments!);
        Assert.NotEqual(deleted.Menu.Revision, cleared.Menu.Revision);
    }

    [Fact]
    public async Task Workspace_snapshot_captures_state_and_cursor_from_authoritative_store()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-workspace-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
        await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
        var products = new SqliteProductStore(path);
        await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));

        var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
        var bills = new SqliteOpenBillStore(path);
        var created = await bills.CreatePlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("tea", 2)]),
            "cashier", "shift");
        Assert.Equal(LanCreateBillOutcome.Applied, created.Outcome);

        var store = new SqliteLanWorkspaceStore(path);
        var snapshot = await store.CaptureAsync(new LanActor("cashier", "Cashier", "shift"), Capabilities());

        Assert.Equal(LanProtocol.Version, snapshot.ProtocolVersion);
        Assert.False(string.IsNullOrWhiteSpace(snapshot.ServerEpoch));
        Assert.True(snapshot.HighWatermark >= 2);
        Assert.Contains(snapshot.Menu.Items, item => item.Id == "tea");
        Assert.Contains(snapshot.Tables.Tables, item => item.Id == "table" && item.Status == DiningTableStatus.Occupied);
        var bill = Assert.Single(snapshot.Bills);
        Assert.Equal(created.BillId, bill.Bill.Id);
        Assert.Equal(43_200m, bill.Total);
        Assert.DoesNotContain("CartJson", System.Text.Json.JsonSerializer.Serialize(snapshot));
    }

    [Fact]
    public async Task Workspace_events_page_resyncs_unknown_or_future_cursor_and_returns_bounded_hints()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-workspace-events-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
        await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
        var products = new SqliteProductStore(path);
        await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
        var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
        await new SqliteOpenBillStore(path).CreatePlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("tea", 1)]),
            "cashier", "shift");

        var store = new SqliteLanWorkspaceStore(path);
        var first = await store.ReadAsync(null, 0, 1);
        Assert.False(first.ResyncRequired);
        Assert.Single(first.Events);
        Assert.NotNull(first.Epoch);
        Assert.True(first.HighWatermark >= first.Events[0].Sequence);

        Assert.True((await store.ReadAsync("wrong", 0, 64)).ResyncRequired);
        Assert.True((await store.ReadAsync(first.Epoch, first.HighWatermark + 1, 64)).ResyncRequired);
    }

    [Fact]
    public async Task Area_and_category_snapshot_writers_append_workspace_events_in_same_transaction()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-workspace-contract-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        var categories = new SqliteCategoryStore(path);

        await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
        await tables.ArchiveAreaAsync("area");
        await tables.RestoreAreaAsync("area");
        await tables.ArchiveAreaAsync("area");
        await tables.DeleteAreaAsync("area");

        await categories.SaveAsync(new Category("cat", "Trà"));
        await categories.DeleteAsync("cat");

        var events = await AllEventsAsync(path);
        Assert.Contains(events, item => item.Domain == "area" && item.EntityId == "area" && item.Kind == "area.upserted");
        Assert.Contains(events, item => item.Domain == "area" && item.EntityId == "area" && item.Kind == "area.archived");
        Assert.Contains(events, item => item.Domain == "menu.category" && item.EntityId == "cat" && item.Kind == "menu.category.archived");

        await Assert.ThrowsAsync<InvalidOperationException>(() => tables.SaveAreaAsync(new DiningArea("", "Rollback")));
        Assert.DoesNotContain((await tables.AreasAsync(includeArchived: true)), area => area.Name == "Rollback");
    }

    [Fact]
    public async Task Releasing_payment_lock_appends_table_status_event_with_bill_event()
    {
        var path = Path.Combine(Path.GetTempPath(), $"lan-workspace-release-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new DiningArea("area", "Sảnh"));
        await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
        var products = new SqliteProductStore(path);
        await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Trà"));
        var tableRevision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
        var bills = new SqliteOpenBillStore(path);
        var created = await bills.CreatePlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", tableRevision, [new("tea", 1)]),
            "cashier", "shift");
        var locked = await bills.LockAsync(new LanLockBillCommand(Guid.NewGuid(), created.BillId!, created.Revision!.Value), "cashier", "shift");

        var beforePage = await new SqliteLanWorkspaceStore(path).ReadAsync(null, 0, 64);
        await bills.ReleasePaymentAsync(new BillRevision(created.BillId!, locked.Revision!.Value), "cashier", "shift");

        var events = (await new SqliteLanWorkspaceStore(path).ReadAsync(beforePage.Epoch, beforePage.HighWatermark, 64)).Events;
        Assert.Contains(events, item => item.Domain == "bill" && item.EntityId == created.BillId && item.Kind == "bill.open");
        Assert.Contains(events, item => item.Domain == "table" && item.EntityId == "table" && item.Kind == "table.status_changed");
    }

    [Fact]
    public void Workspace_journal_writer_inventory_classifies_all_snapshot_affecting_store_methods()
    {
        var inventory = new Dictionary<string, Dictionary<string, bool>>(StringComparer.Ordinal)
        {
            ["SqliteDiningTableStore.cs:SqliteDiningTableStore"] = new(StringComparer.Ordinal)
            {
                ["SaveAreaAsync"] = true, ["ArchiveAreaAsync"] = true, ["RestoreAreaAsync"] = true, ["DeleteAreaAsync"] = true,
                ["SaveTableAsync"] = true, ["ArchiveTableAsync"] = true, ["RestoreTableAsync"] = true, ["DeleteTableAsync"] = true,
                ["SetTableStatusAsync"] = true, ["SwitchUncommittedCartTableAsync"] = true, ["TransferTableAsync"] = true,
            },
            ["SqliteLanTableReservationStore.cs:SqliteLanTableReservationStore"] = new(StringComparer.Ordinal)
                { ["ReserveAsync"] = true, ["MoveAsync"] = true, ["ReleaseAsync"] = true },
            ["SqliteCatalogStore.cs:SqliteCategoryStore"] = new(StringComparer.Ordinal)
                { ["SaveAsync"] = true, ["ArchiveAsync"] = true, ["DeleteAsync"] = true },
            ["SqliteCatalogStore.cs:SqliteOptionGroupStore"] = new(StringComparer.Ordinal)
                { ["SaveAsync"] = true, ["ArchiveAsync"] = true, ["DeleteAsync"] = true },
            ["SqliteCatalogStore.cs:SqliteProductOptionAssignmentStore"] = new(StringComparer.Ordinal)
                { ["SaveForProductAsync"] = true },
            ["SqliteCatalogStore.cs:SqliteProductStore"] = new(StringComparer.Ordinal)
                { ["SaveAsync"] = true, ["ArchiveAsync"] = true, ["DeleteAsync"] = true },
            ["SqliteOpenBillStore.cs:SqliteOpenBillStore"] = new(StringComparer.Ordinal)
            {
                ["ChangeQuantityAsync"] = true, ["CreatePlainBillAsync"] = true, ["LockAsync"] = true, ["SaveAsync"] = true,
                ["TransitionAsync"] = true, ["MergeAsync"] = true, ["SplitAsync"] = true, ["TransferAsync"] = true,
                ["ReleasePaymentAsync"] = true, ["ChangeLineNoteAsync"] = true, ["ChangeLineOptionsAsync"] = true,
                ["AddLineAsync"] = true, ["RemoveLineAsync"] = true,
            },
            ["SqliteOpenBillStore.LanFinalLine.cs:SqliteOpenBillStore"] = new(StringComparer.Ordinal)
                { ["VoidFinalLineAsync"] = true },
            ["SqliteOpenBillStore.LanSplit.cs:SqliteOpenBillStore"] = new(StringComparer.Ordinal)
                { ["SplitBillAsync"] = true },
            ["SqliteOpenBillStore.LanMerge.cs:SqliteOpenBillStore"] = new(StringComparer.Ordinal)
                { ["MergeBillAsync"] = true },
            ["SqliteOpenBillStore.LanTransfer.cs:SqliteOpenBillStore"] = new(StringComparer.Ordinal)
                { ["TransferBillAsync"] = true },
            ["SqliteOrderStore.LanQr.cs:SqliteOrderStore"] = new(StringComparer.Ordinal)
                { ["PrepareQrAsync"] = true, ["ApplyQrProviderResultAsync"] = true, ["SettleQrAsync"] = true },
            ["SqliteOrderStore.cs:SqliteOrderStore"] = new(StringComparer.Ordinal)
                { ["SaveAsync"] = false, ["SavePaymentSessionAsync"] = true, ["SavePaidAsync"] = true, ["PayCashAsync"] = true, ["PayCheckoutAsync"] = true },
        };

        foreach (var (key, expected) in inventory)
        {
            var parts = key.Split(':');
            var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "Pos.Data", parts[0]));
            var body = ClassBody(source, parts[1]);
            var actual = Regex.Matches(body, @"public\s+(?:async\s+)?(?:Task(?:<[^>]+>)?)\s+(\w+Async)\s*\(")
                .Select(match => match.Groups[1].Value)
                .Where(name => name.StartsWith("Save", StringComparison.Ordinal) ||
                    name.StartsWith("Archive", StringComparison.Ordinal) || name.StartsWith("Restore", StringComparison.Ordinal) ||
                    name.StartsWith("Delete", StringComparison.Ordinal) || name is "SetTableStatusAsync" or
                        "SwitchUncommittedCartTableAsync" or "TransferTableAsync" or "TransferAsync" or "TransitionAsync" or
                        "MergeAsync" or "SplitAsync" or "ReleasePaymentAsync" or "LockAsync" or
                        "ReserveAsync" or "MoveAsync" or "ReleaseAsync" or
                        "ChangeQuantityAsync" or "CreatePlainBillAsync" or "PayCashAsync" or "PayCheckoutAsync" or "PrepareQrAsync" or "ApplyQrProviderResultAsync" or "SettleQrAsync" or
                        "ChangeLineNoteAsync" or "ChangeLineOptionsAsync" or "AddLineAsync" or "RemoveLineAsync" or "VoidFinalLineAsync" or "TransferBillAsync" or "MergeBillAsync" or "SplitBillAsync")
                .Distinct(StringComparer.Ordinal)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToArray();
            Assert.Equal(expected.Keys.OrderBy(name => name, StringComparer.Ordinal), actual);

            foreach (var (method, affectsSnapshot) in expected.Where(item => item.Value))
            {
                var methodBody = MethodBody(body, method);
                if (parts[1] == "SqliteOrderStore" && method is "PayCashAsync" or "PayCheckoutAsync")
                {
                    Assert.Contains("PayCheckoutCoreAsync(", methodBody);
                    methodBody = MethodBody(body, "PayCheckoutCoreAsync");
                    Assert.Contains("RunInTransactionAsync", methodBody);
                    Assert.Contains("connection.Insert(receipt)", methodBody);
                }
                Assert.True(methodBody.Contains("SqliteLanWorkspaceStore.Append", StringComparison.Ordinal) ||
                    methodBody.Contains("SqliteLanBillEventJournal.Append", StringComparison.Ordinal) ||
                    methodBody.Contains("WriteAudit(", StringComparison.Ordinal) ||
                    methodBody.Contains("SaveSession(", StringComparison.Ordinal),
                    $"{parts[1]}.{method} is classified as snapshot-affecting but has no same-transaction LAN workspace journal path.");
            }
        }
    }

    private static async Task<IReadOnlyList<LanWorkspaceEvent>> AllEventsAsync(string path) =>
        (await new SqliteLanWorkspaceStore(path).ReadAsync(null, 0, 64)).Events;

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null && !File.Exists(Path.Combine(current.FullName, "MEMORY.md"))) current = current.Parent;
        return current?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }

    private static string ClassBody(string source, string className)
    {
        var match = Regex.Match(source, $@"public sealed (?:partial )?class {Regex.Escape(className)}[^{{]*{{");
        Assert.True(match.Success, $"Missing {className}.");
        return BalancedBody(source, match.Index + match.Value.Length - 1);
    }

    private static string MethodBody(string classBody, string methodName)
    {
        var match = Regex.Match(classBody, $@"(?:public|private)\s+(?:async\s+)?(?:Task(?:<[^>]+>)?)\s+{Regex.Escape(methodName)}\s*\([^{{]*{{");
        Assert.True(match.Success, $"Missing {methodName}.");
        return BalancedBody(classBody, match.Index + match.Value.Length - 1);
    }

    private static string BalancedBody(string text, int openBrace)
    {
        var depth = 0;
        for (var i = openBrace; i < text.Length; i++)
        {
            if (text[i] == '{') depth++;
            else if (text[i] == '}' && --depth == 0) return text[openBrace..(i + 1)];
        }
        throw new InvalidOperationException("Unbalanced C# body.");
    }

    private static LanWorkspaceCapabilities Capabilities() => new([], [], [], 64, 8, true, [], true, true, true);
}
