using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class InventoryTests
{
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
        await store.SaveRecipeAsync(new RecipeItem("", RecipeTargetType.Product, product.Id, milk.Id, 60m));
        await store.SaveRecipeAsync(new RecipeItem("", RecipeTargetType.OptionValue, "opt-extra-milk", milk.Id, 10m));

        var beforeSale = Assert.Single(await store.AvailabilityAsync([product]));
        Assert.Equal(ProductStockState.Available, beforeSale.State);

        var cart = new Cart();
        cart.AddConfigured(product, [new CartSelectedOption("grp", "Topping", "opt-extra-milk", "Thêm sữa", 5_000m)]);
        var cashier = new UserAccount("u1", "cashier", "cashier", "Thu ngân", UserRole.Cashier, "hash", new HashSet<PosPermission> { PosPermission.SalesCheckout }, true, DateTimeOffset.Now, DateTimeOffset.Now);
        var order = Order.From(cart, "ORD-INV-1", DateTimeOffset.Now, PaymentMethod.Cash, cart.Total, cashier: cashier);
        await store.RecordSaleAsync(order, new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));
        await new SqliteInventoryStore(path).RecordSaleAsync(order, new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));

        var stock = Assert.Single(await store.StockAsync());
        Assert.Equal(50m, stock.OnHand);
        Assert.Equal(100m, stock.AverageCost);
        var afterSale = Assert.Single(await store.AvailabilityAsync([product]));
        Assert.Equal(ProductStockState.OutOfStock, afterSale.State);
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
    public async Task Missing_ingredient_makes_recipe_unavailable()
    {
        var store = new InMemoryInventoryStore();
        await store.SaveRecipeAsync(new RecipeItem("", RecipeTargetType.Product, "latte", "missing", 10m));
        var availability = Assert.Single(await store.AvailabilityAsync([new Product("latte", "Latte", 30_000m, "Cafe")]));
        Assert.Equal(ProductStockState.OutOfStock, availability.State);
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
