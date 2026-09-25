namespace Pos.Portal.Web;

// Subscription storefront names; preserve historical names in signed perpetual orders/licences.
public static class PortalSubscriptionBrand
{
    public static string PlanName(string? code) => code?.ToLowerInvariant() switch
    {
        "mini" => "ZANA Mini",
        "lite" => "ZANA Lite",
        "standard" => "ZANA Standard",
        "pro-fnb" => "ZANA Pro F&B",
        _ => "ZANA",
    };
}
