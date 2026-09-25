namespace Pos.Portal.Web;

/// <summary>
/// New-customer subscription price schedule. Kept separate from perpetual plans;
/// do not expose checkout until account ownership and paid-period renewals are enforced.
/// The Core test suite checks that this file matches SubscriptionPricing exactly.
/// </summary>
public static class PortalSubscriptionPricing
{
    public static IReadOnlyDictionary<string, (int Monthly, int Yearly)> Rates { get; } =
        new Dictionary<string, (int, int)>(StringComparer.OrdinalIgnoreCase)
        {
            ["mini"] = (39_000, 390_000),
            ["lite"] = (69_000, 690_000),
            ["standard"] = (99_000, 990_000),
            ["pro-fnb"] = (149_000, 1_490_000),
        };
}
