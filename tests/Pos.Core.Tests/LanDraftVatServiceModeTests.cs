using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

/// <summary>LAN draft contract for the VAT policy revision and the bounded service-mode token.</summary>
public sealed class LanDraftVatServiceModeTests
{
    private static async Task<(string Path, SqliteOpenBillStore Store, LanSaveDraftBillCommand Command)> Fixture()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"draft-vat-{Guid.NewGuid():N}.db");
        await new SqliteCategoryStore(path).SaveAsync(new("category", "Đồ uống"));
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 20_000m, "Đồ uống", categoryId: "category"));
        await new SqliteOptionGroupStore(path).SaveAsync(new MenuOptionGroup("size", "Cỡ", OptionSelectionMode.Single, 1, 1, 0,
            Values: [new("large", "Lớn", 5_000m, 0)]));
        await new SqliteProductOptionAssignmentStore(path).SaveForProductAsync("tea", [new("tea", "size", 0, true)]);
        await new SqliteSettingsStore(path).SetVatRateAsync(0.10m);
        // Unit price 25,000 (20,000 + 5,000 option) × 2 = 50,000.
        return (path, new SqliteOpenBillStore(path), new(Guid.NewGuid(), [new("tea", 2, [new("size", "large")], "")]));
    }

    [Fact]
    public async Task Legacy_command_and_result_json_omit_the_new_fields()
    {
        var (path, store, command) = await Fixture();
        // A pre-upgrade install only has the rate row; the fixture's rate save created a policy row, so drop it.
        await using (var raw = new RawSettings(path)) await raw.DeletePolicyAsync();
        Assert.DoesNotContain("VatPolicyRevision", JsonSerializer.Serialize(command));
        Assert.DoesNotContain("ServiceMode", JsonSerializer.Serialize(command));
        var result = await store.SaveDraftBillAsync(command, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
        var json = JsonSerializer.Serialize(result);
        Assert.DoesNotContain("VatMode", json);
        Assert.DoesNotContain("VatPolicyRevision", json);
        Assert.DoesNotContain("ServiceMode", json);
        Assert.Equal(55_000m, result.Total); // 50,000 + 10% tax added (legacy exclusive).
    }

    [Fact]
    public async Task Stale_vat_policy_revision_is_refused_with_the_refreshed_policy_and_persists_nothing()
    {
        var (path, store, command) = await Fixture();
        var settings = new SqliteSettingsStore(path);
        var current = await settings.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        var stale = command with { VatPolicyRevision = current.Revision - 1 == 0 ? 1 : current.Revision - 1 };
        // Move the policy forward again so the displayed revision is genuinely stale.
        var newest = await settings.SetVatPolicyAsync(0.08m, VatPricingMode.TaxInclusive);
        stale = command with { VatPolicyRevision = current.Revision };

        var result = await store.SaveDraftBillAsync(stale, "actor", "shift");

        Assert.Equal(LanDraftBillOutcome.VatPolicyChanged, result.Outcome);
        Assert.Equal(newest.Rate, result.VatRate);
        Assert.Equal(VatPricingMode.TaxInclusive, result.VatMode);
        Assert.Equal(newest.Revision, result.VatPolicyRevision);
        Assert.Null(result.BillId);
        Assert.Empty(await store.ActiveAsync());
        Assert.Null(await store.FindDraftBillReceiptAsync(stale, "actor", "shift")); // no receipt: nothing to replay
    }

    [Fact]
    public async Task Current_inclusive_revision_applies_and_the_bill_total_is_the_entered_price()
    {
        var (path, store, command) = await Fixture();
        var policy = await new SqliteSettingsStore(path).SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        var intent = command with { VatPolicyRevision = policy.Revision };

        var result = await store.SaveDraftBillAsync(intent, "actor", "shift");

        Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
        Assert.Equal(50_000m, result.Total); // tax-inclusive: VAT is extracted, never added again
        Assert.Equal(VatPricingMode.TaxInclusive, result.VatMode);
        Assert.Equal(policy.Revision, result.VatPolicyRevision);
        var cart = (await store.FindAsync(result.BillId!))!.RestoreCart();
        Assert.Equal(VatPricingMode.TaxInclusive, cart.VatMode);
        Assert.Equal(policy.Revision, cart.VatPolicyRevision);
        Assert.Equal(Vat.Included(50_000m, 0.10m), cart.Tax);
    }

    [Fact]
    public async Task Replay_after_a_policy_change_returns_the_original_policy_and_creates_no_second_bill()
    {
        var (path, store, command) = await Fixture();
        var settings = new SqliteSettingsStore(path);
        var first = await settings.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        var intent = command with { VatPolicyRevision = first.Revision };
        var applied = await store.SaveDraftBillAsync(intent, "actor", "shift");
        await settings.SetVatPolicyAsync(0.10m, VatPricingMode.TaxExclusive); // admin flips the mode afterwards

        var restarted = new SqliteOpenBillStore(path);
        var replay = await restarted.SaveDraftBillAsync(intent, "actor", "shift");
        var receipt = await restarted.FindDraftBillReceiptAsync(intent, "actor", "shift");

        Assert.Equal(applied with { Outcome = LanDraftBillOutcome.Replayed }, replay);
        Assert.Equal(replay, receipt);
        Assert.Equal(VatPricingMode.TaxInclusive, replay.VatMode);
        Assert.Single(await restarted.ActiveAsync());
    }

    [Fact]
    public async Task Missing_revision_is_a_legacy_intent_priced_under_the_current_policy()
    {
        var (path, store, command) = await Fixture();
        await new SqliteSettingsStore(path).SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        var result = await store.SaveDraftBillAsync(command, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
        Assert.Equal(50_000m, result.Total);
        Assert.Equal(VatPricingMode.TaxInclusive, result.VatMode);
    }

    [Fact]
    public async Task Malformed_stored_policy_fails_closed_for_a_new_draft()
    {
        var (path, store, command) = await Fixture();
        await new SqliteSettingsStore(path).SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        await using (var raw = new RawSettings(path)) await raw.OverwritePolicyAsync("{\"Mode\":7,\"Revision\":3}");
        var result = await store.SaveDraftBillAsync(command, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Invalid, result.Outcome);
        Assert.Empty(await store.ActiveAsync());
    }

    [Fact]
    public async Task Dinein_token_without_a_table_creates_a_dine_in_bill_with_no_table_and_echoes_the_mode()
    {
        var (_, store, command) = await Fixture();
        var intent = command with { ServiceMode = LanServiceModeTokens.DineIn };

        var result = await store.SaveDraftBillAsync(intent, "actor", "shift");

        Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
        Assert.Equal(LanServiceModeTokens.DineIn, result.ServiceMode);
        var cart = (await store.FindAsync(result.BillId!))!.RestoreCart();
        Assert.Equal(SalesChannel.DineIn, cart.SalesChannel);
        Assert.Null(cart.DiningTable);
        Assert.Equal(ServiceModes.DineInLabel, ServiceModes.Label(cart));
        var replay = await store.FindDraftBillReceiptAsync(intent, "actor", "shift");
        Assert.Equal(LanServiceModeTokens.DineIn, replay?.ServiceMode);
    }

    [Fact]
    public async Task Missing_service_token_without_a_table_stays_legacy_takeaway()
    {
        var (_, store, command) = await Fixture();
        var result = await store.SaveDraftBillAsync(command, "actor", "shift");
        var cart = (await store.FindAsync(result.BillId!))!.RestoreCart();
        Assert.Equal(SalesChannel.Takeaway, cart.SalesChannel);
        Assert.Null(result.ServiceMode);
    }

    [Fact]
    public async Task Dinein_without_a_table_snapshot_restores_for_a_lan_client_with_the_same_mode()
    {
        var (_, store, command) = await Fixture();
        var result = await store.SaveDraftBillAsync(command with { ServiceMode = LanServiceModeTokens.DineIn }, "actor", "shift");
        var snapshot = LanSalesBillSnapshot.FromBill((await store.FindAsync(result.BillId!))!);
        Assert.NotNull(snapshot);
        var restored = snapshot!.RestoreBill().RestoreCart();
        Assert.Equal(SalesChannel.DineIn, restored.SalesChannel);
        Assert.Null(restored.DiningTable);
    }

    [Theory]
    [InlineData("TAKEAWAY")]
    [InlineData("eat-in")]
    [InlineData("")]
    [InlineData("Tại chỗ")]
    public void Unknown_service_tokens_are_invalid(string token) =>
        Assert.False(LanDraftBillValidation.IsValid(Command() with { ServiceMode = token }));

    [Fact]
    public void Takeaway_token_with_a_table_id_is_invalid_and_known_tokens_are_valid()
    {
        var withTable = Command() with
        {
            TableId = "table", ExpectedTableRevision = "r1", ReservationId = Guid.NewGuid(),
            ServiceMode = LanServiceModeTokens.Takeaway
        };
        Assert.False(LanDraftBillValidation.IsValid(withTable));
        Assert.True(LanDraftBillValidation.IsValid(withTable with { ServiceMode = LanServiceModeTokens.DineIn }));
        Assert.True(LanDraftBillValidation.IsValid(Command() with { ServiceMode = LanServiceModeTokens.Takeaway }));
        Assert.True(LanDraftBillValidation.IsValid(Command() with { ServiceMode = LanServiceModeTokens.DineIn }));
    }

    [Fact]
    public void Negative_policy_revision_is_invalid_and_zero_is_a_valid_displayed_revision()
    {
        Assert.False(LanDraftBillValidation.IsValid(Command() with { VatPolicyRevision = -1 }));
        Assert.True(LanDraftBillValidation.IsValid(Command() with { VatPolicyRevision = 0 }));
        Assert.True(LanDraftBillValidation.IsValid(Command())); // null = pre-upgrade command
    }

    [Fact]
    public async Task A_client_displaying_the_legacy_revision_zero_is_refused_after_the_first_ever_policy_change()
    {
        var (path, store, command) = await Fixture();
        await using (var raw = new RawSettings(path)) await raw.DeletePolicyAsync(); // pre-upgrade install: revision 0
        var displayedLegacy = command with { VatPolicyRevision = 0 };
        await new SqliteSettingsStore(path).SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive); // first change → rev 1

        var result = await store.SaveDraftBillAsync(displayedLegacy, "actor", "shift");

        Assert.Equal(LanDraftBillOutcome.VatPolicyChanged, result.Outcome);
        Assert.Empty(await store.ActiveAsync());
    }

    [Fact]
    public void Policy_revision_and_token_round_trip_through_json_when_present()
    {
        var command = Command() with { VatPolicyRevision = 5, ServiceMode = LanServiceModeTokens.DineIn };
        var round = JsonSerializer.Deserialize<LanSaveDraftBillCommand>(JsonSerializer.Serialize(command))!;
        Assert.Equal(5, round.VatPolicyRevision);
        Assert.Equal(LanServiceModeTokens.DineIn, round.ServiceMode);
    }

    [Fact]
    public void Unknown_json_members_are_still_rejected()
    {
        const string json = "{\"CommandId\":\"" + "11111111-1111-1111-1111-111111111111" + "\",\"Lines\":[],\"Surprise\":1}";
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<LanSaveDraftBillCommand>(json));
    }

    [Fact]
    public async Task The_production_lan_catalog_reader_projects_the_whole_vat_policy_and_its_hash_follows_mode_changes()
    {
        var (path, _, _) = await Fixture();
        var settings = new SqliteSettingsStore(path);
        var reader = new SqliteLanSalesCatalogReader(path, new SqliteProductStore(path), new SqliteCategoryStore(path),
            new SqliteOptionGroupStore(path), new SqliteProductOptionAssignmentStore(path), new SqliteComboStore(path), settings);
        var exclusive = await settings.SetVatPolicyAsync(0.10m, VatPricingMode.TaxExclusive);
        var first = await reader.ReadAsync();
        var inclusive = await settings.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive); // SAME rate, only the mode moves
        var second = await reader.ReadAsync();

        Assert.Equal(new VatPolicy(0.10m, VatPricingMode.TaxExclusive, exclusive.Revision), first.VatPolicy);
        Assert.Equal(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, inclusive.Revision), second.VatPolicy);
        Assert.NotEqual(first.Revision, second.Revision); // Client caches must refresh on a mode-only change
    }

    [Fact]
    public async Task A_lan_plain_bill_captures_the_servers_current_vat_policy()
    {
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"plain-vat-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Trà", 20_000m, "Đồ uống"));
        var policy = await new SqliteSettingsStore(path).SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
        var bills = new SqliteOpenBillStore(path);

        var created = await bills.CreatePlainBillAsync(new LanCreatePlainBillCommand(Guid.NewGuid(), "table", revision, [new("tea", 2)]),
            "cashier", "shift");

        Assert.Equal(LanCreateBillOutcome.Applied, created.Outcome);
        var cart = (await bills.FindAsync(created.BillId!))!.RestoreCart();
        Assert.Equal(VatPricingMode.TaxInclusive, cart.VatMode);
        Assert.Equal(0.10m, cart.VatRate);
        Assert.Equal(policy.Revision, cart.VatPolicyRevision);
        Assert.Equal(40_000m, cart.Total); // not 8% exclusive (43,200)
    }

    [Fact]
    public void Order_exposes_taxable_net_and_vat_free_sales_for_both_modes()
    {
        var item = new OrderItem("Trà", 110_000m, 1);
        Order Build(VatPricingMode mode, decimal tax) => new("O", DateTimeOffset.Now, [item], 110_000m, 0.10m, tax,
            mode == VatPricingMode.TaxInclusive ? 100_000m : 100_000m + tax, PaymentMethod.Cash, 0m, 0m,
            DiscountTotal: 10_000m, NetSubtotal: 100_000m, VatMode: mode);
        var inclusive = Build(VatPricingMode.TaxInclusive, Vat.Included(100_000m, 0.10m));
        Assert.Equal(90_909m, inclusive.TaxableNet);
        Assert.Equal(90_909m, inclusive.NetSalesExcludingVat);
        var exclusive = Build(VatPricingMode.TaxExclusive, Vat.On(100_000m, 0.10m));
        Assert.Equal(100_000m, exclusive.TaxableNet);
        Assert.Equal(100_000m, exclusive.NetSalesExcludingVat);
    }

    private static LanSaveDraftBillCommand Command() => new(Guid.NewGuid(), [new("tea", 1, [], "")]);

    /// <summary>Overwrites the stored policy row with arbitrary JSON to prove malformed state fails closed.</summary>
    private sealed class RawSettings(string path) : IAsyncDisposable
    {
        private readonly SQLite.SQLiteAsyncConnection _db = new(path);
        public Task OverwritePolicyAsync(string json) =>
            _db.ExecuteAsync("UPDATE settings SET TextValue = ? WHERE Key = 'vat-policy'", json);
        public Task DeletePolicyAsync() => _db.ExecuteAsync("DELETE FROM settings WHERE Key = 'vat-policy'");
        public async ValueTask DisposeAsync() => await _db.CloseAsync();
    }
}
