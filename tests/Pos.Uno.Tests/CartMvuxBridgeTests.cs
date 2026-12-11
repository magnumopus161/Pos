using Pos.Core;
using Pos.Uno.Services;

namespace Pos.Uno.Tests;

public sealed class CartMvuxBridgeTests
{
    [Fact]
    public void Bridge_projects_empty_cart_and_updates_on_add_increment_decrement_and_clear()
    {
        var cart = new Cart();
        using var bridge = new CartMvuxBridge(cart);
        var observed = new List<CartSnapshot>();
        bridge.SnapshotChanged += snapshot => observed.Add(snapshot);

        Assert.True(bridge.Current.IsEmpty);
        Assert.Equal(0, bridge.Current.ItemCount);

        var coffee = new Product("p1", "Cà phê sữa", 25_000m, "Cà phê");
        bridge.AddProduct(coffee);

        Assert.False(bridge.Current.IsEmpty);
        Assert.Equal(1, bridge.Current.ItemCount);
        Assert.Single(bridge.Current.Lines);
        Assert.Equal(25_000m, bridge.Current.Subtotal);

        bridge.IncrementLine(0);
        Assert.Equal(2, bridge.Current.ItemCount);
        Assert.Equal(50_000m, bridge.Current.Subtotal);

        bridge.DecrementLine(0);
        Assert.Equal(1, bridge.Current.ItemCount);
        Assert.Equal(25_000m, bridge.Current.Subtotal);

        bridge.Clear();
        Assert.True(bridge.Current.IsEmpty);
        Assert.Equal(0m, bridge.Current.Total);
        Assert.True(observed.Count >= 4);
    }

    [Fact]
    public void Bridge_projects_vat_inclusive_exclusive_and_hides_zero_vat_row()
    {
        var cart = new Cart();
        using var bridge = new CartMvuxBridge(cart);
        var item = new Product("p2", "Trà đào", 25_000m, "Trà");
        bridge.AddProduct(item);

        // Inclusive 10% on 25,000 -> Tax = round(25000 * 0.1 / 1.1) = 2,273; Total = 25,000
        bridge.SetVatPolicy(new VatPolicy(0.10m, VatPricingMode.TaxInclusive, 2));
        Assert.True(bridge.Current.ShowVatRow);
        Assert.Equal(2_273m, bridge.Current.Tax);
        Assert.Equal(25_000m, bridge.Current.Total);
        Assert.Contains("Đã gồm VAT 10%", bridge.Current.VatLabel, StringComparison.Ordinal);

        // Exclusive 10% on 25,000 -> Tax = 2,500; Total = 27,500
        bridge.SetVatPolicy(new VatPolicy(0.10m, VatPricingMode.TaxExclusive, 3));
        Assert.True(bridge.Current.ShowVatRow);
        Assert.Equal(2_500m, bridge.Current.Tax);
        Assert.Equal(27_500m, bridge.Current.Total);

        // Zero rate hides transactional VAT row
        bridge.SetVatPolicy(new VatPolicy(0m, VatPricingMode.TaxExclusive, 4));
        Assert.False(bridge.Current.ShowVatRow);
        Assert.Equal(0m, bridge.Current.Tax);
        Assert.Equal(25_000m, bridge.Current.Total);
    }

    [Fact]
    public void Bridge_projects_service_mode_default_and_transitions()
    {
        var cart = new Cart();
        using var bridge = new CartMvuxBridge(cart);

        Assert.True(bridge.DefaultForNewCart(hasTables: false));
        Assert.Equal(SalesChannel.DineIn, bridge.Current.SalesChannel);
        Assert.Equal(ServiceModes.DineInLabel, bridge.Current.ServiceModeLabel);

        bridge.ApplyServiceMode(SalesChannel.Takeaway);
        Assert.Equal(SalesChannel.Takeaway, bridge.Current.SalesChannel);
        Assert.Equal(ServiceModes.TakeawayLabel, bridge.Current.ServiceModeLabel);
    }
}
