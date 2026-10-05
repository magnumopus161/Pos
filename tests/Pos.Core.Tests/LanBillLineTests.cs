using Pos.Core;

namespace Pos.Core.Tests;

public sealed class LanBillLineTests
{
    [Fact]
    public void Projection_preserves_note_and_option_labels_but_disables_unsafe_quantity_edits()
    {
        var cart = new Cart();
        var tea = new Product("tea", "Trà", 20_000m, "Drinks");
        cart.AddConfigured(tea, [new CartSelectedOption("sweet", "Đường", "less", "Ít đường", 0m)], "Không đá");
        var line = Assert.Single(LanBillLine.FromCart(cart));
        Assert.Equal("Không đá", line.Note);
        Assert.Equal("Ít đường", Assert.Single(line.OptionLabels!));
        Assert.Equal(new LanBillOptionSelection("sweet", "less"), Assert.Single(line.OptionSelections!));
        Assert.False(line.CanChangeQuantity);
    }

    [Fact]
    public void Projection_keeps_plain_unique_line_editable_but_blocks_duplicate_product_lines()
    {
        var cart = new Cart();
        var tea = new Product("tea", "Trà", 20_000m, "Drinks");
        cart.Add(tea);
        Assert.True(Assert.Single(LanBillLine.FromCart(cart)).CanChangeQuantity);
        cart.AddConfigured(tea, [], "Không đá");
        Assert.All(LanBillLine.FromCart(cart), line => Assert.False(line.CanChangeQuantity));
    }
}
