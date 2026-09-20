using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class InventoryTests
{
    [Fact]
    public void Feature_toggles_normalize_inventory_dependencies()
    {
        var purchasingOnly = new FeatureToggleSettings(PurchasingEnabled: true).Validate();
        Assert.True(purchasingOnly.InventoryEnabled);
        Assert.True(purchasingOnly.PurchasingEnabled);

        var stockAlertsOnly = new FeatureToggleSettings(StockAlertsEnabled: true, HardBlockOutOfStock: true).Validate();
        Assert.True(stockAlertsOnly.InventoryEnabled);
        Assert.False(stockAlertsOnly.StockAlertsEnabled);
        Assert.False(stockAlertsOnly.HardBlockOutOfStock);

        var stockAlertsWithRecipe = new FeatureToggleSettings(RecipeEnabled: true, StockAlertsEnabled: true, HardBlockOutOfStock: true).Validate();
        Assert.True(stockAlertsWithRecipe.InventoryEnabled);
        Assert.True(stockAlertsWithRecipe.RecipeEnabled);
        Assert.True(stockAlertsWithRecipe.StockAlertsEnabled);
        Assert.True(stockAlertsWithRecipe.HardBlockOutOfStock);
    }

    [Fact]
    public async Task Duplicate_recipe_target_and_ingredient_is_rejected()
    {
        var store = new InMemoryInventoryStore();
        await store.SaveRecipeAsync(new RecipeItem("recipe-1", RecipeTargetType.Product, "tea", "milk", 10m));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SaveRecipeAsync(new RecipeItem("recipe-2", RecipeTargetType.Product, "tea", "milk", 20m)));

        Assert.Contains("đã có nguyên liệu", error.Message);
        Assert.Single(await store.RecipesAsync());
    }

    [Fact]
    public async Task Sqlite_inventory_persists_supplier_receipts_recipe_availability_and_idempotent_sale()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-inventory-{Guid.NewGuid():N}.db3");
        var store = new SqliteInventoryStore(path);
        var milk = new Ingredient("milk", "Sữa tươi", "ml", "Sữa", 100m);
        var supplier = new Supplier("sup", "NCC sữa");
        var product = new Product("p1", "Latte", 50_000m, "Cafe");
        await store.SaveIngredientAsync(milk);
        await store.SaveSupplierAsync(supplier);
        await store.AddMovementAsync(new InventoryMovement("", milk.Id, InventoryMovementType.Receive, 120m, 100m, "Nhập hàng", "PO-1", supplier.Id, "admin", "shift", "receive-1", DateTimeOffset.Now));
        await store.SaveRecipeAsync(new RecipeItem("recipe-product", RecipeTargetType.Product, product.Id, milk.Id, 60m));
        await store.SaveRecipeAsync(new RecipeItem("recipe-option", RecipeTargetType.ProductVariant, RecipeCalculator.ProductVariantTargetId(product.Id, "opt-extra-milk"), milk.Id, 10m));

        var beforeSale = Assert.Single(await store.AvailabilityAsync([product]));
        Assert.Equal(ProductStockState.Available, beforeSale.State);

        var cart = new Cart();
        cart.AddConfigured(product, [new CartSelectedOption("grp", "Topping", "opt-extra-milk", "Thêm sữa", 5_000m)]);
        var cashier = new UserAccount("u1", "cashier", "cashier", "Thu ngân", UserRole.Cashier, "hash", new HashSet<PosPermission> { PosPermission.SalesCheckout }, true, DateTimeOffset.Now, DateTimeOffset.Now);
        var order = Order.From(cart, "ORD-INV-1", DateTimeOffset.Now, PaymentMethod.Cash, cart.Total, cashier: cashier);
        await store.RecordSaleAsync(order, new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));
        await store.SaveRecipeAsync(new RecipeItem("recipe-product", RecipeTargetType.Product, product.Id, milk.Id, 100m));
        await store.SaveIngredientAsync(new Ingredient("cream", "Kem", "ml", "Sữa", 0m));
        await store.AddMovementAsync(new InventoryMovement("", "cream", InventoryMovementType.Receive, 100m, 200m, "Nhập", "PO-2", supplier.Id, "admin", "shift", "receive-cream", DateTimeOffset.Now));
        await store.SaveRecipeAsync(new RecipeItem("recipe-new", RecipeTargetType.Product, product.Id, "cream", 20m));
        await new SqliteInventoryStore(path).RecordSaleAsync(order, new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));

        var stocks = await store.StockAsync();
        var stock = Assert.Single(stocks, item => item.Ingredient.Id == milk.Id);
        Assert.Equal(110m, stock.OnHand);
        Assert.Equal(100m, stock.AverageCost);
        Assert.Equal(100m, Assert.Single(stocks, item => item.Ingredient.Id == "cream").OnHand);
        var afterSale = Assert.Single(await store.AvailabilityAsync([product]));
        Assert.Equal(ProductStockState.Available, afterSale.State);
    }

    [Fact]
    public async Task Default_and_three_large_variant_items_deduct_two_ingredient_recipes_exactly()
    {
        var store = new InMemoryInventoryStore();
        await store.SaveIngredientAsync(new Ingredient("milk", "Sữa", "ml", "Sữa", 0m));
        await store.SaveIngredientAsync(new Ingredient("tea", "Trà", "g", "Trà", 0m));
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 200m, 1m, "Nhập", "R1", null, "admin", null, "r1", DateTimeOffset.Now));
        await store.AddMovementAsync(new InventoryMovement("", "tea", InventoryMovementType.Receive, 200m, 1m, "Nhập", "R2", null, "admin", null, "r2", DateTimeOffset.Now));
        await store.SaveRecipeAsync(new RecipeItem("base-milk", RecipeTargetType.Product, "milk-tea", "milk", 30m));
        await store.SaveRecipeAsync(new RecipeItem("base-tea", RecipeTargetType.Product, "milk-tea", "tea", 15m));
        await store.SaveRecipeAsync(new RecipeItem("large-milk", RecipeTargetType.ProductVariant, RecipeCalculator.ProductVariantTargetId("milk-tea", "size-large"), "milk", 40m));
        await store.SaveRecipeAsync(new RecipeItem("large-tea", RecipeTargetType.ProductVariant, RecipeCalculator.ProductVariantTargetId("milk-tea", "size-large"), "tea", 15m));
        var product = new Product("milk-tea", "Trà sữa", 30_000m, "Trà");
        var defaultCart = new Cart();
        defaultCart.AddConfigured(product, []);
        var largeCart = new Cart();
        largeCart.AddConfigured(product, [new CartSelectedOption("size", "Size", "size-large", "L", 5_000m)], quantity: 3);
        var features = new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true);

        await store.RecordSaleAsync(Order.From(defaultCart, "ORD-DEFAULT", DateTimeOffset.Now, PaymentMethod.Cash, defaultCart.Total), features);
        await store.RecordSaleAsync(Order.From(largeCart, "ORD-SIZE", DateTimeOffset.Now, PaymentMethod.Cash, largeCart.Total), features);

        var stocks = await store.StockAsync();
        Assert.Equal(50m, Assert.Single(stocks, item => item.Ingredient.Id == "milk").OnHand); // 200 - 30 - (40 × 3)
        Assert.Equal(140m, Assert.Single(stocks, item => item.Ingredient.Id == "tea").OnHand); // 200 - 15 - (15 × 3)
        var sales = (await store.MovementsAsync()).Where(movement => movement.Type == InventoryMovementType.Sale).ToArray();
        Assert.Equal(4, sales.Length);
    }

    [Fact]
    public async Task Stock_uses_all_movements_and_perpetual_moving_average()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-inventory-history-{Guid.NewGuid():N}.db3");
        var store = new SqliteInventoryStore(path);
        await store.SaveIngredientAsync(new Ingredient("beans", "Hạt", "g", "Cafe", 0m));
        var at = DateTimeOffset.Now.AddDays(-2);
        await store.AddMovementAsync(new InventoryMovement("", "beans", InventoryMovementType.Receive, 100m, 10m, "Nhập 1", "R1", null, "admin", null, "r1", at));
        await store.AddMovementAsync(new InventoryMovement("", "beans", InventoryMovementType.Issue, -80m, 10m, "Xuất", "I1", null, "admin", null, "i1", at.AddMinutes(1)));
        await store.AddMovementAsync(new InventoryMovement("", "beans", InventoryMovementType.Receive, 80m, 20m, "Nhập 2", "R2", null, "admin", null, "r2", at.AddMinutes(2)));
        for (var i = 0; i < 501; i++)
            await store.AddMovementAsync(new InventoryMovement("", "beans", InventoryMovementType.Adjust, 1m, 0m, "Điều chỉnh", $"A{i}", null, "admin", null, $"a{i}", at.AddMinutes(3 + i)), true);

        var stock = Assert.Single(await store.StockAsync());
        Assert.Equal(601m, stock.OnHand);
        Assert.Equal(18m, stock.AverageCost);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Zero_cost_receipt_dilutes_moving_average_for_in_memory_and_sqlite(bool sqlite)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-inventory-zero-cost-{Guid.NewGuid():N}.db3");
        IInventoryStore store = sqlite ? new SqliteInventoryStore(path) : new InMemoryInventoryStore();
        await store.SaveIngredientAsync(new Ingredient("milk", "Sữa", "ml", "Sữa", 0m));
        var at = DateTimeOffset.Now;
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 10m, 20_000m, "Nhập 1", "R1", null, "admin", null, "zero-r1", at));
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 5m, 26_000m, "Nhập 2", "R2", null, "admin", null, "zero-r2", at.AddMinutes(1)));
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 1m, 0m, "Hàng tặng", "R3", null, "admin", null, "zero-r3", at.AddMinutes(2)));

        var stock = Assert.Single(await store.StockAsync());
        Assert.Equal(16m, stock.OnHand);
        Assert.Equal(20_625m, stock.AverageCost);
    }

    [Fact]
    public async Task Repeated_product_lines_deduct_independently_but_retry_is_idempotent()
    {
        var store = new InMemoryInventoryStore();
        await store.SaveIngredientAsync(new Ingredient("milk", "Sữa", "ml", "Sữa", 0m));
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 100m, 5m, "Nhập", "R", null, "admin", null, "r", DateTimeOffset.Now));
        await store.SaveRecipeAsync(new RecipeItem("", RecipeTargetType.Product, "latte", "milk", 10m));
        var cart = new Cart();
        var latte = new Product("latte", "Latte", 30_000m, "Cafe");
        cart.AddConfigured(latte, [], "nóng");
        cart.AddConfigured(latte, [], "lạnh");
        var order = Order.From(cart, "ORD-LINES", DateTimeOffset.Now, PaymentMethod.Cash, cart.Total);
        var features = new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true);

        await store.RecordSaleAsync(order, features);
        await store.RecordSaleAsync(order, features);

        Assert.Equal(80m, Assert.Single(await store.StockAsync()).OnHand);
        Assert.Equal(2, (await store.MovementsAsync()).Count(m => m.Type == InventoryMovementType.Sale));
    }

    [Fact]
    public async Task Sale_reversal_restores_stock_and_cost_idempotently_without_deleting_original()
    {
        var store = new InMemoryInventoryStore();
        await store.SaveIngredientAsync(new Ingredient("milk", "Sữa", "ml", "Sữa", 0m));
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 100m, 5m, "Nhập", "R", null, "admin", null, "r", DateTimeOffset.Now));
        await store.SaveRecipeAsync(new RecipeItem("", RecipeTargetType.Product, "latte", "milk", 10m));
        var cart = new Cart();
        cart.Add(new Product("latte", "Latte", 30_000m, "Cafe"));
        var order = Order.From(cart, "ORD-REVERSE", DateTimeOffset.Now, PaymentMethod.Cash, cart.Total);
        await store.RecordSaleAsync(order, new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));

        await store.ReverseSaleAsync(order.Code, "Hoàn tiền", "manager");
        await store.ReverseSaleAsync(order.Code, "Hoàn tiền", "manager");

        Assert.Equal(100m, Assert.Single(await store.StockAsync()).OnHand);
        var movements = await store.MovementsAsync();
        Assert.Single(movements, movement => movement.Type == InventoryMovementType.Sale);
        Assert.Single(movements, movement => movement.Type == InventoryMovementType.Reversal);
        var margin = await store.GrossMarginAsync([order]);
        Assert.Equal(0m, margin.CostOfGoods);
    }

    [Fact]
    public async Task Missing_ingredient_makes_recipe_unavailable()
    {
        var store = new InMemoryInventoryStore();
        await store.SaveRecipeAsync(new RecipeItem("", RecipeTargetType.Product, "latte", "missing", 10m));
        var availability = Assert.Single(await store.AvailabilityAsync([new Product("latte", "Latte", 30_000m, "Cafe")]));
        Assert.Equal(ProductStockState.OutOfStock, availability.State);
    }

    [Fact]
    public async Task Ingredient_and_supplier_edit_archive_preserve_movement_history()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-inventory-edit-{Guid.NewGuid():N}.db3");
        var store = new SqliteInventoryStore(path);
        await store.SaveIngredientAsync(new Ingredient("milk", "Sữa", "ml", "Sữa", 10m));
        await store.SaveIngredientAsync(new Ingredient("milk", "Sữa tươi", "lít", "Sữa lạnh", 20m));
        await store.SaveSupplierAsync(new Supplier("sup", "NCC", "0909", "ncc@example.test", "Địa chỉ", "Ghi chú"));
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 40m, 100m, "Phiếu nhập", "PO-1", "sup", "manager", "shift", "receive-edit", DateTimeOffset.Now));
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Count, -5m, 0m, "Kiểm kê thực tế 35", "COUNT-1", null, "manager", "shift", "count-edit", DateTimeOffset.Now.AddMinutes(1)));
        await store.ArchiveSupplierAsync("sup");
        await store.ArchiveIngredientAsync("milk");

        var ingredient = Assert.Single(await store.IngredientsAsync(includeInactive: true));
        var supplier = Assert.Single(await store.SuppliersAsync(includeInactive: true));
        Assert.Equal("Sữa tươi", ingredient.Name);
        Assert.Equal(IngredientStatus.Inactive, ingredient.Status);
        Assert.False(supplier.IsActive);
        Assert.Equal("ncc@example.test", supplier.Email);
        Assert.Equal(35m, Assert.Single(await store.StockAsync()).OnHand);
        Assert.Equal(2, (await store.MovementsAsync("milk")).Count);
    }

    [Fact]
    public async Task Ingredient_groups_are_entities_with_unique_names_archive_restore_and_delete_guard()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-ingredient-groups-{Guid.NewGuid():N}.db3");
        var store = new SqliteInventoryStore(path);
        var initial = Assert.Single(await store.IngredientGroupsAsync());
        Assert.Equal("Chung", initial.Name);

        await store.SaveIngredientGroupAsync(new IngredientGroup("dairy", "Sữa", 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveIngredientGroupAsync(new IngredientGroup("duplicate", " sữa ", 2)));
        await store.SaveIngredientAsync(new Ingredient("milk", "Sữa tươi", "ml", "Sữa", 0m, GroupId: "dairy"));
        Assert.Equal("dairy", Assert.Single(await store.IngredientsAsync()).GroupId);

        await store.ArchiveIngredientGroupAsync("dairy");
        Assert.DoesNotContain(await store.IngredientGroupsAsync(), group => group.Id == "dairy");
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.DeleteIngredientGroupAsync("dairy"));
        await store.RestoreIngredientGroupAsync("dairy");
        Assert.Contains(await new SqliteInventoryStore(path).IngredientGroupsAsync(), group => group.Id == "dairy");
    }

    [Fact]
    public async Task Feature_toggles_persist_inventory_modules_independently()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-feature-toggles-{Guid.NewGuid():N}.db3");
        var settings = new SqliteSettingsStore(path);
        var toggles = new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true, PurchasingEnabled: true, StockAlertsEnabled: true, HardBlockOutOfStock: true);

        await settings.SetFeatureToggleSettingsAsync(toggles);

        Assert.Equal(toggles, await new SqliteSettingsStore(path).GetFeatureToggleSettingsAsync());
    }
}
