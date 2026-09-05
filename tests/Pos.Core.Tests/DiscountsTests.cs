using Pos.Core;

namespace Pos.Core.Tests;

public class DiscountsTests
{
    [Fact]
    public void Percentage_discount_recomputes_vat_and_total()
    {
        var cart = new Cart();
        cart.SetVatRate(0.08m);
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));

        cart.ApplyAdjustment(DiscountCalculator.ManualPercentage(cart, 10m, "Khuyến mãi", User("u1", PosPermission.DiscountApply)));

        Assert.Equal(100_000m, cart.Subtotal);
        Assert.Equal(10_000m, cart.DiscountTotal);
        Assert.Equal(90_000m, cart.NetSubtotal);
        Assert.Equal(7_200m, cart.Tax);
        Assert.Equal(97_200m, cart.Total);
    }

    [Fact]
    public void Fixed_discount_cannot_make_order_negative()
    {
        var cart = new Cart();
        cart.Add(new Product("p1", "Trà", 20_000m, "Đồ uống"));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            DiscountCalculator.ManualFixed(cart, 30_000m, "Sai giá", User("u1", PosPermission.DiscountApply)));
        Assert.Contains("vượt quá", ex.Message);
    }

    [Fact]
    public void Unauthorized_user_cannot_apply_manual_discount()
    {
        var cart = new Cart();
        cart.Add(new Product("p1", "Trà", 20_000m, "Đồ uống"));

        Assert.Throws<UnauthorizedAccessException>(() =>
            DiscountCalculator.ManualPercentage(cart, 10m, "Khuyến mãi", User("u1", PosPermission.SalesAccess)));
    }

    [Fact]
    public void Allocation_uses_largest_remainder_deterministically()
    {
        var cart = new Cart();
        cart.Add(new Product("a", "A", 10_000m, "Đồ uống"));
        cart.Add(new Product("b", "B", 20_000m, "Đồ uống"));

        var adjustment = DiscountCalculator.ManualFixed(cart, 10_001m, "Test", User("u1", PosPermission.DiscountApply));

        Assert.Equal(10_001m, adjustment.Allocations.Sum(x => x.Amount));
        Assert.Equal([3_334m, 6_667m], adjustment.Allocations.Select(x => x.Amount).ToArray());
    }

    [Fact]
    public async Task Coupon_service_validates_normalized_code_and_reserves_without_consuming()
    {
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var coupon = new Coupon("cp1", "Cafe-10", "Coupon 10%", PriceAdjustmentKind.Percentage, 10m,
            now.AddDays(-1), now.AddDays(1), MinimumSpend: 50_000m, UsageLimit: 1);
        var store = new InMemoryCouponStore([coupon]);
        var service = new CouponService(store);
        var cart = new Cart();
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));

        var validated = await service.ValidateAsync(cart, " cafe 10 ", now);
        var reservation = await service.ReserveAsync(validated.Coupon, "ORD-1", "pay-1", null,
            User("cashier", PosPermission.SalesAccess), "shift", "reserve-1", now);

        Assert.Equal(10_000m, validated.Adjustment.Amount);
        Assert.Equal(CouponReservationStatus.Reserved, reservation.Status);
        Assert.Empty(store.Consumptions);
    }

    [Fact]
    public async Task Coupon_reservation_blocks_final_usage_until_release_or_consume()
    {
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var coupon = new Coupon("cp1", "ONLYONE", "Một lượt", PriceAdjustmentKind.FixedAmount, 10_000m,
            now.AddDays(-1), now.AddDays(1), UsageLimit: 1);
        var store = new InMemoryCouponStore([coupon]);

        var first = await store.ReserveAsync(coupon, "ORD-1", "pay-1", null, "cashier", "shift", "reserve-1", now, TimeSpan.FromMinutes(15));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReserveAsync(coupon, "ORD-2", "pay-2", null, "cashier", "shift", "reserve-2", now, TimeSpan.FromMinutes(15)));

        var released = await store.ReleaseAsync(first.Id, now.AddMinutes(1));
        var second = await store.ReserveAsync(coupon, "ORD-2", "pay-2", null, "cashier", "shift", "reserve-2", now.AddMinutes(2), TimeSpan.FromMinutes(15));
        var consumed = await store.ConsumeAsync(second.Id, "ORD-2", "consume-2", now.AddMinutes(3));
        var repeated = await store.ConsumeAsync(second.Id, "ORD-2", "consume-2", now.AddMinutes(4));

        Assert.Equal(CouponReservationStatus.Released, released.Status);
        Assert.Equal("ORD-2", consumed.OrderCode);
        Assert.Same(consumed, repeated);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReserveAsync(coupon, "ORD-3", "pay-3", null, "cashier", "shift", "reserve-3", now.AddMinutes(5), TimeSpan.FromMinutes(15)));
    }

    [Fact]
    public async Task Expired_coupon_reservation_cannot_be_consumed()
    {
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var coupon = new Coupon("cp1", "EXP", "Hết hạn reserve", PriceAdjustmentKind.FixedAmount, 10_000m,
            now.AddDays(-1), now.AddDays(1), UsageLimit: 1);
        var store = new InMemoryCouponStore([coupon]);
        var reservation = await store.ReserveAsync(coupon, "ORD-1", "pay-1", null, "cashier", "shift", "reserve-1", now, TimeSpan.FromMinutes(1));

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ConsumeAsync(reservation.Id, "ORD-1", "consume-1", now.AddMinutes(2)));
        var released = await store.ReleaseAsync(reservation.Id, now.AddMinutes(2));

        Assert.Equal(CouponReservationStatus.Expired, released.Status);
    }

    [Fact]
    public async Task Customer_lookup_requires_permission_and_masks_phone()
    {
        var store = new InMemoryCustomerStore([
            new Customer("c1", CustomerPrivacy.NormalizePhone("0912345678"), "An Nguyễn", "Gold")
        ]);
        var ledger = new LoyaltyLedger([
            new LoyaltyLedgerEntry("e1", "c1", "ORD-OLD", LoyaltyLedgerEntryType.Earn, 120, 0m, "earn-old", "system", "shift", "Seed", DateTimeOffset.Now)
        ]);
        var service = new CustomerLookupService(store, ledger);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SearchAsync("567", User("cashier", PosPermission.SalesAccess)));
        var result = Assert.Single(await service.SearchAsync("567", User("cashier", PosPermission.CustomersLookup)));

        Assert.Equal("An Nguyễn", result.Snapshot.DisplayName);
        Assert.Equal("***678", result.Snapshot.MaskedPhone);
        Assert.Equal("Gold", result.Snapshot.TierName);
        Assert.Equal(120, result.AvailablePoints);
    }

    [Fact]
    public async Task Customer_lookup_rejects_empty_or_too_short_queries()
    {
        var service = new CustomerLookupService(new InMemoryCustomerStore(), new LoyaltyLedger());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SearchAsync("", User("cashier", PosPermission.CustomersLookup)));

        Assert.Contains("ít nhất 3", ex.Message);
    }

    [Fact]
    public void Loyalty_redemption_reserve_commit_and_release_are_idempotent()
    {
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var actor = User("cashier", PosPermission.LoyaltyRedeem);
        var policy = new LoyaltyPolicy(EarnPointPerVnd: 0.01m, RedemptionVndPerPoint: 1_000m, MinimumRedemptionPoints: 10, RedemptionStepPoints: 5, MaximumRedemptionPoints: 100);
        var ledger = new LoyaltyLedger([
            new LoyaltyLedgerEntry("seed", "c1", "ORD-OLD", LoyaltyLedgerEntryType.Earn, 50, 0m, "seed", "system", "shift", "Seed", now)
        ]);

        var reservation = ledger.ReserveRedemption("c1", "ORD-1", 20, policy, actor, "shift", "reserve-1", now);
        var repeatedReservation = ledger.ReserveRedemption("c1", "ORD-1", 20, policy, actor, "shift", "reserve-1", now.AddSeconds(1));
        var commit = ledger.CommitRedemption(reservation, "redeem-1", now.AddSeconds(2));
        var repeatedCommit = ledger.CommitRedemption(reservation, "redeem-1", now.AddSeconds(3));

        Assert.Same(reservation, repeatedReservation);
        Assert.Same(commit, repeatedCommit);
        Assert.Equal(30, ledger.AvailablePoints("c1"));
    }

    [Fact]
    public void Loyalty_reservation_can_be_released_before_payment()
    {
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var actor = User("cashier", PosPermission.LoyaltyRedeem);
        var policy = new LoyaltyPolicy(RedemptionVndPerPoint: 1_000m, MinimumRedemptionPoints: 10, RedemptionStepPoints: 5);
        var ledger = new LoyaltyLedger([
            new LoyaltyLedgerEntry("seed", "c1", "ORD-OLD", LoyaltyLedgerEntryType.Earn, 50, 0m, "seed", "system", "shift", "Seed", now)
        ]);

        var reservation = ledger.ReserveRedemption("c1", "ORD-1", 20, policy, actor, "shift", "reserve-1", now);
        var release = ledger.ReleaseRedemption(reservation, "release-1", now.AddSeconds(1));

        Assert.Equal(20, release.Points);
        Assert.Equal(50, ledger.AvailablePoints("c1"));
    }

    [Fact]
    public void Loyalty_reservation_rejects_overspend_and_bad_steps()
    {
        var now = DateTimeOffset.Now;
        var actor = User("cashier", PosPermission.LoyaltyRedeem);
        var policy = new LoyaltyPolicy(RedemptionVndPerPoint: 1_000m, MinimumRedemptionPoints: 10, RedemptionStepPoints: 5);
        var ledger = new LoyaltyLedger([
            new LoyaltyLedgerEntry("seed", "c1", "ORD-OLD", LoyaltyLedgerEntryType.Earn, 20, 0m, "seed", "system", "shift", "Seed", now)
        ]);

        Assert.Throws<ArgumentOutOfRangeException>(() => ledger.ReserveRedemption("c1", "ORD-1", 12, policy, actor, "shift", "bad-step", now));
        Assert.Throws<InvalidOperationException>(() => ledger.ReserveRedemption("c1", "ORD-1", 25, policy, actor, "shift", "overspend", now));
    }

    [Fact]
    public void Paid_order_snapshots_discounts()
    {
        var cart = new Cart();
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        var cashier = User("cashier", PosPermission.DiscountApply, PosPermission.SalesCheckout);
        cart.ApplyAdjustment(DiscountCalculator.ManualFixed(cart, 5_000m, "VIP", cashier));

        var order = Order.From(cart, "ORD-1", DateTimeOffset.Now, PaymentMethod.Cash, cart.Total, cashier: cashier);

        Assert.Equal(5_000m, order.DiscountTotal);
        Assert.Single(order.Adjustments);
        Assert.Equal(cart.Total, order.Total);
    }

    private static UserAccount User(string id, params PosPermission[] permissions) => new(
        id, id, id.ToUpperInvariant(), "Người dùng", "role", "Vai trò", true, "hash",
        permissions.ToHashSet(), true, DateTimeOffset.Now, DateTimeOffset.Now);
}
