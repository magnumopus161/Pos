using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class PricingTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 7, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Scheduled_price_service_charge_and_vat_follow_explicit_order()
    {
        var cart = new Cart();
        cart.SetVatRate(0.08m);
        cart.ConfigurePricing(
            [Book("book", "BOOK", 80_000m, 10)],
            [Charge("service", "SERVICE", 10m, ServiceChargeVatTreatment.Taxable)],
            clock: new FixedTimeProvider(Now));
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        cart.ApplyAdjustment(new PriceAdjustment("discount", PriceAdjustmentSource.Manual,
            PriceAdjustmentKind.FixedAmount, "Giảm", 10_000m, 10_000m, "test", "actor"));

        Assert.Equal(80_000m, cart.Subtotal);
        Assert.Equal(10_000m, cart.DiscountTotal);
        Assert.Equal(7_000m, cart.ServiceChargeTotal);
        Assert.Equal(6_160m, cart.Tax);
        Assert.Equal(83_160m, cart.Total);

        var order = Order.From(cart, "ORD-PRICE", Now, PaymentMethod.Cash, cart.Total);
        Assert.Equal(100_000m, order.BasePriceSubtotal);
        Assert.Equal(7_000m, order.ServiceChargeTotal);
        Assert.Equal("book", Assert.Single(order.Items).AppliedPrice!.RuleId);
        Assert.Equal("service", Assert.Single(order.ServiceCharges).RuleId);
    }

    [Fact]
    public void Isolated_recovery_copy_cannot_clear_live_cart_scheduled_price()
    {
        var live = new Cart();
        live.ConfigurePricing(
            [Book("book", "BOOK", 80_000m, 10)],
            [Charge("service", "SERVICE", 10m, ServiceChargeVatTreatment.Taxable)],
            clock: new FixedTimeProvider(Now));
        live.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));

        var evaluation = new Cart();
        evaluation.RestoreRecoverySnapshot(live.CaptureRecoverySnapshot());
        evaluation.RemoveAdjustments(PriceAdjustmentSource.Promotion);

        Assert.Equal(80_000m, live.Subtotal);
        Assert.Equal(8_000m, live.ServiceChargeTotal);
        Assert.Equal(100_000m, evaluation.Subtotal);
    }

    [Fact]
    public void Non_taxable_fixed_service_charge_is_excluded_from_vat()
    {
        var cart = new Cart();
        cart.SetVatRate(0.08m);
        cart.ConfigurePricing([], [Charge("fixed", "FIXED", 5_000m, ServiceChargeVatTreatment.NonTaxable, ServiceChargeKind.FixedAmount)], clock: new FixedTimeProvider(Now));
        cart.Add(new Product("p1", "Trà", 100_000m, "Đồ uống"));

        Assert.Equal(5_000m, cart.ServiceChargeTotal);
        Assert.Equal(8_000m, cart.Tax);
        Assert.Equal(113_000m, cart.Total);
    }

    [Fact]
    public void Overnight_schedule_uses_start_day_and_exclusive_boundaries()
    {
        var days = new[] { DayOfWeek.Monday };
        var from = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = from.AddYears(1);

        Assert.True(PricingRules.IsEffective(new(2026, 9, 7, 22, 0, 0, TimeSpan.Zero), from, to, "UTC", days, new(22, 0), new(2, 0)));
        Assert.True(PricingRules.IsEffective(new(2026, 9, 8, 1, 59, 59, TimeSpan.Zero), from, to, "UTC", days, new(22, 0), new(2, 0)));
        Assert.False(PricingRules.IsEffective(new(2026, 9, 8, 2, 0, 0, TimeSpan.Zero), from, to, "UTC", days, new(22, 0), new(2, 0)));
        Assert.False(PricingRules.IsEffective(new(2026, 9, 7, 21, 59, 59, TimeSpan.Zero), from, to, "UTC", days, new(22, 0), new(2, 0)));
    }

    [Fact]
    public void Empty_cart_has_no_fixed_service_charge_and_non_overlapping_schedules_do_not_conflict()
    {
        var cart = new Cart();
        cart.ConfigurePricing([], [Charge("fixed", "FIXED", 5_000m, ServiceChargeVatTreatment.NonTaxable, ServiceChargeKind.FixedAmount)], clock: new FixedTimeProvider(Now));
        Assert.Equal(0m, cart.ServiceChargeTotal);
        Assert.Equal(0m, cart.Total);

        var morning = Book("morning", "MORNING", 90_000m, 1) with { StartsAt = new(6, 0), EndsAt = new(10, 0) };
        var evening = Book("evening", "EVENING", 80_000m, 1) with { StartsAt = new(18, 0), EndsAt = new(22, 0) };
        Assert.Empty(PricingRules.PreviewConflicts([morning, evening], []));
    }

    [Fact]
    public void Changing_channel_reprices_and_invalidates_old_discount_allocations()
    {
        var dineIn = Book("dine", "DINE", 120_000m, 1) with { Channels = [SalesChannel.DineIn] };
        var cart = new Cart();
        cart.ConfigurePricing([dineIn], [], clock: new FixedTimeProvider(Now));
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        cart.ApplyAdjustment(new PriceAdjustment("discount", PriceAdjustmentSource.Manual,
            PriceAdjustmentKind.FixedAmount, "Giảm", 10_000m, 10_000m));
        cart.AttachDiningTable(new DiningTableSnapshot("t1", "Bàn 1", "a1", "Tầng 1"));

        Assert.Equal(SalesChannel.DineIn, cart.SalesChannel);
        Assert.Equal(120_000m, cart.Subtotal);
        Assert.Empty(cart.Adjustments);
    }

    [Fact]
    public void Conflict_preview_and_runtime_choose_same_deterministic_winner()
    {
        var low = Book("z-low", "LOW", 90_000m, 1);
        var high = Book("a-high", "HIGH", 80_000m, 5);
        var conflicts = PricingRules.PreviewConflicts([low, high], []);
        Assert.Equal("a-high", Assert.Single(conflicts).WinnerRuleId);

        var cart = new Cart();
        cart.ConfigurePricing([low, high], [], clock: new FixedTimeProvider(Now));
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        Assert.Equal(80_000m, Assert.Single(cart.Lines).UnitPrice);
        Assert.Equal("a-high", Assert.Single(cart.AppliedPrices).RuleId);
    }

    [Fact]
    public void Override_requires_permission_and_reason_and_is_snapshotted()
    {
        var cart = new Cart();
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        var line = Assert.Single(cart.Lines);
        Assert.Throws<UnauthorizedAccessException>(() => cart.OverridePrice(line, 70_000m, "Khách VIP", User([])));
        Assert.Throws<InvalidOperationException>(() => cart.OverridePrice(line, 70_000m, "", User([PosPermission.PriceOverride])));

        cart.OverridePrice(line, 70_000m, "Khách VIP", User([PosPermission.PriceOverride]));
        var order = Order.From(cart, "ORD-OVERRIDE", Now, PaymentMethod.Cash, cart.Total);
        var snapshot = Assert.Single(order.Items).PriceOverride!;
        Assert.Equal(100_000m, snapshot.BeforeUnitPrice);
        Assert.Equal(70_000m, snapshot.AfterUnitPrice);
        Assert.Equal("Khách VIP", snapshot.Reason);
    }

    [Fact]
    public void Cashier_price_override_accepts_one_time_manager_approval_and_snapshots_both_actors()
    {
        var cart = new Cart();
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        var cashier = User([]) with { Id = "cashier", DisplayName = "Thu ngân" };
        var manager = User([PosPermission.PriceOverride]) with { Id = "manager", DisplayName = "Quản lý ca" };

        cart.OverridePrice(Assert.Single(cart.Lines), 70_000m, "Giá xử lý khiếu nại", cashier, manager);

        var snapshot = Assert.Single(Order.From(cart, "ORD-APPROVED", Now, PaymentMethod.Cash, cart.Total).Items).PriceOverride!;
        Assert.Equal("cashier", snapshot.ActorId);
        Assert.Equal("manager", snapshot.ApprovedById);
        Assert.Equal("Quản lý ca", snapshot.ApprovedByName);
    }

    [Fact]
    public void Percentage_service_charge_uses_final_override_price_without_readding_options()
    {
        var cart = new Cart();
        cart.ConfigurePricing([], [Charge("service", "SERVICE", 10m, ServiceChargeVatTreatment.NonTaxable)],
            clock: new FixedTimeProvider(Now));
        cart.AddConfigured(new Product("p1", "Cà phê", 100_000m, "Đồ uống"),
            [new CartSelectedOption("size", "Kích cỡ", "large", "Lớn", 20_000m)]);
        var line = Assert.Single(cart.Lines);
        Assert.Equal(120_000m, line.UnitPrice);

        cart.OverridePrice(line, 70_000m, "Giá hợp đồng đã gồm tùy chọn", User([PosPermission.PriceOverride]));

        Assert.Equal(70_000m, cart.Subtotal);
        Assert.Equal(7_000m, cart.ServiceChargeTotal);
        Assert.Equal(77_000m + cart.Tax, cart.Total);
    }

    [Fact]
    public async Task Pricing_store_is_permissioned_audited_and_published_version_is_immutable()
    {
        var path = TempDb();
        try
        {
            var store = new SqlitePricingStore(path);
            var rule = Book("book", "BOOK", 80_000m, 1) with { Status = PricingRuleStatus.Draft };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => store.SavePriceBookAsync(rule, User([]), "Tạo"));
            await store.SavePriceBookAsync(rule, User([PosPermission.PricingManage]), "Tạo bảng giá");
            await store.SavePriceBookAsync(rule with { Status = PricingRuleStatus.Published }, User([PosPermission.PricingManage]), "Duyệt phát hành");

            var saved = Assert.Single(await store.PriceBooksAsync());
            Assert.Equal(PricingRuleStatus.Published, saved.Status);
            Assert.Equal(new[] { "Create", "Publish" }, (await store.AuditAsync()).OrderBy(x => x.Timestamp).Select(x => x.Action));
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SavePriceBookAsync(saved with { Name = "Bị sửa" }, User([PosPermission.PricingManage]), "Sửa trực tiếp"));
            await store.SavePriceBookAsync(saved with { Name = "Phiên bản mới", Version = 2 }, User([PosPermission.PricingManage]), "Tạo phiên bản 2");
            Assert.Equal(2, Assert.Single(await store.PriceBooksAsync()).Version);
        }
        finally { DeleteDb(path); }
    }

    [Fact]
    public async Task Paid_order_persists_price_and_inventory_override_requester_approver_audits()
    {
        var path = TempDb();
        try
        {
            var cashier = User([]) with { Id = "cashier", DisplayName = "Thu ngân" };
            var manager = User([PosPermission.PriceOverride, PosPermission.InventoryOverride]) with { Id = "manager", DisplayName = "Quản lý ca" };
            var inventoryApproval = new InventoryOverrideSnapshot("stock-approval", "p1", 1, "Hết sữa nhưng đã kiểm đếm",
                cashier.Id, cashier.DisplayName, manager.Id, manager.DisplayName, Now);
            var cart = new Cart();
            cart.AddConfigured(new Product("p1", "Cà phê", 100_000m, "Đồ uống"), [], quantity: 1, inventoryOverride: inventoryApproval);
            cart.OverridePrice(Assert.Single(cart.Lines), 75_000m, "Giá xử lý khiếu nại", cashier, manager);
            var order = Order.From(cart, "ORD-MANAGER-AUDIT", Now, PaymentMethod.Cash, cart.Total, cashier: cashier);
            var payment = PaymentSession.Create(order.Code, order.Total, cashier.Id, cashier.DisplayName, "shift", Now)
                .AddSucceededCash(order.Total, order.Total, Now);

            await new SqliteOrderStore(path).SavePaidAsync(order, payment);

            var audits = await new SqlitePricingStore(path).AuditAsync();
            var price = Assert.Single(audits, audit => audit.Action == "PriceOverride");
            var stock = Assert.Single(audits, audit => audit.Action == "InventoryOverride");
            Assert.Equal(cashier.Id, price.ActorId);
            Assert.Contains(manager.Id, price.SafeSummary);
            Assert.Equal(cashier.Id, stock.ActorId);
            Assert.Contains(manager.Id, stock.SafeSummary);
            Assert.Equal(inventoryApproval.Reason, stock.Reason);
        }
        finally { DeleteDb(path); }
    }

    [Fact]
    public async Task Paid_order_roundtrip_preserves_immutable_pricing_snapshots()
    {
        var path = TempDb();
        try
        {
            var cart = new Cart();
            cart.ConfigurePricing([Book("book", "BOOK", 80_000m, 1)],
                [Charge("fixed", "FIXED", 5_000m, ServiceChargeVatTreatment.NonTaxable, ServiceChargeKind.FixedAmount)],
                clock: new FixedTimeProvider(Now));
            cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
            cart.OverridePrice(Assert.Single(cart.Lines), 75_000m, "Giá hợp đồng", User([PosPermission.PriceOverride]));
            var order = Order.From(cart, "ORD-ROUNDTRIP", Now, PaymentMethod.Cash, cart.Total,
                cashier: User([PosPermission.PriceOverride]));
            var payment = PaymentSession.Create(order.Code, order.Total, "actor", "Quản lý", "shift", Now)
                .AddSucceededCash(order.Total, order.Total, Now);
            var store = new SqliteOrderStore(path);
            await store.SavePaidAsync(order, payment);

            var restored = Assert.Single(await store.ByDateAsync(DateOnly.FromDateTime(Now.Date)));
            Assert.Equal(SalesChannel.Takeaway, restored.SalesChannel);
            Assert.Equal(5_000m, restored.ServiceChargeTotal);
            Assert.Equal("fixed", Assert.Single(restored.ServiceCharges).RuleId);
            Assert.Equal("book", Assert.Single(restored.Items).AppliedPrice!.RuleId);
            Assert.Equal("Giá hợp đồng", Assert.Single(restored.Items).PriceOverride!.Reason);
            Assert.Equal(order.Total, restored.Total);
        }
        finally { DeleteDb(path); }
    }

    [Fact]
    public void Receipt_separates_base_price_service_charge_discount_and_tax()
    {
        var cart = new Cart();
        cart.ConfigurePricing([Book("book", "BOOK", 80_000m, 1)], [Charge("fixed", "FIXED", 5_000m, ServiceChargeVatTreatment.NonTaxable, ServiceChargeKind.FixedAmount)], clock: new FixedTimeProvider(Now));
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        var order = Order.From(cart, "ORD-RECEIPT", Now, PaymentMethod.Cash, cart.Total);
        var text = Receipt.Render(order, "Quán");
        Assert.Contains("Giá niêm yết", text);
        Assert.Contains("Phụ thu", text);
        Assert.Contains("Thuế VAT", text);
    }

    private static PriceBook Book(string id, string code, decimal price, int priority) => new(id, code, code,
        [SalesChannel.Takeaway], [new ProductPrice("p1", price)], Now.AddDays(-1), Now.AddDays(1), "UTC",
        Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59), priority, Status: PricingRuleStatus.Published);

    private static ServiceChargeRule Charge(string id, string code, decimal value, ServiceChargeVatTreatment vat,
        ServiceChargeKind kind = ServiceChargeKind.Percentage) => new(id, code, code, [SalesChannel.Takeaway], kind, value, vat,
        Now.AddDays(-1), Now.AddDays(1), "UTC", Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59), Status: PricingRuleStatus.Published);

    private static UserAccount User(IEnumerable<PosPermission> permissions)
        => new("actor", "actor", "ACTOR", "Quản lý", UserRole.Administrator, "hash", permissions.ToHashSet(), true, Now, Now);
    private static string TempDb() => Path.Combine(Path.GetTempPath(), $"pos-pricing-{Guid.NewGuid():N}.db3");
    private static void DeleteDb(string path)
    {
        GC.Collect(); GC.WaitForPendingFinalizers();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
            try { if (File.Exists(path + suffix)) File.Delete(path + suffix); } catch (IOException) { }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
