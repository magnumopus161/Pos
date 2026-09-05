using Pos.Core;

namespace Pos.Core.Tests;

public class DiscountsTests
{
    [Fact]
    public void Percentage_discount_recomputes_vat_and_total()
    {
        var cart = new Cart();
        cart.SetVatRate(0.08m);
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));

        cart.ApplyAdjustment(DiscountCalculator.ManualPercentage(cart, 10m, "Khuyến mãi", User("u1", PosPermission.DiscountApply)));

        Assert.Equal(100_000m, cart.Subtotal);
        Assert.Equal(10_000m, cart.DiscountTotal);
        Assert.Equal(90_000m, cart.NetSubtotal);
        Assert.Equal(7_200m, cart.Tax);
        Assert.Equal(97_200m, cart.Total);
    }

    [Fact]
    public void Fixed_discount_cannot_make_order_negative()
    {
        var cart = new Cart();
        cart.Add(new Product("p1", "Trà", 20_000m, "Đồ uống"));

        var ex = Assert.Throws<InvalidOperationException>(() =>
            DiscountCalculator.ManualFixed(cart, 30_000m, "Sai giá", User("u1", PosPermission.DiscountApply)));
        Assert.Contains("vượt quá", ex.Message);
    }

    [Fact]
    public void Unauthorized_user_cannot_apply_manual_discount()
    {
        var cart = new Cart();
        cart.Add(new Product("p1", "Trà", 20_000m, "Đồ uống"));

        Assert.Throws<UnauthorizedAccessException>(() =>
            DiscountCalculator.ManualPercentage(cart, 10m, "Khuyến mãi", User("u1", PosPermission.SalesAccess)));
    }

    [Fact]
    public void Allocation_uses_largest_remainder_deterministically()
    {
        var cart = new Cart();
        cart.Add(new Product("a", "A", 10_000m, "Đồ uống"));
        cart.Add(new Product("b", "B", 20_000m, "Đồ uống"));

        var adjustment = DiscountCalculator.ManualFixed(cart, 10_001m, "Test", User("u1", PosPermission.DiscountApply));

        Assert.Equal(10_001m, adjustment.Allocations.Sum(x => x.Amount));
        Assert.Equal([3_334m, 6_667m], adjustment.Allocations.Select(x => x.Amount).ToArray());
    }

    [Fact]
    public void Paid_order_snapshots_discounts()
    {
        var cart = new Cart();
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        var cashier = User("cashier", PosPermission.DiscountApply, PosPermission.SalesCheckout);
        cart.ApplyAdjustment(DiscountCalculator.ManualFixed(cart, 5_000m, "VIP", cashier));

        var order = Order.From(cart, "ORD-1", DateTimeOffset.Now, PaymentMethod.Cash, cart.Total, cashier: cashier);

        Assert.Equal(5_000m, order.DiscountTotal);
        Assert.Single(order.Adjustments);
        Assert.Equal(cart.Total, order.Total);
    }

    private static UserAccount User(string id, params PosPermission[] permissions) => new(
        id, id, id.ToUpperInvariant(), "Người dùng", "role", "Vai trò", true, "hash",
        permissions.ToHashSet(), true, DateTimeOffset.Now, DateTimeOffset.Now);
}
