using Pos.Core;

namespace Pos.Core.Tests;

public class PaymentTests
{
    [Theory]
    [InlineData(200_000, 118_800, 81_200)]  // đưa dư
    [InlineData(118_800, 118_800, 0)]       // đưa đúng
    [InlineData(100_000, 118_800, 0)]       // đưa thiếu -> không bao giờ trả số âm
    [InlineData(0, 118_800, 0)]
    public void ChangeDue_never_goes_negative(decimal tendered, decimal total, decimal expected) =>
        Assert.Equal(expected, Payment.ChangeDue(tendered, total));

    [Theory]
    [InlineData(118_800, 118_800, true)]
    [InlineData(118_799, 118_800, false)]
    [InlineData(500_000, 118_800, true)]
    public void IsSettled_requires_covering_the_total(decimal tendered, decimal total, bool expected) =>
        Assert.Equal(expected, Payment.IsSettled(tendered, total));

    [Fact]
    public void SuggestTendered_leads_with_the_exact_amount()
    {
        var s = Payment.SuggestTendered(118_800m);
        Assert.Equal(118_800m, s[0]);
    }

    [Fact]
    public void SuggestTendered_offers_ascending_round_notes_above_the_total()
    {
        var s = Payment.SuggestTendered(118_800m);

        Assert.All(s, v => Assert.True(v >= 118_800m));
        Assert.Equal(s.OrderBy(v => v), s);
        Assert.Equal(s.Distinct(), s);
        // 120k (bội 10k), 140k (bội 20k) đều lớn hơn tổng và phải có mặt.
        Assert.Contains(120_000m, s);
    }

    [Fact]
    public void SuggestTendered_returns_nothing_for_an_empty_bill() =>
        Assert.Empty(Payment.SuggestTendered(0m));
}

public class CartTests
{
    private static readonly Product Coffee = new("Cà Phê Sữa Đá", 35_000m, "Cà phê");
    private static readonly Product Cake = new("Tiramisu", 55_000m, "Bánh ngọt");

    [Fact]
    public void Adding_the_same_product_twice_bumps_quantity_instead_of_duplicating()
    {
        var cart = new Cart();
        cart.Add(Coffee);
        cart.Add(Coffee);

        Assert.Single(cart.Lines);
        Assert.Equal(2, cart.Lines[0].Quantity);
        Assert.Equal(2, cart.ItemCount);
        Assert.Equal(70_000m, cart.Subtotal);
    }

    [Fact]
    public void Decrementing_to_zero_removes_the_line()
    {
        var cart = new Cart();
        cart.Add(Coffee);
        cart.Change(cart.Lines[0], -1);

        Assert.True(cart.IsEmpty);
    }

    [Fact]
    public void Totals_run_through_the_same_vat_rules_as_every_other_screen()
    {
        var cart = new Cart();
        cart.Add(Coffee);   // 35.000
        cart.Add(Cake);     // 55.000
        cart.Add(Cake);     // 55.000

        Assert.Equal(145_000m, cart.Subtotal);
        Assert.Equal(Vat.On(145_000m), cart.Tax);
        Assert.Equal(145_000m + Vat.On(145_000m), cart.Total);
    }
}
