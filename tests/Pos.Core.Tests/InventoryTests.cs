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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Negative_stock_at_payment_requires_approval_on_each_consuming_line_even_when_toggle_is_on(bool sqlite)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-inventory-approval-{Guid.NewGuid():N}.db3");
        IInventoryStore store = sqlite ? new SqliteInventoryStore(path) : new InMemoryInventoryStore();
        await store.SaveIngredientAsync(new Ingredient("milk", "Sữa", "ml", "Sữa", 0m));
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 10m, 5m, "Nhập", "R", null, "admin", null, "r-approval", DateTimeOffset.Now));
        await store.SaveRecipeAsync(new RecipeItem("", RecipeTargetType.Product, "latte", "milk", 10m));
        var cashier = new UserAccount("cashier", "cashier", "cashier", "Thu ngân", UserRole.Cashier, "hash",
            new HashSet<PosPermission> { PosPermission.SalesCheckout }, true, DateTimeOffset.Now, DateTimeOffset.Now);
        var approval = new InventoryOverrideSnapshot("approval-1", "latte", 1, "Đã xác minh kho",
            cashier.Id, cashier.DisplayName, "manager", "Quản lý", DateTimeOffset.Now);
        var cart = new Cart();
        var product = new Product("latte", "Latte", 30_000m, "Cafe");
        cart.AddConfigured(product, [], "có duyệt", 1, approval);
        cart.AddConfigured(product, [], "chưa duyệt", 1);
        var features = new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true, AllowNegativeStock: true);
        var denied = Order.From(cart, "ORD-APPROVAL-DENIED", DateTimeOffset.Now, PaymentMethod.Cash, cart.Total, cashier: cashier);

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.RecordSaleAsync(denied, features));
        Assert.DoesNotContain(await store.MovementsAsync(), m => m.Type == InventoryMovementType.Sale);
        Assert.Equal(10m, Assert.Single(await store.StockAsync()).OnHand);

        var approvedCart = new Cart();
        approvedCart.AddConfigured(product, [], "có duyệt", 1, approval);
        approvedCart.AddConfigured(product, [], "duyệt lại", 1, approval with { Id = "approval-2" });
        var approved = Order.From(approvedCart, "ORD-APPROVAL-VALID", DateTimeOffset.Now, PaymentMethod.Cash, approvedCart.Total, cashier: cashier);
        await store.RecordSaleAsync(approved, features);
        await store.RecordSaleAsync(approved, features);
        Assert.Equal(-10m, Assert.Single(await store.StockAsync()).OnHand);
        Assert.Equal(2, (await store.MovementsAsync()).Count(m => m.Type == InventoryMovementType.Sale));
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Combo_components_use_product_and_variant_recipes_and_inactive_ingredients_block_new_sales(bool sqlite)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-inventory-combo-{Guid.NewGuid():N}.db3");
        IInventoryStore store = sqlite ? new SqliteInventoryStore(path) : new InMemoryInventoryStore();
        await store.SaveIngredientAsync(new Ingredient("milk", "Sữa", "ml", "Sữa", 0m));
        await store.SaveIngredientAsync(new Ingredient("tea", "Trà", "g", "Trà", 0m));
        await store.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 200m, 10m, "Nhập", "R1", null, "admin", null, "combo-r1", DateTimeOffset.Now));
        await store.AddMovementAsync(new InventoryMovement("", "tea", InventoryMovementType.Receive, 200m, 20m, "Nhập", "R2", null, "admin", null, "combo-r2", DateTimeOffset.Now));
        await store.SaveRecipeAsync(new RecipeItem("coffee-milk", RecipeTargetType.Product, "coffee", "milk", 30m));
        await store.SaveRecipeAsync(new RecipeItem("tea-base", RecipeTargetType.Product, "tea-product", "tea", 15m));
        await store.SaveRecipeAsync(new RecipeItem("tea-large", RecipeTargetType.ProductVariant, RecipeCalculator.ProductVariantTargetId("tea-product", "large"), "tea", 25m));
        var combo = new OrderItem("Combo sáng", 80_000m, 2, ProductId: "combo", ComboComponents:
        [
            new("drink-1", "Món 1", "coffee", "Cà phê", 30_000m),
            new("drink-2", "Món 2", "tea-product", "Trà", 30_000m,
                [new OrderItemOption("size", "Size", "large", "Lớn", 5_000m)])
        ]);
        var order = new Order("ORD-COMBO", DateTimeOffset.Now, [combo], 160_000m, 0m, 0m, 160_000m,
            PaymentMethod.Cash, 160_000m, 0m);

        await store.RecordSaleAsync(order, new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));

        var stock = await store.StockAsync();
        Assert.Equal(140m, Assert.Single(stock, item => item.Ingredient.Id == "milk").OnHand);
        Assert.Equal(150m, Assert.Single(stock, item => item.Ingredient.Id == "tea").OnHand);
        Assert.Equal(2, (await store.MovementsAsync()).Count(movement => movement.Type == InventoryMovementType.Sale));

        await store.ArchiveIngredientAsync("milk");
        var next = order with { Code = "ORD-COMBO-INACTIVE" };
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.RecordSaleAsync(next, new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true)));
        Assert.Contains("không còn hoạt động", error.Message);
        Assert.DoesNotContain(await store.MovementsAsync(), movement => movement.ReferenceId == next.Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Gross_margin_distinguishes_known_zero_cost_from_missing_cost(bool sqlite)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-inventory-known-zero-{Guid.NewGuid():N}.db3");
        IInventoryStore store = sqlite ? new SqliteInventoryStore(path) : new InMemoryInventoryStore();
        await store.SaveIngredientAsync(new Ingredient("gift", "Hàng tặng", "g", "Khác", 0m));
        await store.SaveIngredientAsync(new Ingredient("unknown", "Chưa có giá", "g", "Khác", 0m));
        var at = DateTimeOffset.Now;
        await store.AddMovementAsync(new InventoryMovement("", "gift", InventoryMovementType.Receive, 10m, 0m, "Hàng tặng", "R0", null, "admin", null, "known-zero", at));
        await store.AddMovementAsync(new InventoryMovement("", "unknown", InventoryMovementType.Count, 10m, 0m, "Tồn chưa có giá", "C0", null, "admin", null, "missing-cost", at));
        await store.SaveRecipeAsync(new RecipeItem("gift-recipe", RecipeTargetType.Product, "gift-product", "gift", 1m));
        await store.SaveRecipeAsync(new RecipeItem("unknown-recipe", RecipeTargetType.Product, "unknown-product", "unknown", 1m));
        var features = new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true);
        var giftOrder = new Order("ORD-ZERO", at.AddMinutes(1), [new OrderItem("Món tặng", 10_000m, 1, ProductId: "gift-product")], 10_000m, 0m, 0m, 10_000m, PaymentMethod.Cash, 10_000m, 0m);
        var unknownOrder = new Order("ORD-MISSING", at.AddMinutes(2), [new OrderItem("Món thiếu giá", 10_000m, 1, ProductId: "unknown-product")], 10_000m, 0m, 0m, 10_000m, PaymentMethod.Cash, 10_000m, 0m);
        await store.RecordSaleAsync(giftOrder, features);
        await store.RecordSaleAsync(unknownOrder, features);

        var zero = await store.GrossMarginAsync([giftOrder]);
        Assert.True(zero.IsReliable);
        Assert.Equal(0m, zero.CostOfGoods);
        var missing = await store.GrossMarginAsync([unknownOrder]);
        Assert.False(missing.IsReliable);
        Assert.Contains("Thiếu", missing.ReliabilityMessage);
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
