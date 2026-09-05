namespace Pos.Core.Tests;

public sealed class ConfigurableCartTests
{
    [Fact]
    public void Combo_lines_merge_by_identical_components_options_and_notes()
    {
        var combo = new ComboProduct("combo-tea", "Combo trà chiều", 80_000m, 0, Slots:
        [
            new ComboSlot("drink", "Đồ uống", 1, 0, ["tea"]),
            new ComboSlot("cake", "Bánh", 1, 1, ["cake"])
        ]);
        var components = new[]
        {
            new CartComboComponent("drink", "Đồ uống", "tea", "Trà sữa", 50_000m,
                [new CartSelectedOption("size", "Size", "l", "L", 10_000m)], "ít đá"),
            new CartComboComponent("cake", "Bánh", "cake", "Tiramisu", 45_000m)
        };
        var cart = new Cart();

        cart.AddCombo(combo, components, "mang đi");
        cart.AddCombo(combo, components, " mang  đi ");

        var line = Assert.Single(cart.Lines);
        Assert.True(line.IsCombo);
        Assert.Equal(2, line.Quantity);
        Assert.Equal(160_000m, line.LineTotal);
        Assert.Contains(line.ComboComponents, component => component.SlotLabel == "Đồ uống" && component.ProductName == "Trà sữa");

        var order = Order.From(cart, "ORD-COMBO", DateTimeOffset.Now, PaymentMethod.Cash, 200_000m);
        var item = Assert.Single(order.Items);
        Assert.True(item.IsCombo);
        Assert.Equal("Combo trà chiều", item.Name);
        Assert.Contains(item.ComboComponents, component => component.SlotLabel == "Đồ uống" && component.Options.Single().ValueLabel == "L" && component.Note == "ít đá");
    }

    [Fact]
    public void Combo_supports_repeated_slot_components_quantity_and_permitted_surcharges()
    {
        var combo = new ComboProduct("family", "Combo gia đình", 100_000m, 0, Slots:
        [
            new ComboSlot("drink", "Đồ uống", 2, 0, EligibleCategoryIds: ["drink-cat"],
                AllowProductOptions: true, AllowProductSurcharge: true, ProductSurcharge: 5_000m, AllowOptionSurcharges: true)
        ]);
        var components = new[]
        {
            new CartComboComponent("drink", "Đồ uống", "tea", "Trà", 30_000m,
                [new CartSelectedOption("size", "Size", "l", "L", 10_000m)], SlotIndex: 0, PriceAdjustment: 15_000m),
            new CartComboComponent("drink", "Đồ uống", "coffee", "Cà phê", 35_000m,
                SlotIndex: 1, PriceAdjustment: 5_000m)
        };
        var cart = new Cart();

        cart.AddCombo(combo, components, quantity: 2);

        var line = Assert.Single(cart.Lines);
        Assert.Equal(120_000m, line.UnitPrice);
        Assert.Equal(240_000m, line.LineTotal);
        Assert.Equal([0, 1], line.ComboComponents.Select(component => component.SlotIndex).ToArray());

        var order = Order.From(cart, "ORD-FAMILY", DateTimeOffset.Now, PaymentMethod.Cash, 300_000m);
        Assert.Equal(120_000m, order.Items.Single().UnitPrice);
        Assert.Equal(20_000m, order.Items.Single().ComboComponents.Sum(component => component.PriceAdjustment));
    }

    [Fact]
    public void Combo_validation_rejects_changed_slots_ineligible_products_and_disabled_options()
    {
        var tea = new Product("tea", "Trà", 30_000m, "Đồ uống", categoryId: "drink-cat");
        var combo = new ComboProduct("family", "Combo gia đình", 100_000m, 0, Slots:
        [
            new ComboSlot("drink", "Đồ uống", 2, 0, EligibleCategoryIds: ["drink-cat"], AllowProductOptions: true)
        ]);
        var option = new CartSelectedOption("size", "Size", "l", "L", 10_000m);
        var cart = new Cart();
        cart.AddCombo(combo,
        [
            new CartComboComponent("drink", "Đồ uống", "tea", "Trà", 30_000m, [option], SlotIndex: 0),
            new CartComboComponent("drink", "Đồ uống", "tea", "Trà", 30_000m, [option], SlotIndex: 1)
        ]);
        var disabledGroups = new[]
        {
            new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false,
                [new MenuOptionValue("l", "L", 10_000m, 0, IsAvailable: false)])
        };

        var result = cart.ValidateAgainstCatalog([tea], disabledGroups,
            [new ProductOptionAssignment("tea", "size", 0, true)], [combo]);

        Assert.False(result.Success);
        Assert.Contains("đã ngừng dùng", result.Error);

        var changedCombo = combo with { Slots = [combo.Slots[0] with { RequiredQuantity = 1 }] };
        result = cart.ValidateAgainstCatalog([tea],
            [disabledGroups[0] with { Values = [disabledGroups[0].Values[0] with { IsAvailable = true }] }],
            [new ProductOptionAssignment("tea", "size", 0, true)], [changedCombo]);
        Assert.False(result.Success);
        Assert.Contains("cần 1 món", result.Error);
    }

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
    public void Product_assignment_is_the_source_of_required_option_behavior()
    {
        var product = new Product("tea", "Trà sữa", 50_000m, "Trà sữa");
        var group = new MenuOptionGroup("size", "Size", OptionSelectionMode.Single, 1, 1, 0, true, false,
            [new MenuOptionValue("m", "M", 0m, 0)]);
        var cart = new Cart();
        cart.Add(product);

        var optional = cart.ValidateAgainstCatalog([product], [group], [new ProductOptionAssignment("tea", "size", 0, false)]);
        var required = cart.ValidateAgainstCatalog([product], [group], [new ProductOptionAssignment("tea", "size", 0, true)]);

        Assert.True(optional.Success, optional.Error);
        Assert.False(required.Success);
        Assert.Contains("thiếu lựa chọn", required.Error);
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
