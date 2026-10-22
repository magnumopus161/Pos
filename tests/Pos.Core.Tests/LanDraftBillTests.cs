using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class LanDraftBillTests
{
    private static async Task<(string Path, SqliteOpenBillStore Store, LanSaveDraftBillCommand Command)> Fixture()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"draft-{Guid.NewGuid():N}.db");
        await new SqliteCategoryStore(path).SaveAsync(new("category", "Đồ uống"));
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 20_000m, "Đồ uống", categoryId: "category"));
        await new SqliteOptionGroupStore(path).SaveAsync(new MenuOptionGroup("size", "Cỡ", OptionSelectionMode.Single, 1, 1, 0,
            Values: [new("large", "Lớn", 5_000m, 0)]));
        await new SqliteProductOptionAssignmentStore(path).SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
        await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
        return (path, new SqliteOpenBillStore(path), new(Guid.NewGuid(),
            [new("tea", 2, [new("size", "large")], "ít đá")]));
    }

    [Fact]
    public async Task Takeaway_uses_server_price_options_tax_and_receipt_survives_restart_catalog_change()
    {
        var (path, store, command) = await Fixture();
        var result = await store.SaveDraftBillAsync(command, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
        var bill = (await store.FindAsync(result.BillId!))!;
        var cart = bill.RestoreCart();
        Assert.Null(cart.DiningTable);
        Assert.Equal(0.08m, cart.VatRate);
        Assert.Equal(cart.Total, result.Total);
        Assert.Equal("ít đá", Assert.Single(cart.Lines).Note);
        Assert.Equal(5_000m, cart.Lines[0].SelectedOptions.Single().PriceAdjustment);
        Assert.StartsWith("LAN-", result.OrderCode);
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Changed", 99_000m, "Đồ uống", categoryId: "category"));
        await new SqliteSettingsStore(path).SetVatRateAsync(0.1m);
        var restarted = new SqliteOpenBillStore(path);
        Assert.Equal(result with { Outcome = LanDraftBillOutcome.Replayed }, await restarted.FindDraftBillReceiptAsync(command, "actor", "shift"));
        Assert.Equal(result with { Outcome = LanDraftBillOutcome.Replayed }, await restarted.SaveDraftBillAsync(command, "actor", "shift"));
        Assert.Single(await restarted.ActiveAsync());
    }

    [Fact]
    public async Task Published_price_book_and_service_charge_are_recomputed_and_saved_by_server()
    {
        var (path, store, original) = await Fixture();
        var now = DateTimeOffset.UtcNow;
        var admin = new UserAccount("pricing-admin", "pricing-admin", "PRICING-ADMIN", "Pricing admin",
            UserRole.Administrator, "test", new HashSet<PosPermission> { PosPermission.PricingManage }, true, now, now);
        var pricing = new SqlitePricingStore(path);
        await pricing.SavePriceBookAsync(new PriceBook("book", "WEEKDAY", "Giá tại quán",
            [SalesChannel.DineIn], [new ProductPrice("tea", 30_000m)], now.AddDays(-1), now.AddDays(1),
            TimeZoneInfo.Utc.Id, [], TimeOnly.MinValue, new TimeOnly(23, 59), Status: PricingRuleStatus.Published), admin, "publish test price");
        await pricing.SaveServiceChargeAsync(new ServiceChargeRule("charge", "SERVICE", "Phụ thu",
            [SalesChannel.DineIn], ServiceChargeKind.Percentage, 10m, ServiceChargeVatTreatment.Taxable,
            now.AddDays(-1), now.AddDays(1), TimeZoneInfo.Utc.Id, [], TimeOnly.MinValue, new TimeOnly(23, 59),
            Status: PricingRuleStatus.Published), admin, "publish test service charge");

        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        var table = (await tables.TablesAsync()).Single(item => item.Id == "table");
        var reservation = await new SqliteLanTableReservationStore(path)
            .ReserveAsync(new(Guid.NewGuid(), table.Id, table.UpdatedAt!.Value.ToString("O")), "actor", "shift");
        var command = original with
        {
            TableId = table.Id,
            ExpectedTableRevision = reservation.TableRevision,
            ReservationId = reservation.ReservationId
        };

        var result = await store.SaveDraftBillAsync(command, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
        var bill = (await store.FindAsync(result.BillId!))!;
        var cart = bill.RestoreCart();
        Assert.Equal(83_160m, cart.Total);
        Assert.Equal(30_000m, cart.Lines.Single().ScheduledUnitPrice);
        Assert.Equal(SalesChannel.DineIn, Assert.Single(cart.AppliedPrices).Channel);
        Assert.Equal(7_000m, Assert.Single(cart.AppliedServiceCharges).Amount);
        Assert.Equal(cart.Total, result.Total);
        var projected = LanSalesBillSnapshot.FromBill(bill);
        Assert.NotNull(projected);
        Assert.Equal(cart.Total, projected!.RestoreBill().RestoreCart().Total);
    }

    [Theory]
    [InlineData("actor2", "shift")]
    [InlineData("actor", "shift2")]
    public async Task Wrong_actor_or_shift_never_gets_receipt_or_reuses_id(string actor, string shift)
    {
        var (_, store, command) = await Fixture();
        await store.SaveDraftBillAsync(command, "actor", "shift");
        Assert.Null(await store.FindDraftBillReceiptAsync(command, actor, shift));
        Assert.Equal(LanDraftBillOutcome.Invalid, (await store.SaveDraftBillAsync(command, actor, shift)).Outcome);
    }

    [Fact]
    public async Task Changed_payload_same_id_is_invalid_and_missing_receipt_is_unknown()
    {
        var (_, store, command) = await Fixture();
        Assert.Null(await store.FindDraftBillReceiptAsync(command, "actor", "shift"));
        await store.SaveDraftBillAsync(command, "actor", "shift");
        var changed = command with { Lines = [command.Lines[0] with { Note = "khác" }] };
        Assert.Null(await store.FindDraftBillReceiptAsync(changed, "actor", "shift"));
        Assert.Equal(LanDraftBillOutcome.Invalid, (await store.SaveDraftBillAsync(changed, "actor", "shift")).Outcome);
        Assert.Single(await store.ActiveAsync());
    }

    [Theory]
    [InlineData("combo")]
    [InlineData("missing-options")]
    [InlineData("duplicate-options")]
    [InlineData("bad-quantity")]
    [InlineData("bad-note")]
    [InlineData("unknown-product")]
    public async Task Invalid_lines_leave_no_bill_or_receipt(string kind)
    {
        var (_, store, command) = await Fixture();
        var line = command.Lines[0];
        line = kind switch {
            "combo" => line with { ComboId = "combo" },
            "missing-options" => line with { Selections = [] },
            "duplicate-options" => line with { Selections = [new("size", "large"), new("size", "large")] },
            "bad-quantity" => line with { Quantity = 0 },
            "bad-note" => line with { Note = new string('x', 501) },
            _ => line with { ProductId = "unknown" }
        };
        command = command with { Lines = [line] };
        Assert.Equal(LanDraftBillOutcome.Invalid, (await store.SaveDraftBillAsync(command, "actor", "shift")).Outcome);
        Assert.Empty(await store.ActiveAsync());
        Assert.Null(await store.FindDraftBillReceiptAsync(command, "actor", "shift"));
    }

    [Fact]
    public async Task Dinein_requires_owned_reservation_and_consumes_it_atomically()
    {
        var (path, store, command) = await Fixture();
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        var table = (await tables.TablesAsync()).Single(item => item.Id == "table");
        var id = Guid.NewGuid();
        var reservations = new SqliteLanTableReservationStore(path);
        var reserved = await reservations.ReserveAsync(new(id, table.Id, table.UpdatedAt!.Value.ToString("O")), "actor", "shift");
        command = command with { TableId = table.Id, ExpectedTableRevision = reserved.TableRevision, ReservationId = id };
        Assert.Equal(LanDraftBillOutcome.Conflict, (await store.SaveDraftBillAsync(command, "wrong", "shift")).Outcome);
        Assert.Empty(await store.ActiveAsync());
        var result = await store.SaveDraftBillAsync(command, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
        table = (await tables.TablesAsync()).Single(item => item.Id == "table");
        Assert.Equal(result.OrderCode, table.CurrentOrderCode);
        Assert.Equal(DiningTableStatus.Occupied, table.Status);
        Assert.Equal("table", (await store.FindAsync(result.BillId!))!.RestoreCart().DiningTable!.TableId);
        Assert.Equal(result with { Outcome = LanDraftBillOutcome.Replayed }, await store.SaveDraftBillAsync(command, "actor", "shift"));
        Assert.Equal(LanDraftBillOutcome.Conflict, (await store.SaveDraftBillAsync(command with { CommandId = Guid.NewGuid() }, "actor", "shift")).Outcome);
    }

    [Fact]
    public async Task Same_intent_concurrent_connections_commit_once()
    {
        var (path, store, command) = await Fixture();
        var other = new SqliteOpenBillStore(path);
        // Prepare schema before competing transactions to isolate business concurrency from schema setup.
        await store.ActiveAsync();
        var results = await Task.WhenAll(store.SaveDraftBillAsync(command, "actor", "shift"), other.SaveDraftBillAsync(command, "actor", "shift"));
        Assert.Single(results, result => result.Outcome == LanDraftBillOutcome.Applied);
        Assert.Single(results, result => result.Outcome == LanDraftBillOutcome.Replayed);
        Assert.Equal(results[0].BillId, results[1].BillId);
        Assert.Single(await store.ActiveAsync());
    }

    [Theory]
    [InlineData("product")]
    [InlineData("category")]
    [InlineData("option")]
    public async Task Unavailable_catalog_entries_reject_whole_draft(string kind)
    {
        var (path, store, command) = await Fixture();
        if (kind == "product") await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 20_000m, "Đồ uống", isAvailable: false, categoryId: "category"));
        if (kind == "category") await new SqliteCategoryStore(path).SaveAsync(new("category", "Đồ uống", IsActive: false));
        if (kind == "option") await new SqliteOptionGroupStore(path).SaveAsync(new MenuOptionGroup("size", "Cỡ", OptionSelectionMode.Single, 1, 1, 0,
            Values: [new("large", "Lớn", 5_000m, 0, IsAvailable: false)]));
        Assert.Equal(LanDraftBillOutcome.Invalid, (await store.SaveDraftBillAsync(command, "actor", "shift")).Outcome);
        Assert.Empty(await store.ActiveAsync());
        Assert.Null(await store.FindDraftBillReceiptAsync(command, "actor", "shift"));
    }

    [Fact]
    public async Task Inventory_enabled_draft_is_saved_without_deducting_stock_before_prepare()
    {
        var (path, store, command) = await Fixture();
        await new SqliteSettingsStore(path).SetFeatureToggleSettingsAsync(
            new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));
        var result = await store.SaveDraftBillAsync(command, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
        Assert.Single(await store.ActiveAsync());
        Assert.Empty(await new SqliteInventoryStore(path).MovementsAsync());
    }

    [Fact]
    public async Task Stale_reserved_table_revision_is_conflict_and_insert_failure_rolls_back_consumption()
    {
        var (path, store, command) = await Fixture();
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        var table = (await tables.TablesAsync()).Single(item => item.Id == "table");
        var reservationId = Guid.NewGuid();
        var reservations = new SqliteLanTableReservationStore(path);
        var reserved = await reservations.ReserveAsync(new(reservationId, table.Id, table.UpdatedAt!.Value.ToString("O")), "actor", "shift");
        command = command with { TableId = table.Id, ExpectedTableRevision = table.UpdatedAt.Value.ToString("O"), ReservationId = reservationId };
        Assert.Equal(LanDraftBillOutcome.Conflict, (await store.SaveDraftBillAsync(command, "actor", "shift")).Outcome);
        command = command with { ExpectedTableRevision = reserved.TableRevision };
        using (var connection = new SQLiteConnection(path))
            connection.Execute("CREATE TRIGGER draft_abort BEFORE INSERT ON open_bills BEGIN SELECT RAISE(ABORT, 'synthetic'); END");
        await Assert.ThrowsAsync<SQLiteException>(() => store.SaveDraftBillAsync(command, "actor", "shift"));
        table = (await tables.TablesAsync()).Single(item => item.Id == "table");
        Assert.Null(table.CurrentOrderCode);
        Assert.Equal(reserved.TableRevision, table.UpdatedAt!.Value.ToString("O"));
        Assert.Empty(await store.ActiveAsync());
        Assert.Null(await store.FindDraftBillReceiptAsync(command, "actor", "shift"));
        using (var connection = new SQLiteConnection(path)) connection.Execute("DROP TRIGGER draft_abort");
        Assert.Equal(LanDraftBillOutcome.Applied, (await store.SaveDraftBillAsync(command, "actor", "shift")).Outcome);
    }

    [Fact]
    public async Task Receipt_lookup_does_not_create_database_or_ledger()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"draft-missing-{Guid.NewGuid():N}.db");
        var store = new SqliteOpenBillStore(path);
        var command = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 1, [])]);
        Assert.Null(await store.FindDraftBillReceiptAsync(command, "actor", "shift"));
        // SQLiteAsyncConnection constructor may create the file; lookup must never initialise receipt/schema.
        if (File.Exists(path)) {
            using var connection = new SQLiteConnection(path);
            Assert.Equal(0, connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE name='lan_draft_bill_commands'"));
        }
    }
}
