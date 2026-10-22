namespace Pos.Core;

// Interface boundaries: the concrete SQLite stores remain internal infrastructure dependencies.
// Compensation (release/reversal) must remain available after a period expires; never strand
// customer funds or reserved rewards merely because the merchant needs to renew.
public sealed class SubscriptionPricingStore(IPricingStore inner, ISubscriptionWriteAccess access) : IPricingStore
{
    public Task<IReadOnlyList<PriceBook>> PriceBooksAsync(CancellationToken ct = default) => inner.PriceBooksAsync(ct);
    public Task<IReadOnlyList<ServiceChargeRule>> ServiceChargesAsync(CancellationToken ct = default) => inner.ServiceChargesAsync(ct);
    public async Task SavePriceBookAsync(PriceBook rule, UserAccount actor, string reason, CancellationToken ct = default)
    { await access.RequireAsync(SubscriptionModules.AdvancedPricing, ct); await inner.SavePriceBookAsync(rule, actor, reason, ct); }
    public async Task SaveServiceChargeAsync(ServiceChargeRule rule, UserAccount actor, string reason, CancellationToken ct = default)
    { await access.RequireAsync(SubscriptionModules.AdvancedPricing, ct); await inner.SaveServiceChargeAsync(rule, actor, reason, ct); }
    // Keep financial audit even if the subscription expires mid-transaction.
    public Task AppendAuditAsync(PricingAuditEvent entry, CancellationToken ct = default) => inner.AppendAuditAsync(entry, ct);
    public Task<IReadOnlyList<PricingAuditEvent>> AuditAsync(int limit = 100, CancellationToken ct = default) => inner.AuditAsync(limit, ct);
}

public sealed class SubscriptionPromotionStore(IPromotionStore inner, ISubscriptionWriteAccess access) : IPromotionStore
{
    public async Task<IReadOnlyList<PromotionRule>> AllAsync(CancellationToken ct = default)
    {
        try { await access.RequireAsync(LicenseModules.Promotions, ct); }
        catch (UnauthorizedAccessException) { return []; }
        return await inner.AllAsync(ct);
    }
    public async Task<IReadOnlyList<PromotionRule>> ActiveAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        try { await access.RequireAsync(LicenseModules.Promotions, ct); }
        catch (UnauthorizedAccessException) { return []; }
        return await inner.ActiveAsync(now, ct);
    }
    public async Task SaveAsync(PromotionRule rule, CancellationToken ct = default)
    { await access.RequireAsync(LicenseModules.Promotions, ct); await inner.SaveAsync(rule, ct); }
}

public sealed class SubscriptionCouponStore(ICouponStore inner, ISubscriptionWriteAccess access) : ICouponStore
{
    public async Task<IReadOnlyList<Coupon>> AllAsync(CancellationToken ct = default)
    {
        try { await access.RequireAsync(LicenseModules.Promotions, ct); }
        catch (UnauthorizedAccessException) { return []; }
        return await inner.AllAsync(ct);
    }
    public async Task SaveAsync(Coupon coupon, CancellationToken ct = default)
    { await access.RequireAsync(LicenseModules.Promotions, ct); await inner.SaveAsync(coupon, ct); }
    public async Task<Coupon?> FindActiveByCodeAsync(string code, CancellationToken ct = default)
    {
        try { await access.RequireAsync(LicenseModules.Promotions, ct); }
        catch (UnauthorizedAccessException) { return null; }
        return await inner.FindActiveByCodeAsync(code, ct);
    }
    public async Task<CouponReservation> ReserveAsync(Coupon coupon, string orderCode, string paymentSessionId,
        string? customerId, string cashierId, string workSessionId, string idempotencyKey, DateTimeOffset now,
        TimeSpan ttl, CancellationToken ct = default)
    {
        await access.RequireAsync(LicenseModules.Promotions, ct);
        return await inner.ReserveAsync(coupon, orderCode, paymentSessionId, customerId, cashierId, workSessionId, idempotencyKey, now, ttl, ct);
    }
    // A provider-paid order with an existing reservation must be able to settle or compensate.
    public Task<CouponConsumption> ConsumeAsync(string reservationId, string orderCode, string idempotencyKey, DateTimeOffset now, CancellationToken ct = default) =>
        inner.ConsumeAsync(reservationId, orderCode, idempotencyKey, now, ct);
    public Task<CouponReservation> ReleaseAsync(string reservationId, DateTimeOffset now, CancellationToken ct = default) =>
        inner.ReleaseAsync(reservationId, now, ct);
}

