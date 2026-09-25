namespace Pos.Portal.Web;

/// <summary>Server-only mirror of target Core subscription entitlement catalogue.</summary>
public static class SubscriptionPlanModules
{
    public static IReadOnlyList<string> ForCode(string code) => code switch
    {
        "mini" => ["sales", "backup", "reports"],
        "lite" => ["sales", "backup", "reports", "tables", "customer-profiles", "promotions"],
        "standard" => ["sales", "backup", "reports", "tables", "customer-profiles", "promotions",
            "reservations", "self-order", "waiter-lan", "workforce", "advanced-pricing"],
        "pro-fnb" => ["sales", "backup", "reports", "tables", "customer-profiles", "promotions",
            "reservations", "self-order", "waiter-lan", "workforce", "advanced-pricing",
            "inventory", "loyalty", "multi-branch-reports"],
        _ => throw new InvalidOperationException("Gói thuê bao không hợp lệ."),
    };
}
