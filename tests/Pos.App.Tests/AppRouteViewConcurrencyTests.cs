using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components;
using Pos.App.Components.Layout;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class AppRouteViewConcurrencyTests : BunitContext
{
    private readonly GatedSession _session = new();
    private readonly GatedSettings _settings = new();
    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public AppRouteViewConcurrencyTests()
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton<IPosSession>(_session);
        Services.AddSingleton<ISettingsStore>(_settings);
        Services.AddSingleton<IPosAppRuntime>(new ClientRuntime());
        // These races concern an already-enrolled Client; an unenrolled one is routed to pairing first.
        Services.AddSingleton<ILanClientEnrollment>(new EnrolledClient());
        Services.AddSingleton<ILicenseStatusSource>(new LicenseSource());
        // Keep real AccessDenied. A LAN Client renders the very same OrderScreen as the Server; it is
        // stubbed here because these tests are about admission ordering, not the page itself.
        ComponentFactories.AddStub<MainLayout>(parameters => parameters.Get(x => x.Body)!);
        ComponentFactories.AddStub<OrderScreen>("<h1>shared-sales</h1>");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stale_allowed_denied_policy_cannot_admit_live_sales_in_either_completion_order(bool newestFirst)
    {
        var cut = MountDenied();
        var original = cut.FindComponent<AccessDenied>().Instance;
        var stalePolicy = _settings.GateNext();
        cut.Render(p => p.Add(x => x.RouteData, Route<AccessDenied>()));
        Assert.Equal(2, _settings.Reads);

        var newRefresh = _session.GateNext();
        Navigation.NavigateTo("/");
        cut.Render(p => p.Add(x => x.RouteData, Route<OrderScreen>()));
        var salesPolicy = _settings.GateNext();
        if (newestFirst)
        {
            await cut.InvokeAsync(() => newRefresh.SetResult());
            cut.WaitForAssertion(() => Assert.Equal(3, _settings.Reads));
            await cut.InvokeAsync(() => salesPolicy.SetResult(new FeatureToggleSettings()));
            cut.WaitForAssertion(() => Assert.Contains("shared-sales", cut.Markup));
            await cut.InvokeAsync(() => stalePolicy.SetResult(new FeatureToggleSettings()));
        }
        else
        {
            await cut.InvokeAsync(() => stalePolicy.SetResult(new FeatureToggleSettings()));
            await cut.InvokeAsync(() => { });
            Assert.Same(original, cut.FindComponent<AccessDenied>().Instance);
            Assert.DoesNotContain("shared-sales", cut.Markup);
            await cut.InvokeAsync(() => newRefresh.SetResult());
            cut.WaitForAssertion(() => Assert.Equal(3, _settings.Reads));
            await cut.InvokeAsync(() => salesPolicy.SetResult(new FeatureToggleSettings()));
        }
        cut.WaitForAssertion(() => Assert.Contains("shared-sales", cut.Markup));
        // The markup marker above is the guarantee: the route renders the shared page (stubbed here), and the
        // Client-only prototype that used to substitute it no longer exists.
        Assert.False(Renderer.UnhandledException.IsCompleted);
        Assert.EndsWith("/", Navigation.Uri);
    }

    [Fact]
    public async Task Closed_shift_keeps_old_shell_until_the_current_check_routes_to_open_shift()
    {
        _session.HasOpenShift = false;
        ComponentFactories.AddStub<OpenShift>("<h1>shared-open-shift</h1>");
        Navigation.NavigateTo("/open-shift");
        var cut = Render<AppRouteView>(p => p.Add(x => x.RouteData, Route<OpenShift>()));
        cut.WaitForAssertion(() => Assert.Contains("shared-open-shift", cut.Markup));
        var stale = _session.GateNext();
        cut.Render(p => p.Add(x => x.RouteData, Route<OpenShift>()));
        var current = _session.GateNext();
        Navigation.NavigateTo("/");
        cut.Render(p => p.Add(x => x.RouteData, Route<OrderScreen>()));
        await cut.InvokeAsync(() => stale.SetResult());
        await cut.InvokeAsync(() => { });
        Assert.Contains("shared-open-shift", cut.Markup);
        Assert.EndsWith("/", Navigation.Uri);
        await cut.InvokeAsync(() => current.SetResult());
        // Same as the Server: without an open shift the shared open-shift page is used.
        cut.WaitForAssertion(() => Assert.EndsWith("/open-shift", Navigation.Uri));
        Assert.DoesNotContain("shared-sales", cut.Markup);
        Assert.False(Renderer.UnhandledException.IsCompleted);
    }

    [Fact]
    public async Task Stale_sales_policy_denial_cannot_redirect_newer_allowed_denied_route()
    {
        var cut = MountDenied();
        var stale = _settings.GateNext();
        Navigation.NavigateTo("/");
        cut.Render(p => p.Add(x => x.RouteData, Route<OrderScreen>()));
        Navigation.NavigateTo("/access-denied?new=1");
        cut.Render(p => p.Add(x => x.RouteData, Route<AccessDenied>()));
        await cut.InvokeAsync(() => stale.SetException(new UnauthorizedAccessException()));
        await cut.InvokeAsync(() => { });
        Assert.EndsWith("/access-denied?new=1", Navigation.Uri);
        Assert.Single(cut.FindComponents<AccessDenied>());
        Assert.Empty(cut.FindComponents<OrderScreen>());
        Assert.False(Renderer.UnhandledException.IsCompleted);
    }

    [Fact]
    public async Task Changed_uri_without_new_parameters_invalidates_pending_sales_policy()
    {
        var cut = MountDenied();
        var original = cut.FindComponent<AccessDenied>().Instance;
        var stale = _settings.GateNext();
        Navigation.NavigateTo("/");
        cut.Render(p => p.Add(x => x.RouteData, Route<OrderScreen>()));
        Navigation.NavigateTo("/access-denied?uri-only=1");
        await cut.InvokeAsync(() => stale.SetException(new UnauthorizedAccessException()));
        await cut.InvokeAsync(() => { });
        Assert.EndsWith("/access-denied?uri-only=1", Navigation.Uri);
        Assert.Same(original, cut.FindComponent<AccessDenied>().Instance);
        Assert.Empty(cut.FindComponents<OrderScreen>());
        Assert.False(Renderer.UnhandledException.IsCompleted);
    }

    private IRenderedComponent<AppRouteView> MountDenied()
    {
        Navigation.NavigateTo("/access-denied");
        var cut = Render<AppRouteView>(p => p.Add(x => x.RouteData, Route<AccessDenied>()));
        cut.WaitForAssertion(() => Assert.Single(cut.FindComponents<AccessDenied>()));
        return cut;
    }

    private static RouteData Route<T>() => new(typeof(T), new Dictionary<string, object?>());

    private sealed class ClientRuntime : IPosAppRuntime
    {
        public PosAppRole Role => PosAppRole.LanClient;
        public void Start() { }
    }

    private sealed class EnrolledClient : ILanClientEnrollment
    {
        public Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<(bool Success, string? Error)> ConfigureAsync(string endpoint, string certificateSha256,
            CancellationToken cancellationToken = default) => Task.FromResult<(bool, string?)>((true, null));
    }

    private sealed class LicenseSource : ILicenseStatusSource
    {
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LicenseStatus(LicenseState.Active, DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow.AddDays(1), 7, "test", LicensedModules: [LicenseModules.Sales]));
    }

    private sealed class GatedSettings : ISettingsStore
    {
        private readonly Queue<TaskCompletionSource<FeatureToggleSettings>> _gates = new();
        public int Reads { get; private set; }
        public TaskCompletionSource<FeatureToggleSettings> GateNext()
        {
            var gate = new TaskCompletionSource<FeatureToggleSettings>();
            _gates.Enqueue(gate);
            return gate;
        }
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync()
        {
            Reads++;
            return _gates.TryDequeue(out var gate) ? gate.Task : Task.FromResult(new FeatureToggleSettings());
        }
    }

    private sealed class GatedSession : IPosSession
    {
        private readonly Queue<TaskCompletionSource> _gates = new();
        public TaskCompletionSource GateNext()
        {
            var gate = new TaskCompletionSource();
            _gates.Enqueue(gate);
            return gate;
        }
        public UserAccount? User => null;
        public WorkSession? WorkSession => null;
        public bool IsAuthenticated => true;
        public bool HasOpenShift { get; set; } = true;
        public string HomePath => "/";
        public event Action? Changed { add { } remove { } }
        public Task<bool> NeedsSetupAsync() => Task.FromResult(false);
        public Task RefreshAsync() => _gates.TryDequeue(out var gate) ? gate.Task : Task.CompletedTask;
        public bool HasPermission(PosPermission permission) => true;
        public void RememberRequestedPath(string path) { }
        public string TakeDestination() => "/";
        public void Logout() { }
        public Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password) => throw new NotSupportedException();
        public Task<(bool Success, string? Error)> LoginAsync(string username, string password) => throw new NotSupportedException();
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash, DateOnly? businessDate = null) => throw new NotSupportedException();
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null) => throw new NotSupportedException();
    }
}
