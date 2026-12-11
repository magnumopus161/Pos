using System.Text.Json;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Uno.Tests.Migrated;

public sealed class LanCheckoutPreparationTests
{
    private static async Task<(string Path, SqliteOpenBillStore Store, LanPrepareCheckoutCommand Command)> Fixture(bool dineIn = false)
    {
        var path = Path.Combine(Path.GetTempPath(), $"prepare-{Guid.NewGuid():N}.db");
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
        await new SqliteOptionGroupStore(path).SaveAsync(new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0,
            Values: [new("large", "Large", 5_000m, 0)]));
        await new SqliteProductOptionAssignmentStore(path).SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
        await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
        var store = new SqliteOpenBillStore(path);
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
        var saved = await store.SaveDraftBillAsync(draft, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, saved.Outcome);
        var revision = dineIn ? (await new SqliteDiningTableStore(path).TablesAsync()).Single().UpdatedAt!.Value.ToString("O") : null;
        return (path, store, new(Guid.NewGuid(), saved.BillId!, saved.Revision!.Value, dineIn ? "table" : null, revision));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Prepare_is_atomic_locks_once_and_preserves_options_notes(bool dineIn)
    {
        var (path, store, command) = await Fixture(dineIn);
        var before = (await store.FindAsync(command.BillId))!;
        var result = await store.PrepareCheckoutAsync(command, "actor", "Actor", "shift");
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, result.Outcome);
        Assert.Equal(command.ExpectedBillRevision + 1, result.BillRevision);
        var locked = (await store.FindAsync(command.BillId))!;
        Assert.Equal(OpenBillState.PaymentInProgress, locked.State);
        Assert.Equal(before.RestoreCart().Total, result.Session!.Total);
        Assert.Equal("less ice", Assert.Single(locked.RestoreCart().Lines).Note);
        Assert.Single(locked.RestoreCart().Lines[0].SelectedOptions);
        Assert.Equal(0m, result.Session.Paid);
        Assert.Equal(result.Session.Total, result.Session.Remaining);
        Assert.False(result.Capabilities!.CanAdvanceCash);
        Assert.False(result.Capabilities.CanAdvanceCard);
        Assert.False(result.Capabilities.CanCreateQr);
        Assert.False(result.Capabilities.CanComplete);
        using var db = new SQLiteConnection(path);
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions"));
        Assert.Equal(2, db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit"));
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_checkout_preparation_commands"));
        if (dineIn)
        {
            var table = (await new SqliteDiningTableStore(path).TablesAsync()).Single();
            Assert.Equal(DiningTableStatus.AwaitingPayment, table.Status);
            Assert.Equal(result.TableRevision, table.UpdatedAt!.Value.ToString("O"));
            Assert.NotEqual(command.ExpectedTableRevision, result.TableRevision);
        }
        var workspaceCount = db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_workspace_events");
        Assert.Equal(2, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_bill_events"));
        Assert.Equal(result with { Outcome = LanCheckoutPreparationOutcome.Replayed },
            await store.PrepareCheckoutAsync(command, "actor", "Renamed Actor", "shift"));
        Assert.Equal(2, db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit"));
        Assert.Equal(2, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_bill_events"));
        Assert.Equal(workspaceCount, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_workspace_events"));
    }

    [Fact]
    public async Task Receipt_is_immutable_after_release_and_raw_settings_changes()
    {
        var (path, store, command) = await Fixture(true);
        var prepared = await store.PrepareCheckoutAsync(command, "actor", "Actor", "shift");
        var released = await store.ReleasePaymentAsync(new LanReleasePaymentCommand(Guid.NewGuid(), command.BillId,
            prepared.BillRevision!.Value, prepared.TableId, prepared.TableRevision), "actor", "shift");
        Assert.Equal(LanReleasePaymentOutcome.Applied, released.Outcome);
        using (var db = new SQLiteConnection(path))
            db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings',?)", "broken");
        var restarted = new SqliteOpenBillStore(path);
        Assert.Equal(prepared with { Outcome = LanCheckoutPreparationOutcome.Replayed },
            await restarted.FindCheckoutPreparationReceiptAsync(command, "actor", "shift"));
        Assert.Equal(prepared with { Outcome = LanCheckoutPreparationOutcome.Replayed },
            await restarted.PrepareCheckoutAsync(command, "actor", "Actor", "shift"));
    }

    [Theory]
    [InlineData("actor2", "shift", false)]
    [InlineData("actor", "shift2", false)]
    [InlineData("actor", "shift", true)]
    public async Task Exact_actor_shift_and_intent_are_checked_before_CAS(string actor, string shift, bool change)
    {
        var (_, store, command) = await Fixture();
        await store.PrepareCheckoutAsync(command, "actor", "Actor", "shift");
        if (change) command = command with { ExpectedBillRevision = command.ExpectedBillRevision + 1 };
        Assert.Null(await store.FindCheckoutPreparationReceiptAsync(command, actor, shift));
        Assert.Equal(LanCheckoutPreparationOutcome.ChangedIntent,
            (await store.PrepareCheckoutAsync(command, actor, "Actor", shift)).Outcome);
    }

    [Theory]
    [InlineData("bill")]
    [InlineData("table")]
    [InlineData("owner")]
    [InlineData("area")]
    [InlineData("session")]
    [InlineData("policy")]
    [InlineData("settings")]
    public async Task Conflicts_or_inventory_shortage_never_mutate_bill_table_or_receipt(string kind)
    {
        var (path, store, command) = await Fixture(true);
        using var db = new SQLiteConnection(path);
        switch (kind)
        {
            case "bill": command = command with { ExpectedBillRevision = 99 }; break;
            case "table": command = command with { ExpectedTableRevision = "stale" }; break;
            case "owner": db.Execute("UPDATE dining_tables SET CurrentOrderCode='other'"); break;
            case "area": db.Execute("UPDATE dining_areas SET IsArchived=1"); break;
            case "session":
                var code = (await store.FindAsync(command.BillId))!.OrderCode;
                db.Execute("INSERT INTO payment_sessions(Id,OrderCode,Status,SessionJson,UpdatedAt) VALUES(?,?,0,'{}','')", "existing", code);
                break;
            case "policy":
            {
                var inventory = new SqliteInventoryStore(path);
                await inventory.SaveIngredientAsync(new Ingredient("flour", "Flour", "g", "Dry", 0m));
                await inventory.SaveRecipeAsync(new RecipeItem("recipe-tea", RecipeTargetType.Product, "tea", "flour", 1m));
                db.Execute("INSERT OR REPLACE INTO settings(Key,StringValue) VALUES('feature-toggles',?)",
                    JsonSerializer.Serialize(new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true)));
                break;
            }
            case "settings": db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings','broken')"); break;
        }
        var result = await store.PrepareCheckoutAsync(command, "actor", "Actor", "shift");
        Assert.Equal(kind is "policy" or "settings" ? LanCheckoutPreparationOutcome.Invalid : LanCheckoutPreparationOutcome.Conflict, result.Outcome);
        var bill = (await store.FindAsync(command.BillId))!;
        Assert.Equal(1, bill.Revision);
        Assert.Equal(OpenBillState.Open, bill.State);
        Assert.Equal(DiningTableStatus.Occupied, (await new SqliteDiningTableStore(path).TablesAsync()).Single().Status);
        Assert.Equal(kind == "session" ? 1 : 0, db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions"));
        Assert.Equal(0, db.ExecuteScalar<int>("SELECT COUNT(*) FROM lan_checkout_preparation_commands"));
    }

    [Fact]
    public async Task Raw_settings_are_authoritative_but_configuration_and_secrets_are_not_projected()
    {
        var (path, store, command) = await Fixture();
        using var db = new SQLiteConnection(path);
        var settings = new PaymentSettings(CashEnabled: false, CardEnabled: true, CardMode: EdcMode.Integrated,
            ProviderApiTokenReference: "private-token", QrMerchantAccount: "private-account");
        db.Execute("INSERT OR REPLACE INTO settings(Key,TextValue) VALUES('payment-settings',?)", JsonSerializer.Serialize(settings));
        var result = await store.PrepareCheckoutAsync(command, "actor", "Actor", "shift");
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, result.Outcome);
        Assert.False(result.Capabilities!.CashEnabled);
        Assert.True(result.Capabilities.CardEnabled);
        Assert.Equal(EdcMode.Integrated, result.Capabilities.CardMode);
        Assert.DoesNotContain("private-", JsonSerializer.Serialize(result));
        Assert.DoesNotContain("Provider", JsonSerializer.Serialize(result));
    }

    [Fact]
    public async Task Corrupt_receipt_projection_is_never_returned_as_success()
    {
        var (path, store, command) = await Fixture();
        var prepared = await store.PrepareCheckoutAsync(command, "actor", "Actor", "shift");
        using var db = new SQLiteConnection(path);
        db.Execute("UPDATE lan_checkout_preparation_commands SET ResultJson=?", JsonSerializer.Serialize(prepared with { BillId = "other" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.FindCheckoutPreparationReceiptAsync(command, "actor", "shift"));
    }

    [Fact]
    public async Task Receipt_lookup_never_creates_missing_database_or_ledger()
    {
        var path = Path.Combine(Path.GetTempPath(), $"missing-prepare-{Guid.NewGuid():N}.db");
        var command = new LanPrepareCheckoutCommand(Guid.NewGuid(), "bill", 1);
        Assert.Null(await new SqliteOpenBillStore(path).FindCheckoutPreparationReceiptAsync(command, "actor", "shift"));
        Assert.False(File.Exists(path));
        using var db = new SQLiteConnection(path);
        db.Execute("CREATE TABLE sentinel(Id TEXT)");
        Assert.Null(await new SqliteOpenBillStore(path).FindCheckoutPreparationReceiptAsync(command, "actor", "shift"));
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table'"));
    }

    [Fact]
    public async Task Concurrent_same_intent_has_one_commit_one_replay()
    {
        var (path, store, command) = await Fixture();
        var results = await Task.WhenAll(store.PrepareCheckoutAsync(command, "actor", "Actor", "shift"),
            new SqliteOpenBillStore(path).PrepareCheckoutAsync(command, "actor", "Actor", "shift"));
        Assert.Single(results, result => result.Outcome == LanCheckoutPreparationOutcome.Applied);
        Assert.Single(results, result => result.Outcome == LanCheckoutPreparationOutcome.Replayed);
        Assert.Equal(results[0].Session, results[1].Session);
    }

    [Fact]
    public async Task Concurrent_distinct_intents_have_one_commit_one_conflict()
    {
        var (path, store, command) = await Fixture();
        var results = await Task.WhenAll(store.PrepareCheckoutAsync(command, "actor", "Actor", "shift"),
            new SqliteOpenBillStore(path).PrepareCheckoutAsync(command with { CommandId = Guid.NewGuid() }, "actor", "Actor", "shift"));
        Assert.Single(results, result => result.Outcome == LanCheckoutPreparationOutcome.Applied);
        Assert.Single(results, result => result.Outcome == LanCheckoutPreparationOutcome.Conflict);
        Assert.Equal(2, (await store.FindAsync(command.BillId))!.Revision);
    }

    [Theory]
    [InlineData("empty-id")]
    [InlineData("long-id")]
    [InlineData("control")]
    [InlineData("revision")]
    [InlineData("half-table")]
    public async Task Invalid_command_is_rejected_before_database_initialization(string kind)
    {
        var path = Path.Combine(Path.GetTempPath(), $"invalid-prepare-{Guid.NewGuid():N}.db");
        var command = new LanPrepareCheckoutCommand(Guid.NewGuid(), "bill", 1);
        command = kind switch
        {
            "empty-id" => command with { CommandId = Guid.Empty },
            "long-id" => command with { BillId = new string('b', 129) },
            "control" => command with { BillId = "bill\u0001" },
            "revision" => command with { ExpectedBillRevision = int.MaxValue },
            _ => command with { ExpectedTableId = "table" }
        };
        Assert.Equal(LanCheckoutPreparationOutcome.Invalid,
            (await new SqliteOpenBillStore(path).PrepareCheckoutAsync(command, "actor", "Actor", "shift")).Outcome);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Receipt_insert_failure_rolls_back_session_bill_table_and_audit()
    {
        var (path, store, command) = await Fixture(true);
        // A rejected CAS initializes the ledger without changing business state.
        await store.PrepareCheckoutAsync(command with { ExpectedBillRevision = 99 }, "actor", "Actor", "shift");
        using var db = new SQLiteConnection(path);
        db.Execute("CREATE TRIGGER reject_prepare BEFORE INSERT ON lan_checkout_preparation_commands BEGIN SELECT RAISE(ABORT,'injected'); END");
        await Assert.ThrowsAsync<SQLiteException>(() => store.PrepareCheckoutAsync(command, "actor", "Actor", "shift"));
        Assert.Equal(1, (await store.FindAsync(command.BillId))!.Revision);
        Assert.Equal(DiningTableStatus.Occupied, (await new SqliteDiningTableStore(path).TablesAsync()).Single().Status);
        Assert.Equal(0, db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions"));
        Assert.Equal(1, db.ExecuteScalar<int>("SELECT COUNT(*) FROM open_bill_audit"));
    }
}