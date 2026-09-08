using Pos.Core;
using Pos.Data;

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
    public async Task Coupon_rejects_silent_replacement_and_non_combinable_promotion_stacking()
    {
        var now = DateTimeOffset.Now;
        var first = new Coupon("first", "FIRST10", "First", PriceAdjustmentKind.Percentage, 10m, now.AddHours(-1), now.AddHours(1));
        var second = new Coupon("second", "SECOND10", "Second", PriceAdjustmentKind.Percentage, 10m, now.AddHours(-1), now.AddHours(1));
        var service = new CouponService(new InMemoryCouponStore([first, second]));
        var cart = CartWithLine(100_000m);
        cart.ApplyAdjustment((await service.ValidateAsync(cart, first.Code, now)).Adjustment);

        var replacement = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ValidateAsync(cart, second.Code, now));
        Assert.Contains("đã có coupon", replacement.Message);
        cart.RemoveAdjustments(PriceAdjustmentSource.Coupon);
        cart.ApplyAdjustment(new PriceAdjustment("promotion", PriceAdjustmentSource.Promotion, PriceAdjustmentKind.FixedAmount,
            "Promotion", 5_000m, 5_000m, RuleId: "promotion"));
        var stacking = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ValidateAsync(cart, first.Code, now));
        Assert.Contains("không cho cộng dồn", stacking.Message);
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
    public async Task Customer_lookup_preserves_names_containing_digits()
    {
        var store = new InMemoryCustomerStore([
            new Customer("c1", "0912345678", "Khách E2E 50106", "Gold")
        ]);
        var service = new CustomerLookupService(store, new LoyaltyLedger());
        var actor = User("cashier", PosPermission.CustomersLookup);

        var result = Assert.Single(await service.SearchAsync("Khách E2E 50106", actor));
        Assert.Equal("Khách E2E 50106", result.Snapshot.DisplayName);
        Assert.Single(await service.SearchAsync("0912 345 678", actor));
    }

    [Fact]
    public async Task Customer_lookup_rejects_empty_or_too_short_queries()
    {
        var service = new CustomerLookupService(new InMemoryCustomerStore(), new LoyaltyLedger());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.SearchAsync("", User("cashier", PosPermission.CustomersLookup)));

        Assert.Contains("ít nhất", ex.Message);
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
    public void Loyalty_over_policy_requires_a_different_manager_approval()
    {
        var now = DateTimeOffset.Now;
        var actor = User("cashier", PosPermission.LoyaltyRedeem);
        var manager = User("manager", PosPermission.DiscountOverrideLimit);
        var policy = new LoyaltyPolicy(RedemptionVndPerPoint: 1_000m, MaximumRedemptionPoints: 10);
        var ledger = new LoyaltyLedger([
            new LoyaltyLedgerEntry("seed", "c1", "OLD", LoyaltyLedgerEntryType.Earn, 100, 0m, "seed", "system", "shift", "Seed", now)
        ]);

        Assert.Throws<ArgumentOutOfRangeException>(() => ledger.ReserveRedemption("c1", "ORD", 20, policy, actor, "shift", "no-approval", now));
        Assert.Throws<ArgumentOutOfRangeException>(() => ledger.ReserveRedemption("c1", "ORD", 20, policy, actor, "shift", "self-approval", now,
            User("cashier", PosPermission.LoyaltyRedeem, PosPermission.DiscountOverrideLimit)));
        var approved = ledger.ReserveRedemption("c1", "ORD", 20, policy, actor, "shift", "approved", now, manager);

        Assert.Equal(-20, approved.Points);
    }

    [Fact]
    public async Task Manager_approval_requires_valid_credentials_and_override_permission()
    {
        var users = new ApprovalUsers([
            User("manager", PosPermission.DiscountOverrideLimit) with { Username = "manager", NormalizedUsername = "MANAGER", PasswordHash = "hash:secret-pass" },
            User("cashier", PosPermission.SalesAccess) with { Username = "cashier", NormalizedUsername = "CASHIER", PasswordHash = "hash:secret-pass" }
        ]);
        var service = new ManagerApprovalService(users, new ApprovalHasher());

        var approver = await service.ApproveAsync("manager", "secret-pass", PosPermission.DiscountOverrideLimit);

        Assert.Equal("manager", approver.Id);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ApproveAsync("manager", "wrong-pass", PosPermission.DiscountOverrideLimit));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ApproveAsync("cashier", "secret-pass", PosPermission.DiscountOverrideLimit));
    }

    [Fact]
    public async Task Promotion_evaluation_applies_highest_non_combinable_rule_per_group()
    {
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var cart = CartWithLine(100_000m);
        var service = new PromotionEvaluationService(new InMemoryPromotionStore([
            new PromotionRule("low", "Giảm thấp", PriceAdjustmentKind.Percentage, 5m, now.AddHours(-1), now.AddHours(1), MinimumSpend: 50_000m, Priority: 99),
            new PromotionRule("high", "Giảm cao", PriceAdjustmentKind.Percentage, 10m, now.AddHours(-1), now.AddHours(1), MinimumSpend: 50_000m, Priority: 1),
            new PromotionRule("other", "Giảm thêm", PriceAdjustmentKind.FixedAmount, 5_000m, now.AddHours(-1), now.AddHours(1), MinimumSpend: 50_000m, StackingGroup: "extra", Priority: 1)
        ]));

        var adjustments = await service.EvaluateAsync(cart, User("cashier", PosPermission.SalesAccess), now);

        Assert.Equal(["Giảm cao", "Giảm thêm"], adjustments.Select(adjustment => adjustment.Label));
        Assert.Equal(15_000m, adjustments.Sum(adjustment => adjustment.Amount));
        Assert.All(adjustments, adjustment => Assert.Equal(PriceAdjustmentSource.Promotion, adjustment.Source));
    }

    [Fact]
    public async Task Promotion_evaluation_requires_sales_access_and_respects_window()
    {
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var service = new PromotionEvaluationService(new InMemoryPromotionStore([
            new PromotionRule("expired", "Hết hạn", PriceAdjustmentKind.Percentage, 50m, now.AddDays(-2), now.AddDays(-1), Priority: 99),
            new PromotionRule("active", "Đang chạy", PriceAdjustmentKind.Percentage, 10m, now.AddHours(-1), now.AddHours(1), MinimumSpend: 999_999m)
        ]));

        var result = await service.ExplainAsync(CartWithLine(100_000m), User("cashier", PosPermission.SalesAccess), now);

        Assert.Empty(result.Applied);
        Assert.Contains(result.Notes, note => note.RuleId == "expired" && note.Reason.Contains("hết"));
        Assert.Contains(result.Notes, note => note.RuleId == "active" && note.Reason.Contains("Cần thêm"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.EvaluateAsync(CartWithLine(100_000m), User("cashier"), now));
    }

    [Fact]
    public async Task Sqlite_promotion_store_persists_active_versioned_rules()
    {
        var path = TempDatabasePath("pos-promotions");
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var store = new SqlitePromotionStore(path);
        await store.SaveAsync(new PromotionRule("p1", "Happy hour", PriceAdjustmentKind.Percentage, 15m,
            now.AddHours(-1), now.AddHours(1), MinimumSpend: 50_000m, StackingGroup: "hour", Priority: 2, Version: 3));
        await store.SaveAsync(new PromotionRule("p2", "Tạm dừng", PriceAdjustmentKind.Percentage, 50m,
            now.AddHours(-1), now.AddHours(1), IsActive: false));

        var rule = Assert.Single(await new SqlitePromotionStore(path).ActiveAsync(now));

        Assert.Equal("Happy hour", rule.Label);
        Assert.Equal(3, rule.Version);
        Assert.Equal("hour", rule.StackingGroup);
    }

    [Fact]
    public async Task Sqlite_discount_audit_store_appends_and_queries_by_quote_or_order()
    {
        var path = TempDatabasePath("pos-discount-audit");
        var store = new SqliteDiscountAuditStore(path);
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        await store.AppendAsync(new DiscountAuditEvent("a1", "CouponReserve", "quote-1", "cashier", "role", "shift", now,
            "Khách đọc mã", "ORD-1", Source: PriceAdjustmentSource.Coupon, RuleId: "cp1", RuleVersion: 2,
            BeforeAmount: 0m, AfterAmount: 10_000m, SafeReference: "CAF***"));
        await store.AppendAsync(new DiscountAuditEvent("a2", "AttachCustomer", "quote-2", "cashier", "role", "shift", now.AddMinutes(1),
            "Tra cứu thành viên"));

        var byQuote = Assert.Single(await new SqliteDiscountAuditStore(path).ByQuoteAsync("quote-1"));
        var byOrder = Assert.Single(await store.ByOrderAsync("ORD-1"));

        Assert.Equal("CouponReserve", byQuote.Action);
        Assert.Equal(PriceAdjustmentSource.Coupon, byOrder.Source);
        Assert.Equal("CAF***", byOrder.SafeReference);
        await store.AppendAsync(byOrder); // stable audit IDs make lifecycle retries idempotent
        Assert.Single(await store.ByOrderAsync("ORD-1"));
    }

    [Fact]
    public async Task Sqlite_customer_store_persists_normalized_unique_masked_lookup()
    {
        var path = TempDatabasePath("pos-customers");
        var store = new SqliteCustomerStore(path);
        await store.SaveAsync(new Customer("c1", "84912345678", "An Nguyễn", "Gold"));
        var reopened = new SqliteCustomerStore(path);

        var result = Assert.Single(await reopened.SearchByPhoneAsync("567"));

        Assert.Equal("0912345678", result.NormalizedPhone);
        Assert.Equal("***678", result.ToSnapshot().MaskedPhone);
        await Assert.ThrowsAsync<InvalidOperationException>(() => reopened.SaveAsync(new Customer("c2", "0912345678", "Trùng", "Silver")));
    }

    [Fact]
    public async Task Sqlite_customer_store_supports_crud_name_search_profile_fields_and_archive()
    {
        var path = TempDatabasePath("pos-customers-crud");
        var store = new SqliteCustomerStore(path);
        var birthday = new DateOnly(1995, 4, 12);
        await store.SaveAsync(new Customer("c1", "0912345678", "An Nguyễn", "Gold", Email: "an@example.test", Birthday: birthday, Note: "Ít đường"));

        var byName = Assert.Single(await store.SearchAsync("Nguyễn"));
        Assert.Equal("an@example.test", byName.Email);
        Assert.Equal("a***@example.test", CustomerPrivacy.MaskEmail(byName.Email));
        Assert.Equal(birthday, byName.Birthday);
        Assert.Equal("Ít đường", byName.Note);

        await store.SaveAsync(byName with { DisplayName = "An Trần", Note = "Không đá" });
        var saved = await store.FindByIdAsync("c1");
        Assert.Equal("An Trần", saved!.DisplayName);
        Assert.Equal("Không đá", saved.Note);

        await store.ArchiveAsync("c1");
        Assert.Empty(await store.SearchAsync("Trần"));
        Assert.Equal(CustomerStatus.Inactive, (await store.FindByIdAsync("c1"))!.Status);
    }

    [Fact]
    public async Task Sqlite_coupon_store_persists_reservations_consumptions_and_idempotency()
    {
        var path = TempDatabasePath("pos-coupons");
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var coupon = new Coupon("cp1", "Cafe-10", "Coupon 10%", PriceAdjustmentKind.Percentage, 10m,
            now.AddDays(-1), now.AddDays(1), UsageLimit: 1);
        var store = new SqliteCouponStore(path);
        await store.SaveAsync(coupon);

        var found = await new SqliteCouponStore(path).FindActiveByCodeAsync(Coupon.NormalizeCode("cafe10"));
        var reservation = await store.ReserveAsync(found!, "ORD-1", "pay-1", "c1", "cashier", "shift", "reserve-1", now, TimeSpan.FromMinutes(15));
        var repeatedReservation = await new SqliteCouponStore(path).ReserveAsync(found!, "ORD-1", "pay-1", "c1", "cashier", "shift", "reserve-1", now.AddSeconds(1), TimeSpan.FromMinutes(15));
        var consumption = await new SqliteCouponStore(path).ConsumeAsync(reservation.Id, "ORD-1", "consume-1", now.AddMinutes(1));
        var repeatedConsumption = await store.ConsumeAsync(reservation.Id, "ORD-1", "consume-1", now.AddMinutes(2));

        Assert.NotNull(found);
        Assert.Equal(reservation.Id, repeatedReservation.Id);
        Assert.Equal(consumption.Id, repeatedConsumption.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReserveAsync(found!, "ORD-2", "pay-2", null, "cashier", "shift", "reserve-2", now.AddMinutes(3), TimeSpan.FromMinutes(15)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReserveAsync(coupon with { Id = "missing" }, "ORD-3", "pay-3", null, "cashier", "shift", "reserve-3", now, TimeSpan.FromMinutes(15)));
    }

    [Fact]
    public async Task Released_coupon_can_be_reserved_again_for_same_payment_intent()
    {
        var path = TempDatabasePath("pos-coupon-rereserve");
        var now = DateTimeOffset.Now;
        var coupon = new Coupon("coupon", "RETRY10", "Retry", PriceAdjustmentKind.Percentage, 10m,
            now.AddHours(-1), now.AddHours(1));
        var store = new SqliteCouponStore(path);
        await store.SaveAsync(coupon);
        var first = await store.ReserveAsync(coupon, "ORD", "PAY", null, "cashier", "shift", "intent", now, TimeSpan.FromMinutes(15));
        await store.ReleaseAsync(first.Id, now.AddMinutes(1));

        var second = await new SqliteCouponStore(path).ReserveAsync(coupon, "ORD", "PAY", null, "cashier", "shift", "intent", now.AddMinutes(2), TimeSpan.FromMinutes(15));

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(CouponReservationStatus.Reserved, second.Status);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sqlite_loyalty_reservation_has_only_one_terminal_outcome(bool release)
    {
        var path = TempDatabasePath("pos-loyalty-terminal");
        var now = DateTimeOffset.Now;
        var ledger = new SqliteLoyaltyLedger(path);
        var policy = new LoyaltyPolicy();
        await ledger.EarnAsync("c1", "OLD", 10_000m, policy, "cashier", "shift", "earn", now);
        var reservation = await ledger.ReserveRedemptionAsync("c1", "ORD", 10, policy,
            User("cashier", PosPermission.LoyaltyRedeem), "shift", "reserve", now);
        var first = release
            ? await ledger.ReleaseRedemptionAsync(reservation, "first", now)
            : await ledger.CommitRedemptionAsync(reservation, "first", now);
        var reopened = new SqliteLoyaltyLedger(path);
        var retry = release
            ? await reopened.ReleaseRedemptionAsync(reservation, "different-request", now)
            : await reopened.CommitRedemptionAsync(reservation, "different-request", now);
        Assert.Equal(first.Id, retry.Id);
        Assert.Equal(release ? 100 : 90, await reopened.AvailablePointsAsync("c1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => release
            ? reopened.CommitRedemptionAsync(reservation, "opposite", now)
            : reopened.ReleaseRedemptionAsync(reservation, "opposite", now));
    }

    [Fact]
    public async Task Sqlite_loyalty_ledger_persists_balance_and_rejects_double_spend()
    {
        var path = TempDatabasePath("pos-loyalty");
        var now = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var actor = User("cashier", PosPermission.LoyaltyRedeem);
        var policy = new LoyaltyPolicy(EarnPointPerVnd: 0.01m, RedemptionVndPerPoint: 1_000m, MinimumRedemptionPoints: 10, RedemptionStepPoints: 5);
        var ledger = new SqliteLoyaltyLedger(path);

        var earn = await ledger.EarnAsync("c1", "ORD-OLD", 5_000m, policy, "system", "shift", "earn-1", now);
        var repeatedEarn = await new SqliteLoyaltyLedger(path).EarnAsync("c1", "ORD-OLD", 5_000m, policy, "system", "shift", "earn-1", now.AddSeconds(1));
        var reservation = await ledger.ReserveRedemptionAsync("c1", "ORD-1", 20, policy, actor, "shift", "reserve-1", now.AddMinutes(1));
        await ledger.CommitRedemptionAsync(reservation, "redeem-1", now.AddMinutes(2));
        var secondReservation = await new SqliteLoyaltyLedger(path).ReserveRedemptionAsync("c1", "ORD-2", 30, policy, actor, "shift", "reserve-2", now.AddMinutes(3));

        Assert.Equal(earn.Id, repeatedEarn.Id);
        Assert.Equal(0, await new SqliteLoyaltyLedger(path).AvailablePointsAsync("c1"));
        Assert.Equal(-30, secondReservation.Points);
        Assert.Equal(0, await ledger.TotalAvailablePointsAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => ledger.ReserveRedemptionAsync("c1", "ORD-3", 10, policy, actor, "shift", "overspend", now.AddMinutes(4)));
    }

    [Fact]
    public async Task Loyalty_adjustment_and_order_reversal_are_authorized_idempotent_and_balance_safe()
    {
        var path = TempDatabasePath("pos-loyalty-reversal");
        var now = DateTimeOffset.Now;
        var ledger = new SqliteLoyaltyLedger(path);
        var manager = User("manager", PosPermission.PromotionsManage);
        var cashier = User("cashier", PosPermission.LoyaltyRedeem);
        await ledger.AddEntryAsync(new LoyaltyLedgerEntry("earn", "c1", "ORD-1", LoyaltyLedgerEntryType.Earn, 100, 0m, "earn", "system", "shift", "earn", now));
        await ledger.AddEntryAsync(new LoyaltyLedgerEntry("reserve", "c1", "ORD-1", LoyaltyLedgerEntryType.Reserve, -20, 20_000m, "reserve", "cashier", "shift", "reserve", now));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ledger.AdjustAsync("c1", 10, "bù điểm", cashier, "shift", "adjust-denied", now));
        var adjustment = await ledger.AdjustAsync("c1", 10, "bù điểm", manager, "shift", "adjust", now);
        var reversal = await ledger.ReverseOrderAsync("c1", "ORD-1", "Hoàn tiền", manager, "shift", "reverse-order", now.AddMinutes(1));
        var repeated = await new SqliteLoyaltyLedger(path).ReverseOrderAsync("c1", "ORD-1", "Hoàn tiền", manager, "shift", "reverse-order", now.AddMinutes(2));

        Assert.Equal(LoyaltyLedgerEntryType.Adjust, adjustment.Type);
        Assert.Equal(-100, reversal.Points);
        Assert.Equal(reversal.Id, repeated.Id);
        var reversalEntries = (await ledger.EntriesAsync("c1")).Where(entry => entry.Type == LoyaltyLedgerEntryType.Reverse).ToList();
        Assert.Equal(2, reversalEntries.Count);
        Assert.Equal(-80, reversalEntries.Sum(entry => entry.Points));
        Assert.Equal(10, await ledger.AvailablePointsAsync("c1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ledger.AdjustAsync("c1", -11, "trừ sai", manager, "shift", "negative", now));
    }

    [Fact]
    public async Task Period_earned_points_include_reversals_but_exclude_old_earnings()
    {
        var path = TempDatabasePath("pos-loyalty-period");
        var now = DateTimeOffset.Parse("2026-09-06T10:00:00+07:00");
        var ledger = new SqliteLoyaltyLedger(path);
        await ledger.AddEntryAsync(new LoyaltyLedgerEntry("old", "c1", "old-order", LoyaltyLedgerEntryType.Earn, 1_000, 0m, "old", "system", "shift", "old", now.AddDays(-91)));
        await ledger.AddEntryAsync(new LoyaltyLedgerEntry("new", "c1", "new-order", LoyaltyLedgerEntryType.Earn, 500, 0m, "new", "system", "shift", "new", now.AddDays(-10)));
        await ledger.AddEntryAsync(new LoyaltyLedgerEntry("reverse", "c1", "new-order", LoyaltyLedgerEntryType.Reverse, -100, 0m, "reverse", "manager", "shift", "refund", now.AddDays(-1)));

        Assert.Equal(400, await ledger.EarnedPointsAsync("c1", now.AddDays(-90)));
        Assert.Equal("Silver", LoyaltyTierPolicy.Resolve(0m, 1_000));
        Assert.Equal("Thành viên", LoyaltyTierPolicy.Resolve(0m, 999));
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

    private sealed class ApprovalUsers(IEnumerable<UserAccount> users) : IUserStore
    {
        private readonly List<UserAccount> _users = users.ToList();
        public Task<int> CountAsync() => Task.FromResult(_users.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_users);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) =>
            Task.FromResult(_users.FirstOrDefault(user => user.NormalizedUsername == normalizedUsername));
        public Task<bool> TryCreateFirstAsync(UserAccount user) => Task.FromResult(false);
        public Task SaveAsync(UserAccount user) => Task.CompletedTask;
    }

    private sealed class ApprovalHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hash:{password}";
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
        public bool NeedsRehash(string encodedHash) => false;
    }

    private static Cart CartWithLine(decimal price)
    {
        var cart = new Cart();
        cart.Add(new Product("p1", "Cà phê", price, "Đồ uống"));
        return cart;
    }

    private static UserAccount User(string id, params PosPermission[] permissions) => new(
        id, id, id.ToUpperInvariant(), "Người dùng", "role", "Vai trò", true, "hash",
        permissions.ToHashSet(), true, DateTimeOffset.Now, DateTimeOffset.Now);

    private static string TempDatabasePath(string prefix) => Path.Combine(Path.GetTempPath(), $"{prefix}-{Guid.NewGuid():N}.db3");
}