public sealed class SubscriptionLoyaltyStore(ILoyaltyLedgerStore inner, ISubscriptionWriteAccess access) : ILoyaltyLedgerStore
{
    public async Task<int> AvailablePointsAsync(string customerId, CancellationToken ct = default)
    {
        try { await access.RequireAsync(LicenseModules.Loyalty, ct); }
        catch (UnauthorizedAccessException) { return 0; }
        return await inner.AvailablePointsAsync(customerId, ct);
    }
    public async Task<int> TotalAvailablePointsAsync(CancellationToken ct = default)
    {
        try { await access.RequireAsync(LicenseModules.Loyalty, ct); }
        catch (UnauthorizedAccessException) { return 0; }
        return await inner.TotalAvailablePointsAsync(ct);
    }
    public async Task<IReadOnlyList<LoyaltyLedgerEntry>> EntriesAsync(string customerId, CancellationToken ct = default)
    {
        try { await access.RequireAsync(LicenseModules.Loyalty, ct); }
        catch (UnauthorizedAccessException) { return []; }
        return await inner.EntriesAsync(customerId, ct);
    }
    public async Task<int> EarnedPointsAsync(string customerId, DateTimeOffset since, CancellationToken ct = default)
    {
        try { await access.RequireAsync(LicenseModules.Loyalty, ct); }
        catch (UnauthorizedAccessException) { return 0; }
        return await inner.EarnedPointsAsync(customerId, since, ct);
    }
    public async Task<LoyaltyLedgerEntry> EarnAsync(string customerId, string orderId, decimal eligibleNetSpend, LoyaltyPolicy policy,
        string actorId, string workSessionId, string key, DateTimeOffset now, CancellationToken ct = default)
    { await access.RequireAsync(LicenseModules.Loyalty, ct); return await inner.EarnAsync(customerId, orderId, eligibleNetSpend, policy, actorId, workSessionId, key, now, ct); }
    public async Task<LoyaltyLedgerEntry> ReserveRedemptionAsync(string customerId, string orderId, int points, LoyaltyPolicy policy,
        UserAccount actor, string workSessionId, string key, DateTimeOffset now, UserAccount? approver = null, CancellationToken ct = default)
    { await access.RequireAsync(LicenseModules.Loyalty, ct); return await inner.ReserveRedemptionAsync(customerId, orderId, points, policy, actor, workSessionId, key, now, approver, ct); }
    public Task<LoyaltyLedgerEntry> CommitRedemptionAsync(LoyaltyLedgerEntry reservation, string key, DateTimeOffset now, CancellationToken ct = default) => inner.CommitRedemptionAsync(reservation, key, now, ct);
    public Task<LoyaltyLedgerEntry> ReleaseRedemptionAsync(LoyaltyLedgerEntry reservation, string key, DateTimeOffset now, CancellationToken ct = default) => inner.ReleaseRedemptionAsync(reservation, key, now, ct);
    public async Task<LoyaltyLedgerEntry> AdjustAsync(string customerId, int points, string reason, UserAccount actor,
        string workSessionId, string key, DateTimeOffset now, bool allowNegativeBalance = false, CancellationToken ct = default)
    { await access.RequireAsync(LicenseModules.Loyalty, ct); return await inner.AdjustAsync(customerId, points, reason, actor, workSessionId, key, now, allowNegativeBalance, ct); }
    public Task<LoyaltyLedgerEntry> ReverseOrderAsync(string customerId, string orderId, string reason, UserAccount actor,
        string workSessionId, string key, DateTimeOffset now, bool allowNegativeBalance = false, CancellationToken ct = default) =>
        inner.ReverseOrderAsync(customerId, orderId, reason, actor, workSessionId, key, now, allowNegativeBalance, ct);
}
