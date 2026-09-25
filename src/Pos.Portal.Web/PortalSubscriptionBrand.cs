namespace Pos.Portal.Web;

// Subscription storefront names; preserve historical names in signed perpetual orders/licences.
public static class PortalSubscriptionBrand
{
    public static string PlanName(string? code) => code?.ToLowerInvariant() switch
    {
        "mini" => "ORKOI Mini",
        "lite" => "ORKOI Lite",
        "standard" => "ORKOI Standard",
        "pro-fnb" => "ORKOI Pro F&B",
        _ => "ORKOI",
    };
}
