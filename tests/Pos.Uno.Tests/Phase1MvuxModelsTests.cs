using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Tests;

public sealed class Phase1MvuxModelsTests : IAsyncDisposable
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public Phase1MvuxModelsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pos-uno-tests-" + Guid.NewGuid().ToString("N"));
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
            // Ignore locked SQLite cleanup race on Windows test teardown.
        }
    }

    [Fact]
    public async Task SetupModel_validates_inputs_and_creates_first_administrator()
    {
        var setup = _services.GetRequiredService<SetupModel>();
        var auth = _services.GetRequiredService<IPosSession>();
        var nav = _services.GetRequiredService<NavigationCoordinator>();

        Assert.True(await auth.NeedsSetupAsync());

        // Invalid: mismatched password and short username
        await setup.DisplayName.SetAsync("Quản trị");
        await setup.Username.SetAsync("ad");
        await setup.Password.SetAsync("secret1");
        await setup.ConfirmPassword.SetAsync("secret2");
        await setup.CreateAdminAsync();

        Assert.NotNull(await setup.UsernameError.Value());
        Assert.NotNull(await setup.ConfirmPasswordError.Value());
        Assert.True(await auth.NeedsSetupAsync());

        // Valid admin setup
        await setup.Username.SetAsync("admin");
        await setup.Password.SetAsync("Pass@123");
        await setup.ConfirmPassword.SetAsync("Pass@123");
        await setup.CreateAdminAsync();

        Assert.Null(await setup.FormError.Value());
        Assert.False(await auth.NeedsSetupAsync());
        Assert.Equal(PosRoute.Login, nav.CurrentRoute);
    }

    [Fact]
    public async Task Login_and_OpenShift_models_enforce_validation_and_admit_to_sales()
    {
        var auth = _services.GetRequiredService<IPosSession>();
        var nav = _services.GetRequiredService<NavigationCoordinator>();
        await auth.SetupAdministratorAsync("Admin", "admin", "Pass@123");

        var login = _services.GetRequiredService<LoginModel>();

        // Empty fields produce field-local errors
        await login.SignInAsync();
        Assert.NotNull(await login.UsernameError.Value());
        Assert.NotNull(await login.PasswordError.Value());

        // Wrong password surfaces FormError
        await login.Username.SetAsync("admin");
        await login.Password.SetAsync("wrong");
        await login.SignInAsync();
        Assert.False(auth.IsAuthenticated);
        Assert.NotNull(await login.FormError.Value());

        // Valid login routes to OpenShift
        await login.Password.SetAsync("Pass@123");
        await login.SignInAsync();
        Assert.True(auth.IsAuthenticated);
        Assert.Equal(PosRoute.OpenShift, nav.CurrentRoute);

        // OpenShift boundary validation
        var openShift = _services.GetRequiredService<OpenShiftModel>();
        await openShift.InitializeAsync();

        var shifts = await openShift.Shifts.Value();
        Assert.NotNull(shifts);
        Assert.NotEmpty(shifts!);

        await openShift.OpeningCashText.SetAsync("-100");
        await openShift.OpenShiftAsync();
        Assert.NotNull(await openShift.OpeningCashError.Value());
        Assert.False(auth.HasOpenShift);

        await openShift.ResetCashAsync();
        await openShift.AddPresetCashAsync(500_000);
        Assert.Equal("500000", await openShift.OpeningCashText.Value());

        await openShift.OpenShiftAsync();
        Assert.True(auth.HasOpenShift);
        Assert.Equal(PosRoute.OrderScreen, nav.CurrentRoute);
    }

    [Fact]
    public async Task OrderScreenModel_loads_catalog_filters_reactively_and_updates_cart()
    {
        var auth = _services.GetRequiredService<IPosSession>();
        await auth.SetupAdministratorAsync("Admin", "admin", "Pass@123");
        await auth.LoginAsync("admin", "Pass@123");
        await auth.OpenShiftAsync(WorkShift.Morning, 500_000);

        var categories = _services.GetRequiredService<SqliteCategoryStore>();
        var products = _services.GetRequiredService<SqliteProductStore>();
        var settings = _services.GetRequiredService<SqliteSettingsStore>();

        await settings.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        await categories.SaveAsync(new Category("cat-coffee", "Cà phê"));
        await categories.SaveAsync(new Category("cat-tea", "Trà"));
        await products.SaveAsync(new Product("prod-latte", "Bạc xỉu", 35_000m, "Cà phê", categoryId: "cat-coffee"));
        await products.SaveAsync(new Product("prod-peach", "Trà đào", 40_000m, "Trà", categoryId: "cat-tea"));

        using var orderModel = _services.GetRequiredService<OrderScreenModel>();
        await orderModel.InitializeAsync();

        // Zero dining tables -> defaults to Tại chỗ
        var initialCart = await orderModel.Cart.Value();
        Assert.NotNull(initialCart);
        Assert.Equal(SalesChannel.DineIn, initialCart!.SalesChannel);
        Assert.Equal(ServiceModes.DineInLabel, initialCart.ServiceModeLabel);

        // FilteredProducts starts with all active items: the eight demo drinks plus the two created here.
        var allItems = await orderModel.FilteredProducts;
        Assert.Equal(10, allItems.Count);

        // Filter by category keeps only the created coffee
        await orderModel.SelectedCategoryId.SetAsync("cat-coffee");
        var coffeeItems = await orderModel.FilteredProducts;
        var coffee = Assert.Single(coffeeItems);
        Assert.Equal("Bạc xỉu", coffee.Name);

        // Filter by search across all categories
        await orderModel.SelectedCategoryId.SetAsync(OrderScreenModel.AllCategoriesId);
        await orderModel.SearchQuery.SetAsync("đào");
        var searchItems = await orderModel.FilteredProducts;
        Assert.Single(searchItems);
        Assert.Equal("Trà đào", searchItems[0].Name);

        // Add item and verify CartSnapshot reflects TaxInclusive 10%
        await orderModel.AddDirectProductAsync(searchItems[0].Product);
        var updatedCart = await orderModel.Cart.Value();
        Assert.NotNull(updatedCart);
        Assert.Equal(1, updatedCart!.ItemCount);
        Assert.Equal(40_000m, updatedCart.Total);
        Assert.Equal(VatPricingMode.TaxInclusive, updatedCart.VatMode);

        // Switch service mode to Mang đi
        await orderModel.SelectServiceLocationAsync(OrderScreenModel.TakeawayLocationKey);
        var takeawayCart = await orderModel.Cart.Value();
        Assert.Equal(SalesChannel.Takeaway, takeawayCart!.SalesChannel);
    }
}
