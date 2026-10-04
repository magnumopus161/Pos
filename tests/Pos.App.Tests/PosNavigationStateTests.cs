using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Pos.App;
using Pos.App.Components.Layout;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class PosNavigationStateTests : BunitContext
{
    private sealed class FakeSession : IPosSession
    {
        public HashSet<PosPermission> Permissions { get; } = [];
        public string Home { get; set; } = "/";
        public UserAccount? User => null;
        public WorkSession? WorkSession => null;
        public bool IsAuthenticated => true;
        public bool HasOpenShift => true;
        public string HomePath => Home;
        public event Action? Changed;
        public void RaiseChanged() => Changed?.Invoke();
        public Task<bool> NeedsSetupAsync() => Task.FromResult(false);
        public Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password) => Task.FromResult<(bool, string?)>((true, null));
        public Task<(bool Success, string? Error)> LoginAsync(string username, string password) => Task.FromResult<(bool, string?)>((true, null));
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash, DateOnly? businessDate = null) => Task.FromResult<(bool, string?)>((true, null));
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null) => Task.FromResult<(bool, string?)>((true, null));
        public bool HasPermission(PosPermission permission) => Permissions.Contains(permission);
        public void RememberRequestedPath(string path) { }
        public string TakeDestination() => "/";
        public void Logout() { }
        public Task RefreshAsync() => Task.CompletedTask;
    }

    private sealed class FakeSettings : ISettingsStore
    {
        public FeatureToggleSettings Features { get; set; } = new();
        public Exception? Failure { get; set; }
        public TaskCompletionSource? Gate { get; set; }
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public async Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync()
        {
            if (Gate is not null) await Gate.Task;
            if (Failure is not null) throw Failure;
            return Features;
        }
    }

    private sealed class FakeLicenseSource : ILicenseStatusSource
    {
        public LicenseStatus Status { get; set; } = Active();
        public Exception? Failure { get; set; }
        public event Action? LicenseChanged;
        public void Raise() => LicenseChanged?.Invoke();
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
            Failure is null ? Task.FromResult(Status) : Task.FromException<LicenseStatus>(Failure);
        public static LicenseStatus Active() => new(LicenseState.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), 30, "active",
            LicensedModules: [LicenseModules.Sales, LicenseModules.Tables, LicenseModules.Reports]);
    }

    private (PosNavigationState State, FakeSession Session, FakeSettings Settings, FakeLicenseSource License) Create(bool withLicense = true)
    {
        var session = new FakeSession();
        var settings = new FakeSettings();
        var license = new FakeLicenseSource();
        Services.AddSingleton<IPosSession>(session);
        Services.AddSingleton<ISettingsStore>(settings);
        if (withLicense) Services.AddSingleton<ILicenseStatusSource>(license);
        Services.AddSingleton<IPosAppRuntime>(new Runtime(PosAppRole.Local));
        Services.AddScoped<PosNavigationState>();
        return (Services.GetRequiredService<PosNavigationState>(), session, settings, license);
    }

    private sealed class Runtime(PosAppRole role) : IPosAppRuntime
    {
        public PosAppRole Role => role;
        public void Start() { }
    }

    [Fact]
    public async Task Nothing_paid_or_optional_is_visible_before_the_first_load_completes()
    {
        var (state, session, _, _) = Create();
        session.Permissions.Add(PosPermission.SalesAccess);

        Assert.False(state.IsLoaded);
        Assert.Empty(state.VisibleItems());

        await state.EnsureLoadedAsync();

        Assert.True(state.IsLoaded);
        Assert.Contains(state.VisibleItems(), item => item.Href == "/");
    }

    [Fact]
    public async Task Visible_items_follow_permissions_and_frequent_priority()
    {
        var (state, session, _, _) = Create();
        session.Permissions.UnionWith([PosPermission.SalesAccess, PosPermission.DiningManage, PosPermission.ReportsOrders]);
        await state.EnsureLoadedAsync();

        Assert.Equal(new[] { "/", "/bills", "/tables", "/orders" }, state.FrequentItems().Select(item => item.Href));
        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/settings");
    }

    [Fact]
    public async Task Frequent_items_fall_back_to_whatever_the_user_may_see()
    {
        var (state, session, _, _) = Create();
        session.Permissions.UnionWith([PosPermission.ReportsHistory, PosPermission.CashLedgerView]);
        await state.EnsureLoadedAsync();

        Assert.Equal(new[] { "/history", "/cash-ledger" }, state.FrequentItems().Select(item => item.Href));
    }

    [Fact]
    public async Task A_disabled_optional_feature_disappears_from_every_view()
    {
        var (state, session, settings, _) = Create();
        session.Permissions.UnionWith([PosPermission.SalesAccess, PosPermission.DiningManage]);
        settings.Features = new FeatureToggleSettings { DiningEnabled = false };
        await state.EnsureLoadedAsync();

        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/tables");
        Assert.DoesNotContain(state.FrequentItems(), item => item.Href == "/tables");
    }

    [Fact]
    public async Task Unreadable_licence_fails_closed_for_paid_modules_but_keeps_recovery_pages()
    {
        var (state, session, _, license) = Create();
        license.Failure = new InvalidDataException("tampered");
        session.Permissions.UnionWith([PosPermission.SalesAccess, PosPermission.SettingsManage]);
        await state.EnsureLoadedAsync();

        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/");
        Assert.Contains(state.VisibleItems(), item => item.Href == "/settings");
    }

    [Fact]
    public async Task A_licence_change_hides_paid_modules_until_the_new_entitlement_is_read()
    {
        var (state, session, _, license) = Create();
        session.Permissions.Add(PosPermission.SalesAccess);
        await state.EnsureLoadedAsync();
        Assert.Contains(state.VisibleItems(), item => item.Href == "/");

        var reloaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        state.Changed += () => reloaded.TrySetResult();
        license.Status = new LicenseStatus(LicenseState.Invalid, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0, "invalid");
        license.Raise();

        await reloaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/");
    }

    [Fact]
    public async Task An_older_slow_load_never_overwrites_a_newer_entitlement()
    {
        var (state, session, settings, license) = Create();
        session.Permissions.Add(PosPermission.SalesAccess);
        settings.Gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = state.EnsureLoadedAsync();                    // generation 1 waits on the settings gate
        license.Status = new LicenseStatus(LicenseState.Invalid, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0, "invalid");
        license.Raise();                                          // generation 2 supersedes it
        settings.Gate.SetResult();
        await first;
        await Task.Delay(100);

        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/");
    }

    [Fact]
    public async Task Lan_client_only_ever_shows_the_sales_home_even_with_every_permission()
    {
        var session = new FakeSession();
        foreach (var permission in Enum.GetValues<PosPermission>()) session.Permissions.Add(permission);
        Services.AddSingleton<IPosSession>(session);
        Services.AddSingleton<ISettingsStore>(new FakeSettings());
        Services.AddSingleton<ILicenseStatusSource>(new FakeLicenseSource());
        Services.AddSingleton<IPosAppRuntime>(new Runtime(PosAppRole.LanClient));
        Services.AddScoped<PosNavigationState>();
        var state = Services.GetRequiredService<PosNavigationState>();
        await state.EnsureLoadedAsync();

        Assert.Equal(new[] { "/" }, state.VisibleItems().Select(item => item.Href));
    }

    [Fact]
    public async Task Active_item_follows_the_current_url_and_launcher_owns_everything_else()
    {
        var (state, session, _, _) = Create();
        session.Permissions.UnionWith([PosPermission.SalesAccess, PosPermission.SettingsManage]);
        await state.EnsureLoadedAsync();
        var nav = Services.GetRequiredService<NavigationManager>();
        var frequent = state.FrequentItems();

        nav.NavigateTo("/bills");
        Assert.True(state.IsActive(frequent.Single(item => item.Href == "/bills")));
        Assert.False(state.IsActive(frequent.Single(item => item.Href == "/")));
        Assert.False(state.IsOutside(frequent));

        nav.NavigateTo("/settings");
        Assert.True(state.IsOutside(frequent));

        nav.NavigateTo("/functions");
        Assert.True(state.IsOutside(frequent));
    }

    [Fact]
    public async Task Disposed_state_stops_listening_to_navigation_auth_and_licence()
    {
        var (state, session, _, license) = Create();
        session.Permissions.Add(PosPermission.SalesAccess);
        await state.EnsureLoadedAsync();
        var changes = 0;
        state.Changed += () => Interlocked.Increment(ref changes);

        state.Dispose();
        session.RaiseChanged();
        license.Raise();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/orders");
        await Task.Delay(100);

        Assert.Equal(0, changes);
    }
}
