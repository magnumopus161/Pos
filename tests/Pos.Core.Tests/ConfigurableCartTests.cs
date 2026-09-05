namespace Pos.Core.Tests;

public sealed class ConfigurableCartTests
{
    [Fact]
    public void Cart_validation_rejects_disabled_selected_options_before_checkout()
    {
        var product = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        var cart = new Cart();
        cart.AddConfigured(product, [new CartSelectedOption("size", "Size", "l", "L", 10_000m)]);
        var groups = new[]
        {
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false,
            [
                new MenuOptionValue("l", "L", 10_000m, 0, IsAvailable: false)
            ])
        };

        var result = cart.ValidateAgainstCatalog([product], groups, [new ProductOptionAssignment("tea", "size", 0, true)]);

        Assert.False(result.Success);
        Assert.Contains("đã ngừng dùng", result.Error);
    }

    [Fact]
    public void Configured_add_supports_quantity_and_merges_identical_lines()
    {
        var product = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        var cart = new Cart();

        cart.AddConfigured(product, [new CartSelectedOption("size", "Size", "l", "L", 10_000m)], "ít đá", quantity: 2);
        cart.AddConfigured(product, [new CartSelectedOption("size", "Size", "l", "L", 10_000m)], " ít  đá ", quantity: 3);

        var line = Assert.Single(cart.Lines);
        Assert.Equal(5, line.Quantity);
        Assert.Equal(300_000m, line.LineTotal);
    }

    [Fact]
    public void Configured_options_update_unit_price_and_merge_by_same_selection_and_note()
    {
        var cart = new Cart();
        var product = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        var options = new[]
        {
            new CartSelectedOption("size", "Size", "l", "L", 10_000m),
            new CartSelectedOption("topping", "Topping", "pearl", "Trân châu", 5_000m),
        };

        cart.AddConfigured(product, options, "  ít ngọt   ");
        cart.AddConfigured(product, options.Reverse().ToArray(), "ít ngọt");
        cart.AddConfigured(product, [options[0]], "ít ngọt");

        Assert.Equal(2, cart.Lines.Count);
        Assert.Contains(cart.Lines, line => line.Quantity == 2 && line.Note == "ít ngọt" && line.UnitPrice == 65_000m && line.LineTotal == 130_000m);
        Assert.Equal(190_000m, cart.Subtotal);
    }

    [Fact]
    public void Order_from_cart_snapshots_product_options_and_prices_immutably()
    {
        var cart = new Cart();
        var product = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        cart.AddConfigured(product, [
            new CartSelectedOption("size", "Size", "l", "L", 10_000m),
            new CartSelectedOption("topping", "Topping", "pearl", "Trân châu", 5_000m),
        ], "ít ngọt");

        var order = Order.From(cart, "ORD-1", DateTimeOffset.Now, PaymentMethod.Cash, 100_000m);

        var item = Assert.Single(order.Items);
        Assert.Equal("tea", item.ProductId);
        Assert.Equal("Trà sữa", item.Name);
        Assert.Equal(50_000m, item.BasePrice);
        Assert.Equal(65_000m, item.UnitPrice);
        Assert.Equal("ít ngọt", item.Note);
        Assert.Equal(["L", "Trân châu"], item.Options.Select(option => option.ValueLabel).ToList());
    }

    [Fact]
    public void Editing_note_can_merge_matching_configured_lines()
    {
        var cart = new Cart();
        var product = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        var options = new[] { new CartSelectedOption("size", "Size", "l", "L", 10_000m) };
        cart.AddConfigured(product, options, "ít đá");
        cart.AddConfigured(product, options, "nhiều đá");

        cart.SetNote(cart.Lines[1], "ít đá");

        var line = Assert.Single(cart.Lines);
        Assert.Equal(2, line.Quantity);
        Assert.Equal("ít đá", line.Note);
    }
}
