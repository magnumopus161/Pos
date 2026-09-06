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
    public async Task Feature_toggles_persist_inventory_modules_independently()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-feature-toggles-{Guid.NewGuid():N}.db3");
        var settings = new SqliteSettingsStore(path);
        var toggles = new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true, PurchasingEnabled: true, StockAlertsEnabled: true, HardBlockOutOfStock: true);

        await settings.SetFeatureToggleSettingsAsync(toggles);

        Assert.Equal(toggles, await new SqliteSettingsStore(path).GetFeatureToggleSettingsAsync());
    }
}
