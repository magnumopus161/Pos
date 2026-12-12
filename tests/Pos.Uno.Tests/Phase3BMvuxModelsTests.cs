using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Tests;

public sealed class Phase3BMvuxModelsTests : IAsyncDisposable
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public Phase3BMvuxModelsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pos-uno-phase3b-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        var collection = new ServiceCollection();
        collection.AddPosUnoServices(new PosUnoRuntimeOptions(
            DataDirectoryOverride: _tempDir,
            AcquireAuthorityLease: false,
            CommandLineArgs: []));
        _services = collection.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync().ConfigureAwait(false);
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore locked SQLite cleanup race on Windows teardown.
        }
    }

    private async Task BootstrapAuthenticatedShiftAsync(long openingCash = 500_000)
    {
        var auth = _services.GetRequiredService<IPosSession>();
        await auth.SetupAdministratorAsync("Admin", "admin", "Pass@123");
        await auth.LoginAsync("admin", "Pass@123");
        await auth.OpenShiftAsync(WorkShift.Morning, openingCash);
    }

    [Fact]
    public async Task InventoryManagementModel_SupportsGroupsIngredientsPurchasingMovementsRecipes_AndMargin()
    {
        await BootstrapAuthenticatedShiftAsync();

        var settings = _services.GetRequiredService<ISettingsStore>();
        await settings.SetFeatureToggleSettingsAsync(new FeatureToggleSettings(
            InventoryEnabled: true,
            RecipeEnabled: true,
            PurchasingEnabled: true,
            StockAlertsEnabled: true));

        var categories = _services.GetRequiredService<ICategoryStore>();
        await categories.SaveAsync(new Category("cat-1", "Cà phê"));
        var products = _services.GetRequiredService<IProductStore>();
        await products.SaveAsync(new Product("prod-latte", "Latte Nóng", 45_000m, "Cà phê", categoryId: "cat-1"));

        var model = _services.GetRequiredService<InventoryManagementModel>();
        await model.InitializeAsync();
        Assert.True(await model.InventoryEnabled.Value());

        await model.GroupNameInput.UpdateAsync(_ => "Sữa & Kem");
        await model.SaveGroupAsync();
        var groups = await model.Groups.Value();
        Assert.Contains(groups!, g => g.Name == "Sữa & Kem");
        var targetGroupId = groups!.First(g => g.Name == "Sữa & Kem").Id;

        await model.IngredientNameInput.UpdateAsync(_ => "Sữa tươi");
        await model.IngredientUnitInput.UpdateAsync(_ => "ml");
        await model.IngredientGroupInput.UpdateAsync(_ => targetGroupId);
        await model.IngredientMinInput.UpdateAsync(_ => "100");
        await model.SaveIngredientAsync();
        var ingredients = await model.Ingredients.Value();
        var milk = ingredients!.First(i => i.Name == "Sữa tươi");

        await model.SupplierNameInput.UpdateAsync(_ => "Dalatmilk");
        await model.SupplierPhoneInput.UpdateAsync(_ => "0909111222");
        await model.SaveSupplierAsync();
        var suppliers = await model.Suppliers.Value();
        var dalat = suppliers!.First(s => s.Name == "Dalatmilk");

        await model.PurchaseSupplierInput.UpdateAsync(_ => dalat.Id);
        await model.PurchaseIngredientInput.UpdateAsync(_ => milk.Id);
        await model.PurchaseQuantityInput.UpdateAsync(_ => "500");
        await model.PurchaseUnitCostInput.UpdateAsync(_ => "40");
        await model.ReceiveStockAsync();

        ingredients = await model.Ingredients.Value();
        Assert.Equal(500m, ingredients!.First(i => i.Id == milk.Id).OnHand);
        Assert.Single((await model.RecentPurchases.Value())!);

        await model.MovementTypeInput.UpdateAsync(_ => nameof(InventoryMovementType.Issue));
        await model.MovementIngredientInput.UpdateAsync(_ => milk.Id);
        await model.MovementQuantityInput.UpdateAsync(_ => "100");
        await model.MovementReasonInput.UpdateAsync(_ => "Xuất quầy");
        await model.SaveMovementAsync();

        await model.MovementTypeInput.UpdateAsync(_ => nameof(InventoryMovementType.Count));
        await model.MovementQuantityInput.UpdateAsync(_ => "350");
        await model.MovementReasonInput.UpdateAsync(_ => "Kiểm kê cuối ngày");
        await model.SaveMovementAsync();

        ingredients = await model.Ingredients.Value();
        Assert.Equal(350m, ingredients!.First(i => i.Id == milk.Id).OnHand);

        await model.SelectRecipeTargetAsync(nameof(RecipeTargetType.Product), "prod-latte", string.Empty);
        await model.RecipeIngredientInput.UpdateAsync(_ => milk.Id);
        await model.RecipeQuantityInput.UpdateAsync(_ => "200");
        await model.AddOrUpdateRecipeAsync();
        await model.SaveRecipeDraftsAsync();

        var savedRecipe = await model.SelectedSavedRecipes.Value();
        Assert.Single(savedRecipe!);
        var availability = await model.Availability.Value();
        Assert.Contains(availability!, a => a.ProductId == "prod-latte" && a.State == ProductStockState.Available);

        await model.LoadMarginAsync();
        Assert.False(await model.FeedbackIsError.Value());
    }

    [Fact]
    public async Task CustomerManagementModel_CrudTiersCascade_AndLoyaltyAdjustWorks()
    {
        await BootstrapAuthenticatedShiftAsync();
        var model = _services.GetRequiredService<CustomerManagementModel>();
        await model.InitializeAsync();

        await model.NewTierNameInput.UpdateAsync(_ => "Vàng Đặc Biệt");
        await model.AddTierAsync();
        var tiers = await model.Tiers.Value();
        var goldTier = tiers!.First(t => t.Name == "Vàng Đặc Biệt");

        await model.NewNameInput.UpdateAsync(_ => "Nguyễn Lan Anh");
        await model.NewPhoneInput.UpdateAsync(_ => "0901234567");
        await model.NewTierInput.UpdateAsync(_ => goldTier.Name);
        await model.AddCustomerAsync();

        var customers = await model.Customers.Value();
        var customer = customers!.First(c => c.DisplayName == "Nguyễn Lan Anh");

        await model.SaveTierAsync(goldTier with { Name = "Platinum" });
        customers = await model.Customers.Value();
        Assert.Equal("Platinum", customers!.First(c => c.Id == customer.Id).TierName);

        await model.ShowHistoryAsync(customers!.First(c => c.Id == customer.Id));
        await model.LoyaltyAdjustPointsInput.UpdateAsync(_ => "120");
        await model.LoyaltyAdjustReasonInput.UpdateAsync(_ => "Thưởng khai trương");
        await model.AdjustCustomerPointsAsync();

        var entries = await model.HistoryLoyaltyEntries.Value();
        Assert.Single(entries!);
        var balance = await _services.GetRequiredService<ILoyaltyBalanceReader>().AvailablePointsAsync(customer.Id);
        Assert.Equal(120, balance);

        await model.CloseHistoryAsync();
        await model.ArchiveCustomerAsync(customers!.First(c => c.Id == customer.Id));
        await model.ApplyFiltersAsync(string.Empty, "all", "inactive");
        Assert.Single((await model.Customers.Value())!);

        await model.RestoreCustomerAsync((await model.Customers.Value())![0]);
        await model.ClearFiltersAsync();
        Assert.Single((await model.Customers.Value())!);
    }

    [Fact]
    public async Task PromotionManagementModel_ValidatesSavesAndTogglesPromotionsAndCoupons()
    {
        await BootstrapAuthenticatedShiftAsync();
        var model = _services.GetRequiredService<PromotionManagementModel>();
        await model.InitializeAsync();

        // Invalid promotion keeps editor open with field error
        await model.NewPromotionAsync();
        await model.SavePromotionAsync();
        Assert.Equal("Tên promotion là bắt buộc.", await model.PromoLabelError.Value());
        Assert.True(await model.IsPromotionEditorOpen.Value());

        // Valid promotion
        await model.PromoLabelInput.UpdateAsync(_ => "Happy Hour 15%");
        await model.PromoKindInput.UpdateAsync(_ => nameof(PriceAdjustmentKind.Percentage));
        await model.PromoValueInput.UpdateAsync(_ => "15");
        await model.UpdateStackingGroupSelectionAsync("happy-hour");
        await model.SavePromotionAsync();

        Assert.False(await model.IsPromotionEditorOpen.Value());
        var promos = await model.Promotions.Value();
        Assert.Single(promos!);
        Assert.Equal(1, promos![0].Version);

        await model.TogglePromotionAsync(promos[0]);
        promos = await model.Promotions.Value();
        Assert.False(promos![0].IsActive);
        Assert.Equal(2, promos[0].Version);

        // Coupon CRUD + duplicate rejection
        await model.NewCouponAsync();
        await model.CouponCodeInput.UpdateAsync(_ => "GIAM20K");
        await model.CouponLabelInput.UpdateAsync(_ => "Giảm 20k đơn 100k");
        await model.CouponValueInput.UpdateAsync(_ => "20000");
        await model.CouponMinimumInput.UpdateAsync(_ => "100000");
        await model.SaveCouponAsync();

        var coupons = await model.Coupons.Value();
        Assert.Single(coupons!);
        Assert.Equal("GIAM20K", coupons![0].Code);

        // Duplicate code fails with CouponCodeError
        await model.NewCouponAsync();
        await model.CouponCodeInput.UpdateAsync(_ => "GIAM20K");
        await model.CouponLabelInput.UpdateAsync(_ => "Trùng mã");
        await model.CouponValueInput.UpdateAsync(_ => "10000");
        await model.SaveCouponAsync();
        Assert.Contains("Mã coupon", await model.CouponCodeError.Value() ?? string.Empty);
    }

    [Fact]
    public async Task PricingManagementModel_RequiresConflictPreviewBeforePublish_AndAuditsServiceCharge()
    {
        await BootstrapAuthenticatedShiftAsync();
        var categories = _services.GetRequiredService<ICategoryStore>();
        await categories.SaveAsync(new Category("cat-1", "Trà"));
        var products = _services.GetRequiredService<IProductStore>();
        await products.SaveAsync(new Product("prod-tea", "Trà Đào", 35_000m, "Trà", categoryId: "cat-1"));

        var model = _services.GetRequiredService<PricingManagementModel>();
        await model.InitializeAsync();

        await model.NewBookAsync();
        await model.BookCodeInput.UpdateAsync(_ => "DELIVERY-PRICE");
        await model.BookNameInput.UpdateAsync(_ => "Bảng giá Delivery");
        await model.BookProductInput.UpdateAsync(_ => "prod-tea");
        await model.BookProductPriceInput.UpdateAsync(_ => "42000");
        await model.AddBookPriceAsync();
        await model.BookReasonInput.UpdateAsync(_ => "Giá kênh giao hàng");

        // Publishing without preview is blocked
        await model.PublishBookAsync();
        Assert.True(await model.IsBookEditorOpen.Value());
        Assert.Contains("preview", await model.BookFormError.Value() ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        await model.PreviewBookAsync();
        await model.PublishBookAsync();
        Assert.False(await model.IsBookEditorOpen.Value());

        var books = await model.PriceBooks.Value();
        Assert.Single(books!);
        Assert.True(books![0].IsPublished);

        await model.NewChargeAsync();
        await model.ChargeCodeInput.UpdateAsync(_ => "SVC-5");
        await model.ChargeNameInput.UpdateAsync(_ => "Phí phục vụ 5%");
        await model.ChargeValueInput.UpdateAsync(_ => "5");
        await model.ChargeReasonInput.UpdateAsync(_ => "Áp dụng tại quán");
        await model.PreviewChargeAsync();
        await model.PublishChargeAsync();

        Assert.Single((await model.ServiceCharges.Value())!);
        Assert.True((await model.AuditEvents.Value())!.Count >= 2);
    }

    [Fact]
    public async Task SettingsModel_UpdatesIdentityVatLoyaltyShifts_AndFeatureTogglesNotifyNavigation()
    {
        await BootstrapAuthenticatedShiftAsync();
        var model = _services.GetRequiredService<SettingsModel>();
        var nav = _services.GetRequiredService<NavigationCoordinator>();
        var invalidated = false;
        nav.DestinationsChanged += (_, _) => invalidated = true;

        await model.InitializeAsync();

        // Identity
        await model.LocalOrganizationName.UpdateAsync(_ => "Beans & Bills VN");
        await model.LocalStoreCode.UpdateAsync(_ => "HN01");
        await model.LocalStoreName.UpdateAsync(_ => "Cầu Giấy");
        await model.SaveLocalStoreIdentityAsync();
        Assert.False(await model.LocalStoreError.Value());
        Assert.Equal("HN01 · Cầu Giấy", await model.LocalStoreStatusLabel.Value());

        // Invalid VAT vs mode-change confirmation
        await model.VatPercentInput.UpdateAsync(_ => "150");
        await model.SaveVatAsync();
        Assert.True(await model.VatError.Value());

        await model.VatPercentInput.UpdateAsync(_ => "10");
        await model.UpdateVatModeAsync(1); // TaxInclusive
        await model.SaveVatAsync();
        Assert.True(await model.VatModeChangePending.Value());

        await model.ConfirmVatModeChangeAsync();
        Assert.False(await model.VatModeChangePending.Value());
        Assert.False(await model.VatError.Value());
        var policy = await _services.GetRequiredService<ISettingsStore>().GetVatPolicyAsync();
        Assert.Equal(VatPricingMode.TaxInclusive, policy.Mode);
        Assert.Equal(0.10m, policy.Rate);

        // Feature toggles notify navigation
        await model.FeatureInventory.SetAsync(true);
        await model.FeaturePromotions.SetAsync(false);
        await model.SaveFeatureTogglesAsync();
        Assert.True(invalidated);

        var visible = await nav.GetVisibleDestinationsAsync();
        Assert.Contains(visible, d => d.Href == "/inventory");
        Assert.DoesNotContain(visible, d => d.Href == "/promotions");

        // Loyalty & shifts
        await model.LoyaltyEarnRateInput.UpdateAsync(_ => "0.02");
        await model.LoyaltyVndPerPointInput.UpdateAsync(_ => "500");
        await model.SaveLoyaltyPolicyAsync();
        var loyalty = await _services.GetRequiredService<ISettingsStore>().GetLoyaltyPolicyAsync();
        Assert.Equal(0.02m, loyalty.EarnPointPerVnd);

        await model.NewShiftAsync();
        await model.ShiftEditorCode.UpdateAsync(_ => "CA_DEM");
        await model.ShiftEditorName.UpdateAsync(_ => "Ca Đêm");
        // The default templates already cover the whole day, so a second active shift would overlap; keep it inactive.
        await model.ShiftEditorActive.SetAsync(false);
        await model.SaveShiftEditorAsync();
        Assert.Contains((await model.ShiftRows.Value())!, r => r.Code == "CA_DEM");

        await model.ResetShiftDefaultsAsync();
        Assert.DoesNotContain((await model.ShiftRows.Value())!, r => r.Code == "CA_DEM");
    }

    [Fact]
    public async Task FunctionsModel_ListsGroupedDestinationsAndNavigates()
    {
        await BootstrapAuthenticatedShiftAsync();
        var model = _services.GetRequiredService<FunctionsModel>();
        var nav = _services.GetRequiredService<NavigationCoordinator>();

        await _services.GetRequiredService<ISettingsStore>().SetFeatureToggleSettingsAsync(
            new FeatureToggleSettings(InventoryEnabled: true));

        await model.InitializeAsync();
        var groups = await model.Groups.Value();
        Assert.NotEmpty(groups!);

        var inventoryDest = (await model.Items.Value())!.First(d => d.Href == "/inventory");
        await model.NavigateToAsync(inventoryDest);
        Assert.Equal(PosRoute.InventoryManagement, nav.CurrentRoute);
    }
}
