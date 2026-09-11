namespace Pos.Portal.Web;

/// <summary>One licence package exactly as published on the public website.</summary>
public sealed record PortalPlan(
    string Code,
    string Name,
    int OneTimePriceVnd,
    int AnnualSupportPriceVnd,
    int IncludedStores,
    int IncludedDevices,
    IReadOnlyList<string> IncludedModules)
{
    public bool IncludesModule(string module) => IncludedModules.Contains(module, StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Published price list for the public Pos website. The desktop app owns the authoritative
/// catalogue in <c>Pos.Core.LicensePlans</c>; <c>tests/Pos.Core.Tests/PortalPricingTests.cs</c> fails
/// whenever this list drifts from it in code, name, price, limits, support price or modules.
/// Keep one package per line so the drift guard can read it; the website never imports Pos.Core.
/// </summary>
public static class PortalPlanCatalog
{
    public static readonly PortalPlan Mini = new("mini", "Pos Mini", 690_000, 290_000, 1, 1, ["sales", "backup", "reports"]);
    public static readonly PortalPlan Lite = new("lite", "Pos Lite", 990_000, 390_000, 1, 1, ["sales", "backup", "tables", "reports"]);
    public static readonly PortalPlan Standard = new("standard", "Pos Standard", 1_490_000, 590_000, 1, 1, ["sales", "backup", "tables", "kitchen", "promotions", "reports"]);
    public static readonly PortalPlan ProFnb = new("pro-fnb", "Pos Pro F&B", 2_490_000, 890_000, 1, 2, ["sales", "backup", "tables", "kitchen", "inventory", "loyalty", "promotions", "reports", "multi-branch-reports"]);

    public static IReadOnlyList<PortalPlan> All { get; } = [Mini, Lite, Standard, ProFnb];

    /// <summary>Looks a package up by the code posted from the purchase form; null when unknown.</summary>
    public static PortalPlan? Find(string? code) =>
        All.FirstOrDefault(plan => string.Equals(plan.Code, code, StringComparison.OrdinalIgnoreCase));
}
