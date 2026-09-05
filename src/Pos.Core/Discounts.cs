namespace Pos.Core;

public enum PriceAdjustmentSource { Manual, Coupon, Promotion, Loyalty }
public enum PriceAdjustmentKind { Percentage, FixedAmount, Points }

public sealed record AdjustmentAllocation(string AdjustmentId, string LineId, decimal Amount, decimal TaxableBaseEffect);

public sealed record PriceAdjustment(
    string Id,
    PriceAdjustmentSource Source,
    PriceAdjustmentKind Kind,
    string Label,
    decimal RequestedValue,
    decimal Amount,
    string Reason = "",
    string? ActorId = null,
    string ActorName = "",
    string? ApproverId = null,
    string ApproverName = "",
    string? RuleId = null,
    int RuleVersion = 0,
    string? CouponCodeMasked = null,
    IReadOnlyList<AdjustmentAllocation>? Allocations = null)
{
    public IReadOnlyList<AdjustmentAllocation> Allocations { get; init; } = Allocations ?? [];
}

public sealed record CustomerSnapshot(string Id, string DisplayName, string MaskedPhone, string TierName);

public sealed record PricingQuote(
    string SnapshotKey,
    decimal GrossSubtotal,
    IReadOnlyList<PriceAdjustment> Adjustments,
    decimal DiscountTotal,
    decimal NetSubtotal,
    decimal VatRate,
    decimal Tax,
    decimal GrandTotal,
    CustomerSnapshot? Customer = null)
{
    public static PricingQuote FromCart(Cart cart) => new(
        cart.PaymentSnapshotKey(), cart.Subtotal, cart.Adjustments, cart.DiscountTotal,
        cart.NetSubtotal, cart.VatRate, cart.Tax, cart.Total, cart.CustomerSnapshot);
}

public sealed record Coupon(string Id, string Code, string Label, PriceAdjustmentKind Kind, decimal Value,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool IsActive = true, decimal MinimumSpend = 0m,
    int UsageLimit = 0, int Used = 0, bool Combinable = false, int Version = 1)
{
    public string NormalizedCode => NormalizeCode(Code);
    public static string NormalizeCode(string code) => string.Join("", (code ?? string.Empty).Trim().ToUpperInvariant().Where(char.IsLetterOrDigit));
}

public sealed record PromotionRule(string Id, string Label, PriceAdjustmentKind Kind, decimal Value,
    DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool IsActive = true, decimal MinimumSpend = 0m,
    string StackingGroup = "default", bool Combinable = false, int Priority = 0, int Version = 1);

public sealed record LoyaltyPolicy(decimal EarnPointPerVnd = 0.01m, decimal RedemptionVndPerPoint = 1000m,
    int MinimumRedemptionPoints = 1, int RedemptionStepPoints = 1, int MaximumRedemptionPoints = 0);

public enum LoyaltyLedgerEntryType { Earn, Reserve, Redeem, Release, Reverse, Adjust }
public sealed record LoyaltyLedgerEntry(string Id, string CustomerId, string OrderId, LoyaltyLedgerEntryType Type,
    int Points, decimal MonetaryValue, string IdempotencyKey, string ActorId, string WorkSessionId,
    string Reason, DateTimeOffset CreatedAt);

public static class DiscountCalculator
{
    public static PriceAdjustment ManualPercentage(Cart cart, decimal percent, string reason, UserAccount actor, UserAccount? approver = null)
    {
        if (!actor.Permissions.Contains(PosPermission.DiscountApply) && approver?.Permissions.Contains(PosPermission.DiscountOverrideLimit) != true)
            throw new UnauthorizedAccessException("Tài khoản không có quyền áp dụng giảm giá.");
        if (percent <= 0m || percent > 100m || percent != decimal.Round(percent, 2))
            throw new ArgumentOutOfRangeException(nameof(percent), "Tỷ lệ giảm phải lớn hơn 0 và không vượt 100%.");
        var amount = RoundVnd(cart.Subtotal * percent / 100m);
        return Build(cart, PriceAdjustmentSource.Manual, PriceAdjustmentKind.Percentage, $"Giảm {percent:0.##}%", percent, amount, reason, actor, approver);
    }

    public static PriceAdjustment ManualFixed(Cart cart, decimal amount, string reason, UserAccount actor, UserAccount? approver = null)
    {
        if (!actor.Permissions.Contains(PosPermission.DiscountApply) && approver?.Permissions.Contains(PosPermission.DiscountOverrideLimit) != true)
            throw new UnauthorizedAccessException("Tài khoản không có quyền áp dụng giảm giá.");
        if (!IsPositiveWholeVnd(amount)) throw new ArgumentOutOfRangeException(nameof(amount), "Số tiền giảm phải là VND nguyên dương.");
        if (amount > cart.Subtotal) throw new InvalidOperationException("Số tiền giảm vượt quá giá trị đủ điều kiện.");
        return Build(cart, PriceAdjustmentSource.Manual, PriceAdjustmentKind.FixedAmount, "Giảm tiền", amount, amount, reason, actor, approver);
    }

