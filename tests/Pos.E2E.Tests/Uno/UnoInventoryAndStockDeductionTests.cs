using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoInventoryAndStockDeductionTests
{
    [Test]
    public async Task InventoryManagement_DisplaysSeededIngredientsKpisAndTabs()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var inv = new SqliteInventoryStore(dbPath);
            var now = DateTimeOffset.Now;
            await inv.SaveIngredientAsync(new Ingredient("ing-tea", "Trà đen Phúc Long", "g", "Trà", 100m, IngredientStatus.Active, now, now));
            await inv.AddMovementAsync(new InventoryMovement(
                "mov-seed-1", "ing-tea", InventoryMovementType.Receive, 500m, 120m,
                "Nhập đầu kỳ", null, null, admin.Id, null, "e2e-inv-seed-1", now));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Kho", "Trà đen Phúc Long");
            await app.Ui.WaitForTextAsync("Nguyên liệu hoạt động");
            await app.Ui.WaitForTextAsync("Phiếu kho");
            await app.Ui.WaitForTextAsync("Công thức & bán hàng");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task InventoryManagement_LowStockIngredient_IncrementsLowStockAlertKpi()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            var inv = new SqliteInventoryStore(dbPath);
            var now = DateTimeOffset.Now;
            await inv.SaveIngredientAsync(new Ingredient("ing-milk", "Sữa tươi", "ml", "Sữa", 500m, IngredientStatus.Active, now, now));
            await inv.AddMovementAsync(new InventoryMovement(
                "mov-low-1", "ing-milk", InventoryMovementType.Receive, 100m, 35m,
                "Nhập tồn thấp", null, null, admin.Id, null, "e2e-low-1", now));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Kho", "Sữa tươi");
            await app.Ui.WaitForTextAsync("Sắp hết / dưới định mức");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task CheckoutWithBomRecipe_DeductsIngredientStockInSqlite()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
            var inv = new SqliteInventoryStore(dbPath);
            var now = DateTimeOffset.Now;
            await inv.SaveIngredientAsync(new Ingredient("ing-tea-bom", "Lá trà lài", "g", "Trà", 100m, IngredientStatus.Active, now, now));
            await inv.AddMovementAsync(new InventoryMovement(
                "mov-bom-init", "ing-tea-bom", InventoryMovementType.Receive, 1000m, 200m,
                "Nhập kho ban đầu", null, null, admin.Id, null, "e2e-bom-init", now));
            await inv.SaveRecipeAsync(new RecipeItem(
                "rec-jasmine-tea",
                RecipeTargetType.Product,
                "pl-jasmine-milk-tea",
                "ing-tea-bom",
                25m));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.AddSeededProductToCartAsync("Trà Sữa Lài");
            await app.Ui.CompleteCashCheckoutExactAsync();

            var stock = await new SqliteInventoryStore(app.DatabasePath).StockAsync();
            var teaStock = stock.Single(s => s.Ingredient.Id == "ing-tea-bom");
            Assert.That(teaStock.OnHand, Is.EqualTo(975m));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task InventoryManagement_CreateIngredientViaUi_PersistsToSqlite()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            // The ingredient editor validates against the active group list, so a shop must have one.
            await new SqliteInventoryStore(dbPath).SaveIngredientGroupAsync(new IngredientGroup("grp-dry", "Khô"));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Kho", "Thêm / cập nhật nguyên liệu");
            await app.Ui.SetEditValueAsync(0, "Đường phèn");
            await app.Ui.SetEditValueAsync(1, "g");
            await app.Ui.SetEditValueAsync(2, "200");
            await app.Ui.ClickByTextAsync("Tạo nguyên liệu");

            await app.Ui.WaitForTextAsync("Đường phèn");
            var stock = await new SqliteInventoryStore(app.DatabasePath).StockAsync();
            Assert.That(stock.Any(s => s.Ingredient.Name == "Đường phèn"), Is.True);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task InventoryManagement_TabNavigation_SwitchesToMovementsAndMarginViews()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Kho", "Kho nguyên liệu");
            await app.Ui.ClickByTextAsync("Phiếu kho", exactMatch: true);
            await app.Ui.ClickByTextAsync("Công thức & bán hàng", exactMatch: true);
            await app.Ui.ClickByTextAsync("Giá vốn & biên", exactMatch: true);
            await app.Ui.WaitForTextAsync("Giá vốn");
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task InventoryDisabledInSettings_HidesKhoNavDestination()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteSettingsStore(dbPath).SetFeatureToggleSettingsAsync(new FeatureToggleSettings(InventoryEnabled: false));
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");
            Assert.That(app.Ui.HasText("Kho", exactMatch: true), Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
