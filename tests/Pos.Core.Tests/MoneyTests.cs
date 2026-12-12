using Pos.Core;

namespace Pos.Core.Tests;

public class MoneyTests
{
    [Theory]
    [InlineData(0, "0 ₫")]
    [InlineData(35_000, "35.000 ₫")]
    [InlineData(118_800, "118.800 ₫")]
    [InlineData(1_234_567, "1.234.567 ₫")]
    public void Format_uses_vietnamese_grouping(decimal amount, string expected) =>
        Assert.Equal(expected, Money.Format(amount));
}

public class VatTests
{
    [Fact]
    public void On_rounds_to_whole_dong()
    {
        // 110.000 * 8% = 8.800 exact
        Assert.Equal(8_800m, Vat.On(110_000m));
        // 35.000 * 8% = 2.800 exact
        Assert.Equal(2_800m, Vat.On(35_000m));
        // 33.333 * 8% = 2.666,64 -> rounds up to 2.667
        Assert.Equal(2_667m, Vat.On(33_333m));
    }

    [Fact]
    public void Total_is_subtotal_plus_rounded_vat() =>
        Assert.Equal(118_800m, Vat.Total(110_000m));
}
