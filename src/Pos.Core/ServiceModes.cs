namespace Pos.Core;

/// <summary>
/// Customer-facing service mode, derived from <see cref="SalesChannel"/> plus the optional table snapshot. It is a
/// projection only: <see cref="SalesChannel"/> remains the single money/pricing authority and no second persisted
/// mode field may contradict it.
/// </summary>
public enum ServiceMode
{
    /// <summary>`Mang đi` — <see cref="SalesChannel.Takeaway"/>.</summary>
    Takeaway,
    /// <summary>`Tại chỗ` — <see cref="SalesChannel.DineIn"/> with no table: no table writes of any kind.</summary>
    DineInUnassigned,
    /// <summary>A specific table — <see cref="SalesChannel.DineIn"/> with a table snapshot.</summary>
    DineInTable,
    /// <summary>`Giao hàng` — read-only, owned by online orders.</summary>
    Delivery,
}

/// <summary>Result of <see cref="Cart.ApplyServiceMode"/>: the resolved mode and every adjustment the transition dropped.</summary>
public sealed record ServiceModeChange(bool Applied, ServiceMode Mode, IReadOnlyList<PriceAdjustment> DroppedAdjustments);

public static class ServiceModes
{
    public const string TakeawayLabel = "Mang đi";
    public const string DineInLabel = "Tại chỗ";
    public const string DeliveryLabel = "Giao hàng";

    public static ServiceMode From(SalesChannel channel, bool hasTable) => channel switch
    {
        SalesChannel.Takeaway => ServiceMode.Takeaway,
        SalesChannel.Delivery => ServiceMode.Delivery,
        SalesChannel.DineIn => hasTable ? ServiceMode.DineInTable : ServiceMode.DineInUnassigned,
        _ => ServiceMode.Takeaway,
    };

    /// <summary>`Mang đi`, `Tại chỗ`, `Giao hàng`, or the table name. Never blank and never `Mang đi` for dine-in.</summary>
    public static string Label(SalesChannel channel, string? tableName) => channel switch
    {
        SalesChannel.Delivery => DeliveryLabel,
        SalesChannel.DineIn => string.IsNullOrWhiteSpace(tableName) ? DineInLabel : tableName.Trim(),
        _ => TakeawayLabel,
    };

    public static string Label(Cart cart) => Label(cart.SalesChannel, cart.DiningTable?.TableName);

    public static string Label(Order order) => Label(order.SalesChannel, order.DiningTableSnapshot?.TableName);

    /// <summary>Persisted bounded token used by kitchen tickets ("takeaway" | "dinein" | "delivery").</summary>
    public static string Token(SalesChannel channel) => channel switch
    {
        SalesChannel.DineIn => "dinein",
        SalesChannel.Delivery => "delivery",
        _ => "takeaway",
    };

    public static SalesChannel FromToken(string? token) => token switch
    {
        "dinein" => SalesChannel.DineIn,
        "delivery" => SalesChannel.Delivery,
        _ => SalesChannel.Takeaway, // Missing/legacy rows read as takeaway.
    };
}