    public static PriceAdjustment Coupon(Cart cart, Coupon coupon, DateTimeOffset now)
    {
        if (!coupon.IsActive) throw new InvalidOperationException("Coupon chưa được kích hoạt.");
        if (now < coupon.StartsAt || now > coupon.EndsAt) throw new InvalidOperationException("Coupon đã hết hạn hoặc chưa đến thời gian áp dụng.");
        if (coupon.UsageLimit > 0 && coupon.Used >= coupon.UsageLimit) throw new InvalidOperationException("Coupon đã hết lượt sử dụng.");
        if (cart.Subtotal < coupon.MinimumSpend) throw new InvalidOperationException("Đơn hàng chưa đạt giá trị tối thiểu của coupon.");
        var amount = coupon.Kind == PriceAdjustmentKind.Percentage ? RoundVnd(cart.Subtotal * coupon.Value / 100m) : coupon.Value;
        amount = Math.Min(amount, cart.NetSubtotal);
        return Build(cart, PriceAdjustmentSource.Coupon, coupon.Kind, coupon.Label, coupon.Value, amount, "Coupon", null, null, coupon.Id, coupon.Version, MaskCoupon(coupon.Code));
    }

    public static PriceAdjustment LoyaltyRedemption(Cart cart, int points, LoyaltyPolicy policy, string customerId, UserAccount actor)
    {
        if (!actor.Permissions.Contains(PosPermission.LoyaltyRedeem)) throw new UnauthorizedAccessException("Tài khoản không có quyền dùng điểm.");
        if (points < policy.MinimumRedemptionPoints || (points % policy.RedemptionStepPoints) != 0)
            throw new ArgumentOutOfRangeException(nameof(points), "Số điểm dùng không hợp lệ theo chính sách.");
        if (policy.MaximumRedemptionPoints > 0 && points > policy.MaximumRedemptionPoints)
            throw new ArgumentOutOfRangeException(nameof(points), "Số điểm dùng vượt giới hạn.");
        var amount = Math.Min(points * policy.RedemptionVndPerPoint, cart.NetSubtotal);
        return Build(cart, PriceAdjustmentSource.Loyalty, PriceAdjustmentKind.Points, "Dùng điểm", points, amount, customerId, actor);
    }

    private static PriceAdjustment Build(Cart cart, PriceAdjustmentSource source, PriceAdjustmentKind kind, string label,
        decimal requested, decimal amount, string reason, UserAccount? actor, UserAccount? approver = null,
        string? ruleId = null, int ruleVersion = 0, string? maskedCode = null)
    {
        if (cart.IsEmpty) throw new InvalidOperationException("Giỏ hàng trống.");
        if (amount <= 0m || amount > cart.NetSubtotal) throw new InvalidOperationException("Giảm giá không hợp lệ với tổng hiện tại.");
        var id = Guid.NewGuid().ToString("N");
        return new PriceAdjustment(id, source, kind, label, requested, amount, reason,
            actor?.Id, actor?.DisplayName ?? "", approver?.Id, approver?.DisplayName ?? "", ruleId, ruleVersion, maskedCode,
            Allocate(cart.Lines, id, amount));
    }

    public static IReadOnlyList<AdjustmentAllocation> Allocate(IReadOnlyList<CartLine> lines, string adjustmentId, decimal amount)
    {
        var gross = lines.Sum(line => line.LineTotal);
        if (amount < 0m || amount > gross) throw new InvalidOperationException("Không thể phân bổ giảm giá vượt tổng dòng hàng.");
        var ordered = lines.Select((line, index) => new { Line = line, Index = index, Id = StableLineId(line, index) }).ToList();
        var floors = ordered.Select(item => new
        {
            item.Id,
            Raw = gross == 0m ? 0m : amount * item.Line.LineTotal / gross,
            Max = item.Line.LineTotal
        }).Select(item => new { item.Id, Floor = Math.Min(decimal.Floor(item.Raw), item.Max), Remainder = item.Raw - decimal.Floor(item.Raw) }).ToList();
        var remaining = (int)(amount - floors.Sum(x => x.Floor));
        var bonuses = floors.OrderByDescending(x => x.Remainder).ThenBy(x => x.Id, StringComparer.Ordinal).Take(remaining).Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        return floors.Select(x => new AdjustmentAllocation(adjustmentId, x.Id, x.Floor + (bonuses.Contains(x.Id) ? 1m : 0m), x.Floor + (bonuses.Contains(x.Id) ? 1m : 0m))).ToList();
    }

    private static string StableLineId(CartLine line, int index) => $"{index:D4}:{line.Product.Id}:{line.UnitPrice:0.##}:{line.Quantity}";
    private static decimal RoundVnd(decimal value) => decimal.Round(value, 0, MidpointRounding.AwayFromZero);
    private static bool IsPositiveWholeVnd(decimal value) => value > 0m && decimal.Truncate(value) == value;
    private static string MaskCoupon(string code)
    {
        var normalized = Pos.Core.Coupon.NormalizeCode(code);
        return normalized.Length <= 4 ? "****" : $"{normalized[..2]}***{normalized[^2..]}";
    }
}
