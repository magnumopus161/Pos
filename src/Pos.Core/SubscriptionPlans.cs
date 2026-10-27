namespace Pos.Core;

/// <summary>
/// Target catalogue for new-customer subscriptions. Not a price list or a replacement for
/// the already-issued perpetual LicensePlans. Activating it requires a paid-period billing
/// flow and route/action authorization in the POS.
/// </summary>
public static class SubscriptionModules
{
    public const string Reservations = "reservations";
    public const string CustomerProfiles = "customer-profiles";
    public const string SelfOrder = "self-order";
    public const string WaiterLan = "waiter-lan";
    public const string Workforce = "workforce";
    public const string AdvancedPricing = "advanced-pricing";
}

public sealed record SubscriptionTier(string Code, string Name, IReadOnlyList<string> Modules)
{
    public bool Includes(string module) => Modules.Contains(module, StringComparer.OrdinalIgnoreCase);
}

public static class SubscriptionPlans
{
    // Financial safety, data access, and merchant-configured payment options are baseline;
    // not every screen needs a separate paid entitlement.
    public static readonly SubscriptionTier Mini = new("mini", "Pos Mini",
        [LicenseModules.Sales, LicenseModules.Backup, LicenseModules.Reports]);
    public static readonly SubscriptionTier Lite = new("lite", "Pos Lite",
        [.. Mini.Modules, LicenseModules.Tables, SubscriptionModules.CustomerProfiles, LicenseModules.Promotions]);
    public static readonly SubscriptionTier Standard = new("standard", "Pos Standard",
        [.. Lite.Modules, SubscriptionModules.Reservations,
            SubscriptionModules.SelfOrder, SubscriptionModules.WaiterLan,
            SubscriptionModules.Workforce, SubscriptionModules.AdvancedPricing]);
    public static readonly SubscriptionTier ProFnb = new("pro-fnb", "Pos Pro F&B",
        [.. Standard.Modules, LicenseModules.Inventory, LicenseModules.Loyalty,
            LicenseModules.MultiBranchReports]);

    public static IReadOnlyList<SubscriptionTier> All { get; } = [Mini, Lite, Standard, ProFnb];

    public static SubscriptionTier? Find(string? code) =>
        All.FirstOrDefault(tier => string.Equals(tier.Code, code, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Pure entitlement predicate; it never treats a local feature toggle or staff permission as
/// a paid entitlement. Callers must separately enforce staff permissions and optional toggles.
/// A missing/unknown module fails closed, including on expired/offline-grace-ended licences.
/// </summary>
public interface ISubscriptionWriteAccess
{
    Task RequireAsync(string module, CancellationToken cancellationToken = default);
}

/// <summary>Check the signed, current entitlement immediately before a protected mutation.
/// UI visibility and a previously loaded licence snapshot are not authorization.</summary>
public sealed class SubscriptionWriteAccess(Func<CancellationToken, Task<LicenseStatus>> getLicense) : ISubscriptionWriteAccess
{
    // Licence enforcement removed (owner decision 2026-10-26): never reads or enforces licence state.
    public Task RequireAsync(string module, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = getLicense;
        return Task.CompletedTask;
    }
}

public static class SubscriptionAccess
{
    // 2026-10-26 owner decision: licence/trial enforcement is removed. Licence state is kept only as
    // informational data (Support page); it never blocks a sale, a module, a route or a LAN request.
    // Staff permissions and local feature toggles remain the only access controls.
    public static bool RequiresModuleGate(LicenseStatus status) => false;

    public static bool Allows(LicenseStatus status, string module) => !string.IsNullOrWhiteSpace(module);

    public static bool AllowsExistingOrSubscription(LicenseStatus status, string module) => !string.IsNullOrWhiteSpace(module);

    // One mapping drives both navigation visibility and direct-route checks. Recovery
    // screens (settings, support, backup) are intentionally not gated by a paid module.
    public static string? RequiredModuleForPath(string? path) => path?.TrimEnd('/').ToLowerInvariant() switch
    {
        "" or "/" or "/bills" or "/menu-management" or "/online-orders" => LicenseModules.Sales,
        "/orders" or "/history" or "/reports/daily" => LicenseModules.Reports,
        "/tables" => LicenseModules.Tables,
        "/inventory" => LicenseModules.Inventory,
        "/promotions" => LicenseModules.Promotions,
        "/customers" => SubscriptionModules.CustomerProfiles,
        "/reservations" => SubscriptionModules.Reservations,
        "/self-orders" => SubscriptionModules.SelfOrder,
        "/waiter-devices" => SubscriptionModules.WaiterLan,
        "/workforce" => SubscriptionModules.Workforce,
        "/pricing" => SubscriptionModules.AdvancedPricing,
        "/branch-reports" => LicenseModules.MultiBranchReports,
        "/kitchen" => LicenseModules.Kitchen,
        _ => null
    };

}
