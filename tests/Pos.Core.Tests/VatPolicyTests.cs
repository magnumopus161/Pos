using System.Text.Json;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

/// <summary>
/// SPEC-vat-menu-management acceptance vectors: exclusive/inclusive formulas, 0% row hiding, order-level rounding and
/// allocation, captured-policy immutability across open bill / recovery / order / receipt, and the persisted
/// settings policy (atomic rate + mode + monotonic revision, restart, fail-closed malformed data, authorization).
/// </summary>
public sealed class VatPolicyTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pos-vat-policy-" + Guid.NewGuid().ToString("N"));

    public VatPolicyTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string Db(string name = "pos") => Path.Combine(_dir, name + ".db3");

    private static Cart CartWith(VatPolicy policy, params decimal[] prices)
    {
        var cart = new Cart();
        cart.SetVatPolicy(policy);
        for (var index = 0; index < prices.Length; index++)
            cart.Add(new Product($"p{index}", $"Món {index}", prices[index], "Đồ uống"));
        return cart;
    }

    // ---------------------------------------------------------------- pure formulas

    [Fact]
    public void Exclusive_25000_at_10_percent_adds_2500_for_27500()
    {
        var cart = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxExclusive, 1), 25_000m);

        Assert.Equal(2_500m, Vat.Compute(25_000m, 0.10m, VatPricingMode.TaxExclusive));
        Assert.Equal(25_000m, cart.TaxableNet);
        Assert.Equal(2_500m, cart.Tax);
        Assert.Equal(27_500m, cart.Total);
    }

    [Fact]
    public void Inclusive_25000_at_10_percent_extracts_2273_leaving_net_22727_and_total_25000()
    {
        var cart = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 1), 25_000m);

        Assert.Equal(2_273m, Vat.Included(25_000m, 0.10m));
        Assert.Equal(2_273m, Vat.Compute(25_000m, 0.10m, VatPricingMode.TaxInclusive));
        Assert.NotEqual(2_500m, cart.Tax); // never G × r
        Assert.Equal(2_273m, cart.Tax);
        Assert.Equal(22_727m, cart.TaxableNet);
        Assert.Equal(25_000m, cart.Total);
        Assert.Equal(cart.Total, cart.TaxableNet + cart.Tax);
    }

    [Theory]
    [InlineData(VatPricingMode.TaxExclusive)]
    [InlineData(VatPricingMode.TaxInclusive)]
    public void Zero_rate_produces_zero_tax_unchanged_total_and_no_transactional_row(VatPricingMode mode)
    {
        var cart = CartWith(new VatPolicy(0m, mode, 3), 25_000m);

        Assert.Equal(0m, cart.Tax);
        Assert.Equal(25_000m, cart.Total);
        Assert.Equal(25_000m, cart.TaxableNet);
        Assert.False(Vat.ShowTransactionalRow(cart.VatRate));
        Assert.Equal(mode, cart.VatMode); // the mode is still captured for a later non-zero rate

        var order = Order.From(cart, "ORD-ZERO", Now, PaymentMethod.Cash, 25_000m);
        Assert.Equal(0m, order.VatRate);
        Assert.Equal(0m, order.Tax);
        Assert.Equal(mode, order.VatMode);
        var text = Receipt.Render(order, "Quán");
        Assert.DoesNotContain("Thuế VAT", text);
        Assert.DoesNotContain("Đã gồm VAT", text);
        Assert.Contains("TỔNG CỘNG", text);
        Assert.DoesNotContain(Environment.NewLine + Environment.NewLine, text); // no blank gap where the row was
    }

    [Theory]
    [InlineData(VatPricingMode.TaxExclusive, "Thuế VAT 1%")]
    [InlineData(VatPricingMode.TaxInclusive, "Đã gồm VAT 1%")]
    public void Positive_rate_whose_tax_rounds_to_zero_keeps_the_row_visible(VatPricingMode mode, string label)
    {
        var cart = CartWith(new VatPolicy(0.01m, mode, 1), 10m);

        Assert.Equal(0m, cart.Tax);
        Assert.True(Vat.ShowTransactionalRow(cart.VatRate));
        Assert.Contains(label, Receipt.Render(Order.From(cart, "ORD-SMALL", Now, PaymentMethod.Cash, cart.Total), "Quán"));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0.0001, true)]
    [InlineData(0.08, true)]
    [InlineData(1, true)]
    public void Row_is_hidden_only_at_exactly_zero(decimal rate, bool visible) =>
        Assert.Equal(visible, Vat.ShowTransactionalRow(rate));

    [Fact]
    public void Labels_distinguish_inclusive_from_exclusive()
    {
        Assert.Equal("Đã gồm VAT 10%", Vat.Label(0.10m, VatPricingMode.TaxInclusive));
        Assert.Equal("Thuế (VAT 10%)", Vat.Label(0.10m, VatPricingMode.TaxExclusive));
        Assert.Equal("Đã gồm VAT 8.25%", Vat.Label(0.0825m, VatPricingMode.TaxInclusive).Replace(',', '.'));
    }

    [Fact]
    public void Two_five_dong_components_at_10_percent_round_once_to_one_dong_in_both_modes()
    {
        foreach (var mode in new[] { VatPricingMode.TaxExclusive, VatPricingMode.TaxInclusive })
        {
            var cart = CartWith(new VatPolicy(0.10m, mode, 1), 5m, 5m);
            Assert.Equal(2, cart.Lines.Count);
            Assert.Equal(1m, cart.Tax);
            // Independent per-component rounding would give 2 (exclusive: 0.5 → 1 each) or 0 (inclusive: 0.45 → 0 each).
            Assert.NotEqual(Vat.Compute(5m, 0.10m, mode) * 2, cart.Tax);

            var allocation = Vat.Allocate(cart.Tax, cart.Lines.Select(line => (line.Product.Id, line.LineTotal)).ToList());
            Assert.Equal(cart.Tax, allocation.Sum(item => item.Amount));
            Assert.Equal([1m, 0m], allocation.Select(item => item.Amount));
        }
    }

    [Fact]
    public void Midpoint_rounds_away_from_zero_in_both_formulas()
    {
        Assert.Equal(3m, Vat.Compute(25m, 0.10m, VatPricingMode.TaxExclusive)); // 2.5 → 3
        Assert.Equal(3m, Vat.Included(5m, 1m));                                 // 5 × 1 ÷ 2 = 2.5 → 3
        Assert.Equal(0m, Vat.Included(25_000m, 0m));
    }

    [Fact]
    public void Allocate_sums_exactly_with_stable_component_id_tie_break()
    {
        var forward = Vat.Allocate(1m, [("a", 5m), ("b", 5m)]);
        var reversed = Vat.Allocate(1m, [("b", 5m), ("a", 5m)]);
        Assert.Equal(1m, forward.Single(item => item.ComponentId == "a").Amount);
        Assert.Equal(1m, reversed.Single(item => item.ComponentId == "a").Amount);
        Assert.Equal(["b", "a"], reversed.Select(item => item.ComponentId)); // input order preserved

        var largest = Vat.Allocate(10m, [("x", 1m), ("y", 1m), ("z", 1m)]);
        Assert.Equal(10m, largest.Sum(item => item.Amount));
        Assert.Equal([4m, 3m, 3m], largest.Select(item => item.Amount));

        var uneven = Vat.Allocate(2_273m, [("tea", 12_345m), ("cake", 7_000m), ("fee", 5_655m)]);
        Assert.Equal(2_273m, uneven.Sum(item => item.Amount));
        Assert.All(uneven, item => Assert.Equal(decimal.Truncate(item.Amount), item.Amount));

        Assert.Empty(Vat.Allocate(0m, []));
        Assert.Equal([0m, 0m], Vat.Allocate(0m, [("a", 0m), ("b", 0m)]).Select(item => item.Amount));
    }

    [Fact]
    public void Allocate_rejects_non_whole_negative_or_unallocatable_totals()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Vat.Allocate(-1m, [("a", 1m)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Vat.Allocate(1.5m, [("a", 1m)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Vat.Allocate(1m, [("a", -1m)]));
        Assert.Throws<InvalidOperationException>(() => Vat.Allocate(1m, []));
        Assert.Throws<InvalidOperationException>(() => Vat.Allocate(1m, [("a", 0m)]));
    }

    [Theory]
    [InlineData(VatPricingMode.TaxExclusive)]
    [InlineData(VatPricingMode.TaxInclusive)]
    public void Discounts_and_taxable_and_non_taxable_charges_keep_the_invariant(VatPricingMode mode)
    {
        var cart = new Cart();
        cart.SetVatPolicy(new VatPolicy(0.10m, mode, 2));
        cart.ConfigurePricing([], [
            Charge("service", ServiceChargeKind.Percentage, 10m, ServiceChargeVatTreatment.Taxable, "service"),
            Charge("packing", ServiceChargeKind.FixedAmount, 5_000m, ServiceChargeVatTreatment.NonTaxable, "packing")],
            clock: new FixedTimeProvider(Now));
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        cart.ApplyAdjustment(new PriceAdjustment("discount", PriceAdjustmentSource.Manual,
            PriceAdjustmentKind.FixedAmount, "Giảm", 10_000m, 10_000m, "test", "actor"));

        Assert.Equal(90_000m, cart.NetSubtotal);
        Assert.Equal(9_000m, cart.TaxableServiceChargeTotal);
        Assert.Equal(14_000m, cart.ServiceChargeTotal);
        var nonTaxable = cart.ServiceChargeTotal - cart.TaxableServiceChargeTotal;
        Assert.Equal(5_000m, nonTaxable);
        Assert.Equal(cart.Total, cart.TaxableNet + cart.Tax + nonTaxable);
        if (mode == VatPricingMode.TaxExclusive)
        {
            Assert.Equal(9_900m, cart.Tax);       // 10% of 99,000 taxable net
            Assert.Equal(113_900m, cart.Total);
        }
        else
        {
            Assert.Equal(9_000m, cart.Tax);       // round(99,000 × 0.1 ÷ 1.1); non-taxable 5,000 stays outside the base
            Assert.Equal(90_000m, cart.TaxableNet);
            Assert.Equal(104_000m, cart.Total);
        }

        var preview = PricingEngine.Evaluate(cart, [], [
            Charge("service", ServiceChargeKind.Percentage, 10m, ServiceChargeVatTreatment.Taxable, "service"),
            Charge("packing", ServiceChargeKind.FixedAmount, 5_000m, ServiceChargeVatTreatment.NonTaxable, "packing")],
            cart.SalesChannel, cart.BranchId, Now);
        Assert.Equal(cart.Tax, preview.Tax);
        Assert.Equal(cart.Total, preview.Total);

        var order = Order.From(cart, "ORD-INV", Now, PaymentMethod.Cash, cart.Total);
        Assert.Equal(cart.Tax, order.Tax);
        Assert.Equal(cart.Total, order.Total);
        Assert.Equal(mode, order.VatMode);
        Assert.Equal(2, order.VatPolicyRevision);
    }

    // InlineData cannot carry decimal constants, and routing the expectation through double corrupts it
    // on .NET 11 ((decimal)0.08d is the exact binary expansion, not 0.08m) — pass text and parse exactly.
    [Theory]
    [InlineData("8", "0.08")]
    [InlineData("8.25", "0.0825")]
    [InlineData("0", "0")]
    [InlineData("100", "1")]
    public void Percentage_with_at_most_two_decimals_is_accepted(string percentage, string rate) =>
        Assert.Equal(
            decimal.Parse(rate, System.Globalization.CultureInfo.InvariantCulture),
            Vat.FromPercentage(decimal.Parse(percentage, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData(8.125)]
    [InlineData(0.001)]
    [InlineData(-1)]
    [InlineData(100.01)]
    public void Percentage_with_excess_scale_or_out_of_range_is_rejected_not_rounded(decimal percentage) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Vat.FromPercentage(percentage));

    [Fact]
    public void Policy_validation_fails_closed_for_unknown_mode_bad_rate_or_negative_revision()
    {
        Assert.Throws<InvalidOperationException>(() => new VatPolicy(0.1m, (VatPricingMode)7, 1).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() => new VatPolicy(1.5m, VatPricingMode.TaxExclusive, 1).Validate());
        Assert.Throws<InvalidOperationException>(() => new VatPolicy(0.1m, VatPricingMode.TaxExclusive, -1).Validate());
        Assert.Throws<InvalidOperationException>(() => Vat.Compute(100m, 0.1m, (VatPricingMode)7));
        Assert.Throws<InvalidOperationException>(() => new Cart().SetVatPolicy(new VatPolicy(0.1m, (VatPricingMode)7, 1)));
        Assert.Equal(new VatPolicy(0.08m, VatPricingMode.TaxExclusive, 0), VatPolicy.Legacy(0.08m));
        Assert.True(new VatPolicy(0.1m, VatPricingMode.TaxInclusive, 1).IsInclusive);
    }

    // ---------------------------------------------------------------- captured snapshots

    [Fact]
    public void Open_bill_snapshot_keeps_its_policy_and_legacy_json_omits_new_fields()
    {
        var legacy = CartWith(VatPolicy.Legacy(0.08m), 25_000m);
        legacy.AssignOrderCode("ORD-LEGACY");
        var legacyBill = OpenBill.Capture("legacy", legacy);
        Assert.DoesNotContain("VatMode", legacyBill.CartJson);
        Assert.DoesNotContain("VatPolicyRevision", legacyBill.CartJson);
        var legacyRestored = legacyBill.RestoreCart();
        Assert.Equal(VatPricingMode.TaxExclusive, legacyRestored.VatMode);
        Assert.Equal(0, legacyRestored.VatPolicyRevision);
        Assert.Equal(legacy.Total, legacyRestored.Total);
        Assert.Equal(legacy.PaymentSnapshotKey(), legacyRestored.PaymentSnapshotKey());

        var inclusive = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 4), 25_000m);
        inclusive.AssignOrderCode("ORD-INCL");
        var bill = OpenBill.Capture("incl", inclusive);
        Assert.Contains("\"VatMode\":1", bill.CartJson);
        Assert.Contains("\"VatPolicyRevision\":4", bill.CartJson);

        // A later policy (what Settings now says) never leaks into the restored bill.
        var future = CartWith(new VatPolicy(0.08m, VatPricingMode.TaxExclusive, 5), 25_000m);
        Assert.Equal(27_000m, future.Total);
        var restored = bill.RestoreCart();
        Assert.Equal(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 4), restored.VatPolicy);
        Assert.Equal(25_000m, restored.Total);
        Assert.Equal(2_273m, restored.Tax);
        Assert.Equal(inclusive.PaymentSnapshotKey(), restored.PaymentSnapshotKey());

        var loaded = new Cart();
        loaded.SetVatPolicy(new VatPolicy(0.05m, VatPricingMode.TaxExclusive, 9));
        loaded.LoadBill(bill);
        Assert.Equal(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 4), loaded.VatPolicy);
        Assert.Equal(25_000m, loaded.Total);
    }

    [Fact]
    public void Pre_upgrade_open_bill_json_without_mode_restores_as_legacy_exclusive()
    {
        var legacy = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxExclusive, 0), 25_000m);
        legacy.AssignOrderCode("ORD-OLD");
        var json = OpenBill.Capture("old", legacy).CartJson;
        Assert.DoesNotContain("Vat" + "Mode", json);

        var restored = new OpenBill("old", "ORD-OLD", json).RestoreCart();
        Assert.Equal(VatPolicy.Legacy(0.10m), restored.VatPolicy);
        Assert.Equal(27_500m, restored.Total);
    }

    [Fact]
    public void Malformed_mode_in_open_bill_snapshot_fails_closed()
    {
        var cart = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 1), 25_000m);
        cart.AssignOrderCode("ORD-BAD");
        var json = OpenBill.Capture("bad", cart).CartJson.Replace("\"VatMode\":1", "\"VatMode\":9");
        Assert.Throws<InvalidOperationException>(() => new OpenBill("bad", "ORD-BAD", json).RestoreCart());
    }

    [Fact]
    public void Payment_snapshot_key_changes_only_for_non_legacy_policy()
    {
        var legacyA = CartWith(VatPolicy.Legacy(0.10m), 25_000m);
        var legacyB = CartWith(VatPolicy.Legacy(0.10m), 25_000m);
        var revisionOne = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxExclusive, 1), 25_000m);
        var inclusive = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 1), 25_000m);
        var inclusiveRevTwo = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 2), 25_000m);

        Assert.Equal(legacyA.PaymentSnapshotKey(), legacyB.PaymentSnapshotKey());
        Assert.NotEqual(legacyA.PaymentSnapshotKey(), revisionOne.PaymentSnapshotKey());
        Assert.NotEqual(revisionOne.PaymentSnapshotKey(), inclusive.PaymentSnapshotKey());
        Assert.NotEqual(inclusive.PaymentSnapshotKey(), inclusiveRevTwo.PaymentSnapshotKey());
    }

    [Fact]
    public void Recovery_snapshot_round_trips_policy_through_json_and_legacy_json_omits_fields()
    {
        var legacy = CartWith(VatPolicy.Legacy(0.08m), 25_000m);
        var legacyJson = JsonSerializer.Serialize(legacy.CaptureRecoverySnapshot());
        Assert.DoesNotContain("VatMode", legacyJson);
        Assert.DoesNotContain("VatPolicyRevision", legacyJson);

        var cart = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 6), 25_000m);
        var json = JsonSerializer.Serialize(cart.CaptureRecoverySnapshot());
        var restored = new Cart();
        restored.SetVatPolicy(new VatPolicy(0.08m, VatPricingMode.TaxExclusive, 7)); // current Settings differ
        restored.RestoreRecoverySnapshot(JsonSerializer.Deserialize<CartRecoverySnapshot>(json)!);

        Assert.Equal(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 6), restored.VatPolicy);
        Assert.Equal(25_000m, restored.Total);
        Assert.Equal(cart.PaymentSnapshotKey(), restored.PaymentSnapshotKey());

        var badJson = json.Replace("\"VatMode\":1", "\"VatMode\":4");
        Assert.Throws<InvalidOperationException>(() =>
            new Cart().RestoreRecoverySnapshot(JsonSerializer.Deserialize<CartRecoverySnapshot>(badJson)!));
    }

    [Fact]
    public void Order_and_receipt_snapshot_carry_mode_and_revision_and_print_inclusive_label()
    {
        var cart = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 3), 25_000m);
        var order = Order.From(cart, "ORD-REC", Now, PaymentMethod.Cash, 25_000m);

        Assert.Equal(VatPricingMode.TaxInclusive, order.VatMode);
        Assert.Equal(3, order.VatPolicyRevision);
        Assert.Equal(2_273m, order.Tax);
        Assert.Equal(25_000m, order.Total);
        var orderJson = JsonSerializer.Serialize(order);
        Assert.Contains("\"VatMode\":1", orderJson);
        Assert.Equal(VatPricingMode.TaxInclusive, JsonSerializer.Deserialize<Order>(orderJson)!.VatMode);

        var legacyJson = JsonSerializer.Serialize(Order.From(CartWith(VatPolicy.Legacy(0.08m), 1_000m), "ORD-L", Now, PaymentMethod.Cash, 1_080m));
        Assert.DoesNotContain("VatMode", legacyJson);
        Assert.DoesNotContain("VatPolicyRevision", legacyJson);

        var snapshot = ReceiptSnapshot.FromOrder(order, ReceiptInvoiceSettings.Default);
        Assert.Equal(VatPricingMode.TaxInclusive, snapshot.VatMode);
        var text = Receipt.Render(order, "Quán");
        Assert.Contains("Đã gồm VAT 10%", text);
        Assert.DoesNotContain("Thuế VAT", text);
    }

    [Fact]
    public void Split_keeps_the_source_policy_and_merge_refuses_a_different_mode()
    {
        var source = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 5), 25_000m, 10_000m);
        source.AssignOrderCode("B1");
        var sourceBill = OpenBill.Capture("b1", source);

        var split = BillOperations.Split(sourceBill, new Dictionary<int, int> { [1] = 1 }, "B2");
        var left = split.Source.RestoreCart();
        var right = split.Target.RestoreCart();
        Assert.Equal(source.VatPolicy, left.VatPolicy);
        Assert.Equal(source.VatPolicy, right.VatPolicy);
        Assert.Equal(source.Total, left.Total + right.Total);

        var otherMode = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxExclusive, 5), 10_000m);
        otherMode.AssignOrderCode("B3");
        Assert.Throws<InvalidOperationException>(() =>
            BillOperations.Merge(sourceBill, [OpenBill.Capture("b3", otherMode)]));

        var sameMode = CartWith(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 5), 10_000m);
        sameMode.AssignOrderCode("B4");
        var merged = BillOperations.Merge(sourceBill, [OpenBill.Capture("b4", sameMode)]).RestoreCart();
        Assert.Equal(source.VatPolicy, merged.VatPolicy);
        Assert.Equal(45_000m, merged.Total);
    }

    // ---------------------------------------------------------------- persisted settings policy

    [Fact]
    public async Task Fresh_install_reads_legacy_exclusive_revision_zero()
    {
        var policy = await new SqliteSettingsStore(Db()).GetVatPolicyAsync();
        Assert.Equal(VatPolicy.Legacy(Vat.DefaultRate), policy);
    }

    [Fact]
    public async Task Pre_upgrade_rate_only_row_reads_as_legacy_exclusive_revision_zero()
    {
        var path = Db("legacy");
        var store = new SqliteSettingsStore(path);
        await store.GetVatPolicyAsync(); // creates the settings table
        using (var connection = new SQLiteConnection(path))
            connection.Execute("INSERT INTO settings (Key, DecimalValue) VALUES ('vat-rate', ?)", 0.1m);

        Assert.Equal(VatPolicy.Legacy(0.1m), await new SqliteSettingsStore(path).GetVatPolicyAsync());
        Assert.Equal(0.1m, await new SqliteSettingsStore(path).GetVatRateAsync());
    }

    [Fact]
    public async Task Revision_increments_on_every_save_and_survives_restart()
    {
        var path = Db();
        var store = new SqliteSettingsStore(path);

        var first = await store.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        Assert.Equal(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 1), first);
        var second = await store.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive); // identical values: still a new revision
        Assert.Equal(2, second.Revision);

        await store.SetVatRateAsync(0.05m); // rate-only change keeps the mode, bumps the revision
        var afterRate = await store.GetVatPolicyAsync();
        Assert.Equal(new VatPolicy(0.05m, VatPricingMode.TaxInclusive, 3), afterRate);

        // Another store instance (another connection / restart) continues the same monotonic sequence.
        var restarted = new SqliteSettingsStore(path);
        Assert.Equal(afterRate, await restarted.GetVatPolicyAsync());
        Assert.Equal(0.05m, await restarted.GetVatRateAsync());
        Assert.Equal(new VatPolicy(0m, VatPricingMode.TaxExclusive, 4), await restarted.SetVatPolicyAsync(0m, VatPricingMode.TaxExclusive));
        Assert.Equal(5, (await store.SetVatPolicyAsync(0.08m, VatPricingMode.TaxExclusive)).Revision);
        Assert.Equal(new VatPolicy(0.08m, VatPricingMode.TaxExclusive, 5), await new SqliteSettingsStore(path).GetVatPolicyAsync());
    }

    [Fact]
    public async Task Zero_rate_persists_the_selected_mode()
    {
        var path = Db();
        await new SqliteSettingsStore(path).SetVatPolicyAsync(0m, VatPricingMode.TaxInclusive);
        Assert.Equal(new VatPolicy(0m, VatPricingMode.TaxInclusive, 1), await new SqliteSettingsStore(path).GetVatPolicyAsync());
    }

    [Fact]
    public async Task Invalid_rate_or_mode_saves_nothing()
    {
        var path = Db();
        var store = new SqliteSettingsStore(path);
        var saved = await store.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.SetVatPolicyAsync(1.01m, VatPricingMode.TaxExclusive));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.SetVatPolicyAsync(-0.01m, VatPricingMode.TaxExclusive));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetVatPolicyAsync(0.08m, (VatPricingMode)5));

        Assert.Equal(saved, await new SqliteSettingsStore(path).GetVatPolicyAsync());
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("{\"Mode\":9,\"Revision\":1}")]
    [InlineData("{\"Mode\":1,\"Revision\":-2}")]
    [InlineData("null")]
    public async Task Malformed_stored_policy_fails_closed(string stored)
    {
        var path = Db();
        await new SqliteSettingsStore(path).SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        using (var connection = new SQLiteConnection(path))
            connection.Execute("UPDATE settings SET TextValue = ? WHERE Key = 'vat-policy'", stored);

        await Assert.ThrowsAsync<InvalidDataException>(() => new SqliteSettingsStore(path).GetVatPolicyAsync());
    }

    [Theory]
    [InlineData("{not json")]
    [InlineData("{\"Mode\":9,\"Revision\":4}")]
    [InlineData("null")]
    public async Task A_malformed_stored_policy_is_repaired_by_saving_a_valid_one_with_a_monotonic_revision(string stored)
    {
        var path = Db();
        await new SqliteSettingsStore(path).SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        using (var connection = new SQLiteConnection(path))
            connection.Execute("UPDATE settings SET TextValue = ? WHERE Key = 'vat-policy'", stored);
        var store = new SqliteSettingsStore(path);
        await Assert.ThrowsAsync<InvalidDataException>(() => store.GetVatPolicyAsync()); // still fails closed for pricing

        var repaired = await store.SetVatPolicyAsync(0.08m, VatPricingMode.TaxExclusive);

        Assert.True(repaired.Revision >= 2, "revision must stay ahead of anything issued before the damage");
        Assert.Equal(repaired, await new SqliteSettingsStore(path).GetVatPolicyAsync());
        // A rate-only save also repairs (the owner may only touch the rate field).
        using (var connection = new SQLiteConnection(path))
            connection.Execute("UPDATE settings SET TextValue = ? WHERE Key = 'vat-policy'", "{not json");
        var again = await new SqliteSettingsStore(path).SetVatRateAsync(0.1m).ContinueWith(_ => new SqliteSettingsStore(path).GetVatPolicyAsync()).Unwrap();
        Assert.Equal(0.1m, again.Rate);
    }

    [Fact]
    public async Task Concurrent_policy_reads_never_mix_an_old_rate_with_a_new_mode_or_revision()
    {
        var path = Db();
        var writer = new SqliteSettingsStore(path);
        await writer.SetVatPolicyAsync(0.08m, VatPricingMode.TaxExclusive);
        using var stop = new CancellationTokenSource();
        var pairs = new Dictionary<decimal, VatPricingMode> { [0.08m] = VatPricingMode.TaxExclusive, [0.10m] = VatPricingMode.TaxInclusive };
        var flipping = Task.Run(async () =>
        {
            var inclusive = false;
            while (!stop.IsCancellationRequested)
            {
                inclusive = !inclusive;
                await writer.SetVatPolicyAsync(inclusive ? 0.10m : 0.08m, inclusive ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive);
            }
        });
        try
        {
            var reader = new SqliteSettingsStore(path);
            for (var index = 0; index < 150; index++)
            {
                var policy = await reader.GetVatPolicyAsync();
                Assert.Equal(pairs[policy.Rate], policy.Mode); // rate and mode always belong to the same revision
            }
        }
        finally { stop.Cancel(); await flipping; }
    }

    [Fact]
    public async Task Authorized_store_requires_settings_manage_to_change_policy()
    {
        var path = Db();
        var inner = new SqliteSettingsStore(path);
        var anonymous = new AuthSession(new SqliteUserStore(path), new NoWorkSessions(), new Pbkdf2PasswordHasher());
        var guarded = new AuthorizedSettingsStore(inner, anonymous);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => guarded.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => guarded.SetVatRateAsync(0.10m));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => guarded.GetVatPolicyAsync());
        Assert.Equal(VatPolicy.Legacy(Vat.DefaultRate), await inner.GetVatPolicyAsync());

        var admin = new AuthSession(new SqliteUserStore(path), new NoWorkSessions(), new Pbkdf2PasswordHasher());
        Assert.True((await admin.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
        Assert.True((await admin.LoginAsync("admin", "admin-password")).Success);
        var saved = await new AuthorizedSettingsStore(inner, admin).SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        Assert.Equal(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 1), saved);
    }

    [Fact]
    public async Task Persisted_open_bill_and_order_keep_their_policy_after_settings_change()
    {
        var path = Db();
        var settings = new SqliteSettingsStore(path);
        var policy = await settings.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);

        var billCart = CartWith(policy, 25_000m);
        billCart.AssignOrderCode("ORD-BILL");
        var bills = new SqliteOpenBillStore(path);
        var bill = await bills.SaveAsync(OpenBill.Capture("bill", billCart), "cashier", "shift");

        var orderCart = CartWith(policy, 25_000m);
        var at = new DateTimeOffset(2026, 9, 7, 9, 0, 0, TimeSpan.FromHours(7));
        var orders = new SqliteOrderStore(path);
        await orders.SaveAsync(Order.From(orderCart, "ORD-PAID", at, PaymentMethod.Cash, 25_000m));
        await orders.SaveAsync(Order.From(CartWith(VatPolicy.Legacy(0.08m), 25_000m), "ORD-LEGACY", at.AddMinutes(1), PaymentMethod.Cash, 27_000m));

        var changed = await settings.SetVatPolicyAsync(0.08m, VatPricingMode.TaxExclusive);
        Assert.Equal(2, changed.Revision);

        var restoredBill = (await new SqliteOpenBillStore(path).FindAsync(bill.Id))!.RestoreCart();
        Assert.Equal(policy, restoredBill.VatPolicy);
        Assert.Equal(25_000m, restoredBill.Total);
        Assert.Equal(2_273m, restoredBill.Tax);

        var stored = await new SqliteOrderStore(path).ByDateAsync(DateOnly.FromDateTime(at.Date));
        var paid = stored.Single(order => order.Code == "ORD-PAID");
        Assert.Equal(VatPricingMode.TaxInclusive, paid.VatMode);
        Assert.Equal(1, paid.VatPolicyRevision);
        Assert.Equal(2_273m, paid.Tax);
        Assert.Equal(25_000m, paid.Total);
        var legacy = stored.Single(order => order.Code == "ORD-LEGACY");
        Assert.Equal(VatPricingMode.TaxExclusive, legacy.VatMode);
        Assert.Equal(0, legacy.VatPolicyRevision);
        Assert.Equal(27_000m, legacy.Total);
    }

    private static ServiceChargeRule Charge(string id, ServiceChargeKind kind, decimal value,
        ServiceChargeVatTreatment vat, string group) => new(id, id.ToUpperInvariant(), id, [SalesChannel.Takeaway], kind, value, vat,
        Now.AddDays(-1), Now.AddDays(1), "UTC", Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59),
        StackingGroup: group, Status: PricingRuleStatus.Published);

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class NoWorkSessions : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
    }
}
