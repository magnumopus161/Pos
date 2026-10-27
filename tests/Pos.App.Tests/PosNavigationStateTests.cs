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
        public UserAccount? UserOverride { get; set; }
        public UserAccount? User => UserOverride;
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
        public int Reads { get; private set; }
        public FeatureToggleSettings Features { get; set; } = new();
        /// <summary>Optional per-read result (1-based read number), used to tell stale loads from newer ones.</summary>
        public Func<int, FeatureToggleSettings>? PerRead { get; set; }
        public Exception? Failure { get; set; }
        public TaskCompletionSource? Gate { get; set; }
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public async Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync()
        {
            var read = ++Reads;
            var gate = Gate;
            if (gate is not null) await gate.Task;
            if (Failure is not null) throw Failure;
            return PerRead?.Invoke(read) ?? Features;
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

    // Licence enforcement removed (owner decision 2026-10-26): a missing, unreadable, invalid or
    // changing licence snapshot never hides a permitted route; permissions and feature toggles still do.
    [Fact]
    public async Task Nothing_optional_is_visible_before_the_first_load_and_licence_never_hides_core_routes()
    {
        var (state, session, _, _) = Create();
        session.Permissions.UnionWith([PosPermission.SalesAccess, PosPermission.DiningManage, PosPermission.ReportsOrders]);

        // Before the first settings read, toggle-dependent modules are treated as OFF; the missing
        // licence snapshot no longer hides toggle-independent permitted routes.
        Assert.False(state.IsLoaded);
        Assert.Contains(state.VisibleItems(), item => item.Href == "/");
        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/tables");
        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/orders");
        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/settings");

        await state.EnsureLoadedAsync();

        Assert.True(state.IsLoaded);
        Assert.Contains(state.VisibleItems(), item => item.Href == "/");
        Assert.Contains(state.VisibleItems(), item => item.Href == "/tables");
        Assert.Contains(state.VisibleItems(), item => item.Href == "/orders");
        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/settings");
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
    public async Task Unreadable_licence_never_hides_permitted_routes_or_recovery_pages()
    {
        var (state, session, _, license) = Create();
        license.Failure = new InvalidDataException("tampered");
        session.Permissions.UnionWith([PosPermission.SalesAccess, PosPermission.SettingsManage]);
        await state.EnsureLoadedAsync();

        Assert.True(state.IsLoaded);
        Assert.Contains(state.VisibleItems(), item => item.Href == "/");
        Assert.Contains(state.VisibleItems(), item => item.Href == "/settings");
    }

    [Fact]
    public async Task A_licence_change_reloads_navigation_without_hiding_permitted_routes()
    {
        var (state, session, settings, license) = Create();
        session.Permissions.Add(PosPermission.SalesAccess);
        await state.EnsureLoadedAsync();
        Assert.Contains(state.VisibleItems(), item => item.Href == "/");
        var reads = settings.Reads;

        var reloaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        state.Changed += () => { if (state.IsLoaded) reloaded.TrySetResult(); };
        license.Status = new LicenseStatus(LicenseState.Invalid, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0, "invalid");
        license.Raise();

        await reloaded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(settings.Reads > reads);
        Assert.Contains(state.VisibleItems(), item => item.Href == "/");
    }

    [Fact]
    public async Task An_older_slow_load_never_overwrites_a_newer_snapshot()
    {
        var (state, session, settings, license) = Create();
        session.Permissions.UnionWith([PosPermission.SalesAccess, PosPermission.DiningManage]);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        // Read 1 (the slow, stale load) would hide tables; read 2 (the newer load) shows them.
        settings.PerRead = read => read == 1 ? new FeatureToggleSettings { DiningEnabled = false } : new FeatureToggleSettings();
        settings.Gate = gate;
        var first = state.EnsureLoadedAsync();                    // generation 1 waits on the settings gate
        settings.Gate = null;
        license.Raise();                                          // generation 2 supersedes it and completes first
        await state.EnsureLoadedAsync();
        Assert.Contains(state.VisibleItems(), item => item.Href == "/tables");
        gate.SetResult();
        await first;
        await Task.Delay(100);

        Assert.True(state.IsLoaded);
        Assert.Contains(state.VisibleItems(), item => item.Href == "/tables");
    }

    [Fact]
    public async Task Lan_client_shows_exactly_the_server_navigation_for_the_same_account()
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

        // The Server computes navigation from the same three inputs; the deployment role is not one of them.
        var expected = PosNavigationCatalog.Items
            .Where(item => PosNavigationCatalog.CanSee(item, session.HasPermission, new FeatureToggleSettings(), FakeLicenseSource.Active()))
            .Select(item => item.Href).ToArray();
        Assert.Equal(expected, state.VisibleItems().Select(item => item.Href));
        Assert.Contains("/settings", expected);
        Assert.Contains("/users", expected);
    }

    [Fact]
    public async Task Shell_consumers_join_one_pending_load()
    {
        var (state, session, settings, _) = Create();
        session.Permissions.Add(PosPermission.SalesAccess);
        settings.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = new[] { state.EnsureLoadedAsync(), state.EnsureLoadedAsync(), state.EnsureLoadedAsync() };
        var reads = settings.Reads;
        settings.Gate.SetResult();
        await Task.WhenAll(loads);
        Assert.Equal(1, reads);
        Assert.True(state.IsLoaded);
    }

    [Fact]
    public async Task License_invalidation_notifies_immediately_and_keeps_permitted_links_visible()
    {
        var (state, session, settings, license) = Create();
        session.Permissions.Add(PosPermission.SalesAccess);
        await state.EnsureLoadedAsync();
        Assert.Contains(state.VisibleItems(), item => item.Href == "/");
        settings.Gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var notifications = 0;
        var hiddenInAnyNotification = false;
        state.Changed += () =>
        {
            notifications++;
            hiddenInAnyNotification |= !state.VisibleItems().Any(item => item.Href == "/");
        };
        license.Status = new(LicenseState.Invalid, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0, "invalid");
        license.Raise();
        var notifiedBeforeReloadFinished = notifications > 0;
        settings.Gate.SetResult();
        await state.EnsureLoadedAsync();
        Assert.True(notifiedBeforeReloadFinished, "The shell must be told about a licence change immediately.");
        Assert.False(hiddenInAnyNotification, "Licence state must never hide a permitted route.");
        Assert.Contains(state.VisibleItems(), item => item.Href == "/");
    }

    [Fact]
    public async Task Navigation_notifies_the_active_route_without_re_reading_entitlement()
    {
        var (state, session, settings, _) = Create();
        session.Permissions.Add(PosPermission.SalesAccess);
        await state.EnsureLoadedAsync();
        var reads = settings.Reads;
        var notices = new List<bool>();
        state.Changed += () => notices.Add(state.IsActive("bills", exact: false));

        Services.GetRequiredService<NavigationManager>().NavigateTo("/bills");

        // Active route is computed from the navigation manager. Re-reading a signed licence and
        // settings here would contend with the route admission checking the same storage, so the
        // old page would stay on screen with the new URL while that read is queued.
        Assert.Contains(true, notices);
        Assert.Equal(reads, settings.Reads);
        Assert.True(state.IsLoaded);
    }

    [Fact]
    public async Task Repeated_auth_notifications_for_the_same_identity_do_not_reload_entitlements()
    {
        var (state, session, settings, _) = Create();
        await state.EnsureLoadedAsync();
        var reads = settings.Reads;
        var notices = 0;
        state.Changed += () => notices++;

        session.RaiseChanged();
        session.RaiseChanged();
        session.RaiseChanged();

        Assert.Equal(reads, settings.Reads);
        Assert.Equal(0, notices);
    }

    [Fact]
    public async Task A_real_actor_or_shift_change_reloads_entitlements()
    {
        var (state, session, settings, _) = Create();
        await state.EnsureLoadedAsync();
        var reads = settings.Reads;
        session.UserOverride = new UserAccount("u2", "cashier-e2e", "CASHIER-E2E", "Thu ngân E2E",
            AccessPolicy.CashierRoleId, "Thu ngân", true, "hash", new HashSet<PosPermission> { PosPermission.SalesAccess },
            true, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

        session.RaiseChanged();
        await state.EnsureLoadedAsync();

        Assert.True(settings.Reads > reads);
    }

    [Fact]
    public async Task Permission_revocation_for_the_same_actor_notifies_navigation()
    {
        var (state, session, _, _) = Create();
        session.Permissions.Add(PosPermission.SettingsManage);
        session.RaiseChanged();
        await state.EnsureLoadedAsync();
        Assert.Contains(state.VisibleItems(), item => item.Href == "/settings");
        var notices = 0;
        state.Changed += () => notices++;

        session.Permissions.Remove(PosPermission.SettingsManage);
        session.RaiseChanged();
        await state.EnsureLoadedAsync();

        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/settings");
        Assert.True(notices > 0);
    }

    [Fact]
    public async Task A_saved_feature_toggle_refreshes_navigation_without_waiting_for_a_navigation()
    {
        var (state, session, settings, _) = Create();
        session.Permissions.UnionWith([PosPermission.SalesAccess, PosPermission.DiningManage]);
        await state.EnsureLoadedAsync();
        Assert.Contains(state.VisibleItems(), item => item.Href == "/tables");

        // The settings page explicitly invalidates this snapshot after save; identity stays the same.
        settings.Features = new FeatureToggleSettings { DiningEnabled = false };
        await state.RefreshFeatureVisibilityAsync();

        Assert.DoesNotContain(state.VisibleItems(), item => item.Href == "/tables");
        Assert.DoesNotContain(state.FrequentItems(), item => item.Href == "/tables");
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
