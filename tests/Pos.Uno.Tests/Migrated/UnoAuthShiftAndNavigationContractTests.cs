using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Tests.Migrated;

public sealed class UnoAuthShiftAndNavigationContractTests : IAsyncDisposable
{
    private readonly string _tempDir;
    private readonly ServiceProvider _services;

    public UnoAuthShiftAndNavigationContractTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "pos-uno-migrated-auth-" + Guid.NewGuid().ToString("N"));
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
            // Ignore Windows file lock cleanup race.
        }
    }

    [Fact]
    public async Task Setup_Login_OpenShift_Logout_FollowsStrictRouteGuards()
    {
        var nav = _services.GetRequiredService<NavigationCoordinator>();
        var auth = _services.GetRequiredService<IPosSession>();
        var setup = _services.GetRequiredService<SetupModel>();
        var login = _services.GetRequiredService<LoginModel>();
        var openShift = _services.GetRequiredService<OpenShiftModel>();

        Assert.Equal(PosRoute.Setup, await nav.ResolveAndNavigateAsync("/"));

        await setup.DisplayName.SetAsync("Quản trị");
        await setup.Username.SetAsync("admin");
        await setup.Password.SetAsync("secret123");
        await setup.ConfirmPassword.SetAsync("secret123");
        await setup.CreateAdminAsync();

        Assert.False(await auth.NeedsSetupAsync());
        Assert.Equal(PosRoute.Login, nav.CurrentRoute);

        // Wrong password stays on Login
        await login.Username.SetAsync("admin");
        await login.Password.SetAsync("wrong");
        await login.SignInAsync();
        Assert.False(auth.IsAuthenticated);
        Assert.Equal(PosRoute.Login, nav.CurrentRoute);
        Assert.NotNull(await login.FormError.Value());

        // Valid password routes to OpenShift
        await login.Username.SetAsync("admin");
        await login.Password.SetAsync("secret123");
        await login.SignInAsync();
        Assert.True(auth.IsAuthenticated);
        Assert.Equal(PosRoute.OpenShift, nav.CurrentRoute);

        // Opening cash validation & presets
        await openShift.InitializeAsync();
        await openShift.AddPresetCashAsync(500_000);
        Assert.Equal("500000", await openShift.OpeningCashText.Value());
        await openShift.ResetCashAsync();
        Assert.Equal("0", await openShift.OpeningCashText.Value());

        var badCash = OpenShiftModel.ValidateOpeningCash("-100");
        Assert.False(badCash.Success);

        if ((await openShift.Shifts.Value())?.FirstOrDefault() is { } firstShift)
        {
            await openShift.SelectShiftAsync(firstShift.Id);
        }
        await openShift.OpenShiftAsync();
        Assert.True(auth.HasOpenShift);
        Assert.Equal(PosRoute.OrderScreen, nav.CurrentRoute);

        // Logout resets session & returns to Login
        nav.Logout();
        Assert.False(auth.IsAuthenticated);
        Assert.Equal(PosRoute.Login, nav.CurrentRoute);
    }

    [Fact]
    public async Task FeatureToggle_HidesInventoryByDefault_AndAllowsDirectAccessAfterEnable()
    {
        var auth = _services.GetRequiredService<IPosSession>();
        var settings = _services.GetRequiredService<ISettingsStore>();
        var nav = _services.GetRequiredService<NavigationCoordinator>();

        await auth.SetupAdministratorAsync("Quản trị", "admin", "secret123");
        var loginRes = await auth.LoginAsync("admin", "secret123");
        Assert.True(loginRes.Success);
        var templates = await settings.GetWorkShiftTemplatesAsync();
        await auth.OpenShiftAsync(templates[0], 0L);

        var hiddenDestinations = await nav.GetVisibleDestinationsAsync();
        Assert.DoesNotContain(hiddenDestinations, d => d.Href == "/inventory");
        Assert.Equal(PosRoute.OrderScreen, await nav.ResolveAndNavigateAsync("/inventory"));

        await settings.SetFeatureToggleSettingsAsync(new FeatureToggleSettings(InventoryEnabled: true));
        var visibleDestinations = await nav.GetVisibleDestinationsAsync();
        Assert.Contains(visibleDestinations, d => d.Href == "/inventory");
        Assert.Equal(PosRoute.InventoryManagement, await nav.ResolveAndNavigateAsync("/inventory"));
    }
}
