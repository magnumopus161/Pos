using Pos.Core;
using Pos.Data;

namespace Pos.App.Tests;

/// <summary>
/// The Server re-prices a Client-saved bill: the Client sends a discount INTENT (kind, value, reason) and never an
/// amount, and the Server computes the money with its own calculator and the actor's real permissions.
/// </summary>
public sealed class LanDraftBillDiscountTests
{
    private static async Task<(string Path, SqliteOpenBillStore Bills)> Fixture(bool canDiscount = true)
    {
        var path = Path.Combine(Path.GetTempPath(), $"draft-discount-{Guid.NewGuid():N}.db");
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
        await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
        var users = new SqliteUserStore(path);
        var hasher = new Pbkdf2PasswordHasher();
        var now = DateTimeOffset.UtcNow;
        var claims = PermissionClaimCatalog.EveryPermission;
        Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin",
            UserRole.Administrator, hasher.Hash("password"), claims, true, now, now)));
        if (!canDiscount)
        {
            var role = new RoleRecord("cashier", "Cashier", "CASHIER", "test", true,
                new HashSet<PosPermission> { PosPermission.SalesAccess }, now, now);
            Assert.True((await ((IRoleStore)users).SaveManagedAsync(role, "admin", claims, confirmAccessReduction: true)).Success);
            Assert.True((await users.SaveManagedAsync(new UserAccount("limited", "limited", "LIMITED", "Limited",
                role.Id, role.Name, true, hasher.Hash("password"), role.Claims, true, now, now), "admin", claims)).Success);
        }
        return (path, new SqliteOpenBillStore(path));
    }

    private static LanSaveDraftBillCommand Command(params LanDraftDiscount[] discounts) =>
        new(Guid.NewGuid(), [new("tea", 2, [], "")], Discounts: discounts.Length == 0 ? null : discounts);

    [Fact]
    public async Task Server_recomputes_coupon_and_obeys_non_combinable_promotion_stacking()
    {
        var (path, bills) = await Fixture();
        try
        {
            var now = DateTimeOffset.UtcNow;
            await new SqlitePromotionStore(path).SaveAsync(new PromotionRule("promo", "Khai trương",
                PriceAdjustmentKind.Percentage, 10m, now.AddDays(-1), now.AddDays(1), IsActive: true));
            await new SqliteCouponStore(path).SaveAsync(new Coupon("coupon", "SAVE20", "Coupon 20%",
                PriceAdjustmentKind.Percentage, 20m, now.AddDays(-1), now.AddDays(1), IsActive: true, Combinable: false));

            var result = await bills.SaveDraftBillAsync(new LanSaveDraftBillCommand(Guid.NewGuid(),
                [new("tea", 2, [], "")], CouponId: "coupon"), "admin", "shift");

            Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
            Assert.Equal(34_560m, result.Total);
            var saved = (await bills.FindAsync(result.BillId!))!.RestoreCart();
            var coupon = Assert.Single(saved.Adjustments);
            Assert.Equal(PriceAdjustmentSource.Coupon, coupon.Source);
            Assert.Equal("coupon", coupon.RuleId);
            Assert.DoesNotContain(saved.Adjustments, item => item.Source == PriceAdjustmentSource.Promotion);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Server_recomputes_automatic_promotions_from_current_rules()
    {
        var (path, bills) = await Fixture();
        try
        {
            var now = DateTimeOffset.UtcNow;
            await new SqlitePromotionStore(path).SaveAsync(new PromotionRule("promo", "Khai trương",
                PriceAdjustmentKind.Percentage, 10m, now.AddDays(-1), now.AddDays(1), IsActive: true));

            var result = await bills.SaveDraftBillAsync(Command(), "admin", "shift");

            Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
            Assert.Equal(38_880m, result.Total);
            var adjustment = Assert.Single((await bills.FindAsync(result.BillId!))!.RestoreCart().Adjustments);
            Assert.Equal(PriceAdjustmentSource.Promotion, adjustment.Source);
            Assert.Equal("promo", adjustment.RuleId);
            Assert.Equal(4_000m, adjustment.Amount);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Server_recomputes_loyalty_redemption_from_customer_policy_and_reserved_ledger()
    {
        var (path, bills) = await Fixture();
        try
        {
            const string customerId = "member-1";
            var orderCode = await new SqliteOrderStore(path).NextCodeAsync();
            var now = DateTimeOffset.UtcNow;
            var policy = new LoyaltyPolicy(RedemptionVndPerPoint: 1_000m);
            await new SqliteCustomerStore(path).SaveAsync(new Customer(customerId, "0912345678", "Member", "Silver"));
            await new SqliteSettingsStore(path).SetLoyaltyPolicyAsync(policy);
            var actor = (await ((IUserStore)new SqliteUserStore(path)).FindByIdAsync("admin"))!;
            var ledger = new SqliteLoyaltyLedger(path);
            await ledger.AdjustAsync(customerId, 100, "Seed balance", actor, "shift", "seed-balance", now);
            await ledger.ReserveRedemptionAsync(customerId, orderCode, 5, policy, actor, "shift", "reserve-1", now);

            var result = await bills.SaveDraftBillAsync(new LanSaveDraftBillCommand(Guid.NewGuid(),
                [new("tea", 2, [], "")], RequestedOrderCode: orderCode, CustomerId: customerId, LoyaltyPoints: 5), "admin", "shift");

            Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
            Assert.Equal(orderCode, result.OrderCode);
            Assert.Equal(37_800m, result.Total);
            var saved = (await bills.FindAsync(result.BillId!))!.RestoreCart();
            Assert.Equal(customerId, saved.CustomerSnapshot?.Id);
            var adjustment = Assert.Single(saved.Adjustments);
            Assert.Equal(PriceAdjustmentSource.Loyalty, adjustment.Source);
            Assert.Equal(5m, adjustment.RequestedValue);
            Assert.Equal(5_000m, adjustment.Amount);
            Assert.Equal("admin", adjustment.ActorId);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Requested_order_code_must_match_the_server_current_issuer()
    {
        var (path, bills) = await Fixture();
        try
        {
            var issued = await new SqliteOrderStore(path).NextCodeAsync();
            var applied = await bills.SaveDraftBillAsync(new LanSaveDraftBillCommand(Guid.NewGuid(),
                [new("tea", 2, [], "")], RequestedOrderCode: issued), "admin", "shift");
            Assert.Equal(LanDraftBillOutcome.Applied, applied.Outcome);
            Assert.Equal(issued, applied.OrderCode);

            var forged = await bills.SaveDraftBillAsync(new LanSaveDraftBillCommand(Guid.NewGuid(),
                [new("tea", 2, [], "")], RequestedOrderCode: issued + "-FORGED"), "admin", "shift");
            Assert.Equal(LanDraftBillOutcome.Invalid, forged.Outcome);
            Assert.Single(await bills.ActiveAsync());
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Server_rejects_loyalty_intent_without_matching_live_reservation()
    {
        var (path, bills) = await Fixture();
        try
        {
            const string customerId = "member-1";
            await new SqliteCustomerStore(path).SaveAsync(new Customer(customerId, "0912345678", "Member", "Silver"));
            await new SqliteSettingsStore(path).SetLoyaltyPolicyAsync(new LoyaltyPolicy());

            var result = await bills.SaveDraftBillAsync(new LanSaveDraftBillCommand(Guid.NewGuid(),
                [new("tea", 2, [], "")], RequestedOrderCode: "LOYALTY-ORDER-2", CustomerId: customerId, LoyaltyPoints: 5), "admin", "shift");

            Assert.Equal(LanDraftBillOutcome.Invalid, result.Outcome);
            Assert.Empty(await bills.ActiveAsync());
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Server_computes_a_manual_percentage_discount_from_the_intent_alone()
    {
        var (path, bills) = await Fixture();
        try
        {
            var result = await bills.SaveDraftBillAsync(Command(
                new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, "Khuyến mãi khai trương")), "admin", "shift");

            Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
            // 2 x 20.000 = 40.000, the Server takes 10% (4.000), then 8% VAT on the net: 38.880.
            Assert.Equal(38_880m, result.Total);
            var saved = (await bills.FindAsync(result.BillId!))!;
            var adjustment = Assert.Single(saved.RestoreCart().Adjustments);
            Assert.Equal(PriceAdjustmentSource.Manual, adjustment.Source);
            Assert.Equal(PriceAdjustmentKind.Percentage, adjustment.Kind);
            Assert.Equal(10m, adjustment.RequestedValue); // the intent, echoed back
            Assert.Equal(4_000m, adjustment.Amount);      // the money, computed by the Server
            Assert.Equal("admin", adjustment.ActorId);
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Server_computes_a_manual_fixed_discount_and_refuses_one_that_exceeds_the_bill()
    {
        var (path, bills) = await Fixture();
        try
        {
            var fixedDiscount = await bills.SaveDraftBillAsync(Command(
                new LanDraftDiscount(LanDraftDiscountKind.ManualFixed, 5_000m, "Bớt giá")), "admin", "shift");
            Assert.Equal(LanDraftBillOutcome.Applied, fixedDiscount.Outcome);
            Assert.Equal(37_800m, fixedDiscount.Total); // 40.000 - 5.000 = 35.000, + 8% VAT

            // The calculator and the cart refuse an amount the bill cannot carry; nothing is written.
            Assert.Equal(LanDraftBillOutcome.Invalid, (await bills.SaveDraftBillAsync(Command(
                new LanDraftDiscount(LanDraftDiscountKind.ManualFixed, 100_000m, "Quá lớn")), "admin", "shift")).Outcome);
            Assert.Single(await bills.ActiveAsync());
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task A_discount_without_the_permission_is_refused_and_nothing_is_written()
    {
        var (path, bills) = await Fixture(canDiscount: false);
        try
        {
            Assert.Equal(LanDraftBillOutcome.Invalid, (await bills.SaveDraftBillAsync(Command(
                new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, "Không có quyền")), "limited", "shift")).Outcome);
            // An unknown actor fails closed too, before any money is computed.
            Assert.Equal(LanDraftBillOutcome.Invalid, (await bills.SaveDraftBillAsync(Command(
                new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, "Không có tài khoản")), "no-such-actor", "shift")).Outcome);
            Assert.Empty(await bills.ActiveAsync());
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public void The_intent_is_bounded_before_it_reaches_storage()
    {
        static bool Valid(params LanDraftDiscount[] discounts) =>
            LanDraftBillValidation.IsValid(
                new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 1, [], "")], Discounts: discounts));

        Assert.True(Valid(new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 100m, "Tối đa")));
        Assert.True(Valid(new LanDraftDiscount(LanDraftDiscountKind.ManualFixed, 1_000m, "Bớt giá")));
        Assert.False(Valid(new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 0m, "Không")));
        Assert.False(Valid(new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 100.5m, "Quá cao")));
        Assert.False(Valid(new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, "ab")));
        Assert.False(Valid(new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, " có khoảng trắng ")));
        Assert.False(Valid(new LanDraftDiscount(LanDraftDiscountKind.ManualFixed, 1_500.5m, "Không tròn đồng")));
        Assert.False(Valid(new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, "a\nb")));
        Assert.False(Valid(new LanDraftDiscount(LanDraftDiscountKind.ManualPercentage, 10m, "một"),
            new LanDraftDiscount(LanDraftDiscountKind.ManualFixed, 1_000m, "hai"), new LanDraftDiscount(LanDraftDiscountKind.ManualFixed, 2_000m, "ba")));
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
    }
}
