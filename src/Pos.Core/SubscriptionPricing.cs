namespace Pos.Core;

public enum SubscriptionPeriod { Monthly = 1, Yearly = 2 }

/// <summary>Proposed rates for new subscriptions; never applied to grandfathered purchases.</summary>
public sealed record SubscriptionRate(string PlanCode, int MonthlyVnd, int YearlyVnd)
{
    public int Amount(SubscriptionPeriod period) => period switch
    {
        SubscriptionPeriod.Monthly => MonthlyVnd,
        SubscriptionPeriod.Yearly => YearlyVnd,
        _ => throw new ArgumentOutOfRangeException(nameof(period)),
    };
}

public static class SubscriptionPricing
{
    // Annual subscriptions cost ten monthly payments. Hardware, PayOS and certified
    // third-party provider charges are excluded. No automatic merchant debit is assumed.
    public static IReadOnlyList<SubscriptionRate> All { get; } =
    [
        new("mini", 39_000, 390_000),
        new("lite", 69_000, 690_000),
        new("standard", 99_000, 990_000),
        new("pro-fnb", 149_000, 1_490_000),
    ];

    public static SubscriptionRate? Find(string? planCode) =>
        All.FirstOrDefault(rate => string.Equals(rate.PlanCode, planCode, StringComparison.OrdinalIgnoreCase));

    /// <summary>Calendar periods in UTC; renew from the current paid-through date, not the payment instant.</summary>
    public static DateTimeOffset NextEnd(DateTimeOffset paidThrough, SubscriptionPeriod period) => period switch
    {
        SubscriptionPeriod.Monthly => paidThrough.AddMonths(1),
        SubscriptionPeriod.Yearly => paidThrough.AddYears(1),
        _ => throw new ArgumentOutOfRangeException(nameof(period)),
    };
}
