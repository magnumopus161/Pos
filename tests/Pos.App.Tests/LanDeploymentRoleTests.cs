using System.Diagnostics;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components;
using Pos.App.Components.Layout;
using Pos.App.Components.Pages;
using Pos.Core;
using Pos.Data;
using System.Text.RegularExpressions;

namespace Pos.App.Tests;

public sealed class LanDeploymentRoleTests
{
    [Theory]
    [InlineData("Local", true)]
    [InlineData("LanServer", true)]
    [InlineData("LanClient", true)]
    [InlineData("Unknown", false)]
    public async Task Build_role_gate_fails_closed_until_composition_exists(string role, bool allowed)
    {
        var root = FindRepositoryRoot();
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                ArgumentList =
                {
                    "msbuild", "src/Pos.App/Pos.App.csproj", "-t:ValidatePosDeploymentRole",
                    "-p:TargetFramework=net10.0-windows10.0.19041.0", $"-p:PosDeploymentRole={role}", "-v:q"
                }
            }
        };
        process.Start();
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"MSBuild role check timed out for {role}.");
        }
        var diagnostic = await output + await error;
        Assert.Equal(allowed, process.ExitCode == 0);
        if (!allowed) Assert.Contains("Invalid PosDeploymentRole", diagnostic);
    }

    [Fact]
    public void Maui_bootstrap_keeps_authority_registration_in_a_separate_local_composition()
    {
        var root = Path.Combine(FindRepositoryRoot(), "src", "Pos.App");
        var bootstrap = File.ReadAllText(Path.Combine(root, "MauiProgram.cs"));
        var local = File.ReadAllText(Path.Combine(root, "MauiProgram.LocalAuthority.cs"));
        Assert.Contains("var authorityLease = RegisterLocalAuthority(builder);", bootstrap);
        Assert.Contains("authorityLease.Dispose();", bootstrap);
        Assert.DoesNotContain("LocalDatabaseAuthorityLease.Acquire", bootstrap);
        Assert.DoesNotContain("ApplyPendingRestore", bootstrap);
        Assert.DoesNotContain("new Sqlite", bootstrap);
        Assert.Contains("LocalDatabaseAuthorityLease.Acquire", local);
        Assert.Contains("catch", local);
        Assert.Contains("authorityLease.Dispose();", local);
        Assert.Contains("ApplyPendingRestore", local);
        Assert.Contains("SqliteOrderStore", local);
        Assert.Contains("WindowsProtectedCredentialStore", local);
    }

    [Fact]
    public void Lan_client_composition_is_selected_at_build_time_and_contains_no_local_authority_registration()
    {
        var app = Path.Combine(FindRepositoryRoot(), "src", "Pos.App");
        var bootstrap = File.ReadAllText(Path.Combine(app, "MauiProgram.cs"));
        var client = File.ReadAllText(Path.Combine(app, "MauiProgram.LanClient.cs"));
        Assert.Contains("#if POS_LAN_CLIENT", bootstrap);
        Assert.Contains("RegisterLanClient(builder)", bootstrap);
        Assert.Contains("LanClientServiceBoundary.Validate", client);
        Assert.DoesNotContain("RegisterLocalAuthority", client);
        Assert.DoesNotContain("Sqlite", client, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("LocalDatabaseAuthorityLease", client);
        Assert.DoesNotContain("IDataProtectionService", client);
        Assert.DoesNotContain("IDataOnboardingService", client);
        Assert.DoesNotContain("IProtectedCredentialStore", client);
        var appLifetime = File.ReadAllText(Path.Combine(app, "App.xaml.cs"));
        Assert.Contains("IPosAppRuntime", appLifetime);
        Assert.DoesNotContain("BackupScheduler", appLifetime);
        Assert.DoesNotContain("SelfOrderLanHost", appLifetime);
        Assert.DoesNotContain("CloudSyncCoordinator", appLifetime);
    }

    [Fact]
    public void Router_and_navigation_use_role_neutral_session_and_read_only_license_contracts()
    {
        var app = Path.Combine(FindRepositoryRoot(), "src", "Pos.App");
        // NavMenu delegates visibility to the shared PosNavigationState; the contracts apply to the state itself.
        var menu = File.ReadAllText(Path.Combine(app, "Components/Layout/NavMenu.razor"));
        Assert.Contains("PosNavigationState", menu);
        Assert.DoesNotContain("LocalDistributionService", menu);
        Assert.DoesNotContain("@inject AuthSession", menu);
        foreach (var relative in new[] { "Components/AppRouteView.razor", "Components/Layout/PosNavigationState.cs" })
        {
            var source = File.ReadAllText(Path.Combine(app, relative));
            Assert.DoesNotContain("LocalDistributionService", source);
            Assert.DoesNotContain("@inject AuthSession", source);
            Assert.Contains("IPosSession", source);
        }
        // Licence enforcement removed (owner decision 2026-10-26): route admission no longer reads the
        // licence at all; navigation still reads it only through the read-only status contract.
        var routeView = File.ReadAllText(Path.Combine(app, "Components/AppRouteView.razor"));
        Assert.DoesNotContain("GetLicenseStatusAsync", routeView);
        var navigationState = File.ReadAllText(Path.Combine(app, "Components/Layout/PosNavigationState.cs"));
        Assert.Contains("ILicenseStatusSource", navigationState);
        Assert.Contains("GetLicenseStatusAsync", navigationState);
        var contract = typeof(ILicenseStatusSource);
        Assert.DoesNotContain(contract.GetMethods(), method => method.Name.Contains("Import") || method.Name.Contains("Settings"));
        var composition = File.ReadAllText(Path.Combine(app, "MauiProgram.LocalAuthority.cs"));
        Assert.Contains("AddSingleton<ILicenseStatusSource>", composition);
        Assert.Contains("AddSingleton<IPosSession>", composition);
    }

    [Fact]
    public void Lan_work_tracker_classifies_every_pos_page_route()
    {
        var root = FindRepositoryRoot();
        var tracker = File.ReadAllText(Path.Combine(root, "_bmad-output", "specs", "spec-pos-lan-multidevice", "WORK-TRACKER.md"));
        var pages = Path.Combine(root, "src", "Pos.App", "Components", "Pages");
        var routes = Directory.GetFiles(pages, "*.razor", SearchOption.AllDirectories)
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), "(?m)^@page\\s+\"([^\"]+)\"")
                .Select(match => (Route: match.Groups[1].Value, File: path)))
            .ToArray();
        Assert.NotEmpty(routes);
        foreach (var (route, file) in routes)
            Assert.True(tracker.Contains('`' + route + '`', StringComparison.Ordinal),
                $"LAN inventory is missing {route} ({file})");
    }

    [Fact]
    public void Lan_inventory_requires_an_explicit_permission_on_each_operational_page()
    {
        var pages = Path.Combine(FindRepositoryRoot(), "src", "Pos.App", "Components", "Pages");
        // Authentication and recovery shell routes intentionally use AppRouteView's special checks.
        var shell = new HashSet<string>(StringComparer.Ordinal)
        {
            "/setup", "/login", "/connect-server", "/logout", "/open-shift", "/access-denied", "/not-found",
            // Mobile launcher: only an account block and links filtered by the shared navigation state;
            // AppRouteView still requires authentication and (for Server/Local) an open shift.
            "/functions"
        };
        foreach (var file in Directory.GetFiles(pages, "*.razor", SearchOption.AllDirectories))
        {
            var source = File.ReadAllText(file);
            foreach (Match route in Regex.Matches(source, "(?m)^@page\\s+\"([^\"]+)\""))
            {
                if (shell.Contains(route.Groups[1].Value)) continue;
                Assert.True(source.Contains("@attribute [RequirePermission(", StringComparison.Ordinal) ||
                    source.Contains("@attribute [RequireAnyPermission(", StringComparison.Ordinal),
                    $"Operational LAN inventory route {route.Groups[1].Value} lacks an explicit permission ({file}).");
            }
        }
    }

    [Fact]
    public void Lan_inventory_navigation_links_have_declared_page_routes()
    {
        var app = Path.Combine(FindRepositoryRoot(), "src", "Pos.App", "Components");
        var pages = Path.Combine(app, "Pages");
        var declaredRoutes = Directory.GetFiles(pages, "*.razor", SearchOption.AllDirectories)
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), "(?m)^@page\\s+\"([^\"]+)\"")
                .Select(match => match.Groups[1].Value))
            .ToHashSet(StringComparer.Ordinal);
        var navigation = File.ReadAllText(Path.Combine(app, "Layout", "PosNavigationCatalog.cs"));
        var links = Regex.Matches(navigation, "(?m)^\\s*new\\(\"[^\"]+\",\\s*\"[^\"]+\",\\s*\"([^\"]+)\"")
            .Select(match => match.Groups[1].Value).ToArray();
        Assert.NotEmpty(links);
        foreach (var link in links)
            Assert.Contains(link, declaredRoutes);
    }

    [Fact]
    public void Lan_inventory_navigation_permissions_match_page_requirements()
    {
        var app = Path.Combine(FindRepositoryRoot(), "src", "Pos.App", "Components");
        var pages = Directory.GetFiles(Path.Combine(app, "Pages"), "*.razor", SearchOption.AllDirectories)
            .Select(path => File.ReadAllText(path))
            .SelectMany(source => Regex.Matches(source, "(?m)^@page\\s+\"([^\"]+)\"")
                .Select(match => (Route: match.Groups[1].Value, Source: source)))
            .ToDictionary(entry => entry.Route, entry => entry.Source, StringComparer.Ordinal);
        var navigation = File.ReadAllText(Path.Combine(app, "Layout", "PosNavigationCatalog.cs"));
        var items = Regex.Matches(navigation,
            "(?m)^\\s*new\\(\"[^\"]+\",\\s*\"[^\"]+\",\\s*\"([^\"]+)\",[^\\r\\n]*?PosPermission\\.(\\w+)\\)");
        Assert.NotEmpty(items);
        foreach (Match item in items)
        {
            var route = item.Groups[1].Value;
            var permission = item.Groups[2].Value;
            Assert.True(pages[route].Contains($"PosPermission.{permission}", StringComparison.Ordinal),
                $"Navigation grants {permission} for {route}, but the page does not declare it; review route and menu together.");
        }
    }

    [Fact]
    public void Lan_route_inventory_classifies_every_paid_module_or_baseline_exception()
    {
        var root = FindRepositoryRoot();
        var pages = Path.Combine(root, "src", "Pos.App", "Components", "Pages");
        // Recovery/financial safety are not upsold modules; server/client availability and
        // permission are separate from this paid-module classification.
        var baseline = new HashSet<string>(StringComparer.Ordinal)
        {
            "/access-denied", "/cash-ledger", "/checkout", "/close-shift",
            "/data-onboarding", "/store-setup", "/data-protection", "/einvoices",
            "/financial-corrections", "/hardware-support", "/login", "/connect-server", "/logout",
            "/not-found", "/open-shift", "/payment-reconciliation", "/settings", "/setup", "/functions",
            "/support", "/users"
        };
        var routes = Directory.GetFiles(pages, "*.razor", SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), "(?m)^@page\\s+\"([^\"]+)\"")
                .Select(match => match.Groups[1].Value)).ToArray();
        Assert.NotEmpty(routes);
        foreach (var route in routes)
            Assert.True(SubscriptionAccess.RequiredModuleForPath(route) is not null || baseline.Contains(route),
                $"LAN route {route} has neither a paid-module mapping nor a reviewed baseline exception.");
        foreach (var route in baseline)
        {
            Assert.Contains(route, routes);
            Assert.Null(SubscriptionAccess.RequiredModuleForPath(route));
        }
    }

    [Fact]
    public void Lan_authority_adr_inventories_every_authorized_core_wrapper()
    {
        var root = FindRepositoryRoot();
        var core = Path.Combine(root, "src", "Pos.Core");
        var adr = File.ReadAllText(Path.Combine(root, "_bmad-output", "specs", "spec-pos-lan-multidevice", "ADR-001-AUTHORITY-AND-CONTRACT.md"));
        var wrappers = Directory.GetFiles(core, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"\bpublic\s+sealed\s+class\s+(Authorized\w+)")
                .Select(match => match.Groups[1].Value))
            .Distinct(StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(wrappers);
        foreach (var wrapper in wrappers)
            Assert.Contains('`' + wrapper + '`', adr);
    }

    [Fact]
    public void Client_registration_boundary_rejects_local_sqlite_and_hidden_store_factories()
    {
        var registrations = new ServiceCollection();
        registrations.AddSingleton<IOrderStore, SqliteOrderStore>();
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<LocalDataProtectionService>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<IOrderStore>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<ISettingsStore>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<LocalDatabaseAuthorityLease>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<IEnumerable<SqliteOrderStore>>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<IEnumerable<IDataProtectionService>>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<Func<IOrderStore>>(_ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => LanClientServiceBoundary.Validate(registrations));

        registrations.Clear();
        registrations.AddSingleton<Cart>();
        LanClientServiceBoundary.Validate(registrations);
    }

    [Fact]
    public void Lan_client_boundary_allows_only_configured_lan_client_alias_factories()
    {
        var registrations = new ServiceCollection();
        registrations.AddSingleton(_ => new ConfiguredLanClient([]));
        registrations.AddSingleton<ILanSessionClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        registrations.AddSingleton<ILanSessionReadClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        registrations.AddSingleton<ILanLicenseClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        registrations.AddSingleton<ILanBusinessClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        registrations.AddSingleton<ILanClientEnrollment>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        registrations.AddSingleton<ILanUnauthorizedNotifier>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        registrations.AddSingleton<ILanCheckoutPaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        registrations.AddSingleton<ILanCashPaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        registrations.AddSingleton<ILanReleasePaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        registrations.AddSingleton<ILanBillEditIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());

        LanClientServiceBoundary.Validate(registrations);
    }

    [Fact]
    public void Actual_lan_client_composition_passes_authority_boundary_with_all_current_aliases()
    {
        var builder = MauiApp.CreateBuilder();
        var method = typeof(MauiProgram).GetMethod("RegisterLanClient", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        using var registration = (IDisposable)method.Invoke(null, [builder])!;
        LanClientServiceBoundary.Validate(builder.Services);
        Assert.Contains(builder.Services, descriptor => descriptor.ServiceType == typeof(ILanCheckoutPaymentIntentStore));
        // Every shared page contract is present as a Server-executed proxy; none is a local store.
        foreach (var rule in LanRemoteServiceCatalog.Rules)
            Assert.Contains(builder.Services, descriptor => descriptor.ServiceType == rule.Contract && LanRemoteServiceRegistration.IsRemoteProxy(descriptor));
        Assert.DoesNotContain(builder.Services, descriptor => descriptor.ImplementationType?.Namespace == "Pos.Data");
    }

    [Theory]
    [InlineData("/checkout", typeof(Checkout))]
    [InlineData("/settings", typeof(Settings))]
    [InlineData("/tables", typeof(DiningManagement))]
    [InlineData("/bills", typeof(OpenBills))]
    [InlineData("/data-protection", typeof(DataProtection))]
    public async Task Lan_client_deep_links_render_the_same_shared_page_as_the_server(string route, Type page)
    {
        using var context = new BunitContext();
        var session = await SignedInLanClientSession(hasOpenShift: true);
        context.Services.AddSingleton<IPosSession>(session);
        context.Services.AddSingleton<ISettingsStore>(new AllFeaturesSettingsStore());
        context.Services.AddSingleton<ILicenseStatusSource>(new StaticLicenseStatusSource());
        context.Services.AddSingleton<IPosAppRuntime>(new TestRuntime(PosAppRole.LanClient));
        context.Services.AddSingleton<ILanClientEnrollment>(new FakeEnrollment(true));
        // The page itself is the Server's; it is stubbed because admission, not the page body, is under test.
        context.ComponentFactories.AddStub<MainLayout>(parameters => parameters.Get(x => x.Body)!);
        context.ComponentFactories.AddStub(type => type == page, "<h1>shared-page</h1>");
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(route);

        var cut = context.Render<AppRouteView>(parameters => parameters.Add(
            component => component.RouteData,
            new RouteData(page, new Dictionary<string, object?>())));

        cut.WaitForAssertion(() => Assert.Contains("shared-page", cut.Markup));
        Assert.EndsWith(route, nav.Uri);
    }

    private sealed class AllFeaturesSettingsStore : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync()
        {
            object features = new FeatureToggleSettings();
            foreach (var property in typeof(FeatureToggleSettings).GetProperties().Where(p => p.PropertyType == typeof(bool) && p.CanWrite))
                property.SetValue(features, true);
            return Task.FromResult((FeatureToggleSettings)features);
        }
    }

    [Fact]
    public async Task Lan_client_fails_closed_when_feature_policy_cannot_be_read()
    {
        using var context = new BunitContext();
        var session = await SignedInLanClientSession(hasOpenShift: true);
        context.Services.AddSingleton<IPosSession>(session);
        context.Services.AddSingleton<ISettingsStore>(new ThrowingFeatureSettingsStore());
        context.Services.AddSingleton<ILicenseStatusSource>(new StaticLicenseStatusSource());
        context.Services.AddSingleton<IPosAppRuntime>(new TestRuntime(PosAppRole.LanClient));
        context.Services.AddSingleton<ILanClientEnrollment>(new FakeEnrollment(true));
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/");

        context.Render<AppRouteView>(parameters => parameters.Add(
            component => component.RouteData,
            new RouteData(typeof(OrderScreen), new Dictionary<string, object?>())));

        Assert.EndsWith("/access-denied", nav.Uri);
    }

    [Fact]
    public async Task Lan_client_shell_session_uses_only_server_snapshots_and_fails_closed_on_revocation()
    {
        var remote = new FakeLanSessionClient
        {
            Snapshot = new LanSessionSnapshot("cashier", "Thu ngân", AccessPolicy.CashierRoleId, "Thu ngân",
                [PosPermission.SalesAccess], null, false, DateTimeOffset.UtcNow.AddMinutes(30))
        };
        var session = new LanClientPosSession(remote);
        Assert.False(await session.NeedsSetupAsync());
        Assert.False((await session.SetupAdministratorAsync("x", "user", "password")).Success);
        Assert.True((await session.LoginAsync("cashier", "password")).Success);
        Assert.True(session.IsAuthenticated);
        Assert.False(session.HasOpenShift);
        Assert.True(session.HasPermission(PosPermission.SalesAccess));
        Assert.False(session.HasPermission(PosPermission.SettingsManage));
        Assert.Equal("/", session.HomePath);
        Assert.False((await session.OpenShiftAsync(WorkShift.Morning, 0)).Success);

        session.RememberRequestedPath("/tables");
        var changed = 0;
        session.Changed += () => changed++;
        remote.RaiseUnauthorized();
        Assert.False(session.IsAuthenticated);
        Assert.False(session.HasOpenShift);
        Assert.Null(session.RequestedPath);
        Assert.True(changed > 0);

        Assert.True((await session.LoginAsync("cashier", "password")).Success);
        session.Dispose();
        remote.RaiseUnauthorized();
        Assert.True(session.IsAuthenticated);

        remote.Snapshot = null;
        await session.RefreshAsync();
        Assert.False(session.IsAuthenticated);
        Assert.False(session.HasOpenShift);

        var expectedLicense = new LicenseStatus(LicenseState.Active, DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow.AddDays(1), 7, "test", LicensedModules: [LicenseModules.Sales]);
        var licenseSource = new LanClientLicenseStatusSource(new FakeLanLicenseClient(expectedLicense));
        Assert.Equal(expectedLicense, await licenseSource.GetLicenseStatusAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            new LanClientLicenseStatusSource(new FakeLanLicenseClient(null)).GetLicenseStatusAsync());
    }

    private static async Task<LanClientPosSession> SignedInLanClientSession(bool hasOpenShift)
    {
        var remote = new FakeLanSessionClient
        {
            Snapshot = new LanSessionSnapshot("admin", "Quản trị", AccessPolicy.AdministratorRoleId, "Quản trị",
                AccessPolicy.Defaults(UserRole.Administrator).ToArray(), hasOpenShift ? "shift-1" : null,
                hasOpenShift, DateTimeOffset.UtcNow.AddMinutes(30))
        };
        var session = new LanClientPosSession(remote);
        Assert.True((await session.LoginAsync("cashier", "password")).Success);
        return session;
    }

    private sealed class FakeEnrollment(bool configured) : ILanClientEnrollment
    {
        public Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default) => Task.FromResult(configured);
        public Task<(bool Success, string? Error)> ConfigureAsync(string endpoint, string certificateSha256,
            CancellationToken cancellationToken = default) => Task.FromResult((true, (string?)null));
    }

    [Theory]
    [InlineData("/checkout", "/connect-server?returnUrl=%2Fcheckout")]
    [InlineData("/", "/connect-server?returnUrl=%2F")]
    [InlineData("/login", "/connect-server?returnUrl=%2Flogin")]
    public void Unenrolled_lan_client_is_sent_to_the_separate_pairing_screen_before_any_login_or_page(string route, string expectedEnd)
    {
        using var context = new BunitContext();
        context.Services.AddSingleton<IPosSession>(new LanClientPosSession(new FakeLanSessionClient()));
        context.Services.AddSingleton<ISettingsStore>(new ThrowingFeatureSettingsStore());
        context.Services.AddSingleton<ILicenseStatusSource>(new StaticLicenseStatusSource());
        context.Services.AddSingleton<IPosAppRuntime>(new TestRuntime(PosAppRole.LanClient));
        context.Services.AddSingleton<ILanClientEnrollment>(new FakeEnrollment(false));
        var nav = context.Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(route);

        context.Render<AppRouteView>(parameters => parameters.Add(
            component => component.RouteData,
            new RouteData(typeof(Login), new Dictionary<string, object?>())));

        Assert.EndsWith(expectedEnd, nav.Uri);
    }

    [Fact]
    public void Enrolled_lan_client_and_other_roles_cannot_open_the_pairing_screen()
    {
        foreach (var (role, enrolled) in new[] { (PosAppRole.LanClient, true), (PosAppRole.LanServer, false), (PosAppRole.Local, false) })
        {
            using var context = new BunitContext();
            context.Services.AddSingleton<IPosSession>(new LanClientPosSession(new FakeLanSessionClient()));
            context.Services.AddSingleton<ISettingsStore>(new ThrowingFeatureSettingsStore());
            context.Services.AddSingleton<ILicenseStatusSource>(new StaticLicenseStatusSource());
            context.Services.AddSingleton<IPosAppRuntime>(new TestRuntime(role));
            context.Services.AddSingleton<ILanClientEnrollment>(new FakeEnrollment(enrolled));
            var nav = context.Services.GetRequiredService<NavigationManager>();
            nav.NavigateTo("/connect-server");

            context.Render<AppRouteView>(parameters => parameters.Add(
                component => component.RouteData,
                new RouteData(typeof(ConnectServer), new Dictionary<string, object?>())));

            Assert.EndsWith("/login", nav.Uri);
        }
    }

    private sealed class TestRuntime(PosAppRole role) : IPosAppRuntime
    {
        public PosAppRole Role => role;
        public void Start() { }
    }

    private sealed class StaticLicenseStatusSource : ILicenseStatusSource
    {
        public event Action? LicenseChanged;
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) => Task.FromResult(
            new LicenseStatus(LicenseState.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), 7, "test",
                LicensedModules: LicensePlans.ProFnb.IncludedModules.ToArray()));
    }

    private sealed class ThrowingFeatureSettingsStore : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() => throw new UnauthorizedAccessException("remote policy unavailable");
    }

    private sealed class FakeLanSessionClient : ILanSessionClient, ILanUnauthorizedNotifier
    {
        public LanSessionSnapshot? Snapshot { get; set; }
        public event Action? Unauthorized;
        public void RaiseUnauthorized() => Unauthorized?.Invoke();
        public Task<bool> HealthAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> LoginAsync(string username, string password, CancellationToken cancellationToken = default) =>
            Task.FromResult(username == "cashier" && password == "password");
        public Task<LanSessionSnapshot?> SessionAsync(CancellationToken cancellationToken = default) => Task.FromResult(Snapshot);
        public Task LogoutAsync(CancellationToken cancellationToken = default) { Snapshot = null; return Task.CompletedTask; }
    }

    private sealed class FakeLanLicenseClient(LicenseStatus? status) : ILanLicenseClient
    {
        public Task<LicenseStatus?> LicenseAsync(CancellationToken cancellationToken = default) => Task.FromResult(status);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "src", "Pos.App", "Pos.App.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("POS repository root not found.");
    }
}
