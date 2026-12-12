using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// "Thiết bị phục vụ" (Server pairs waiter phones) and "Kết nối máy chủ LAN" (Client joins a server) looked like two
/// copies of one feature because both were offered on every machine. Only the entry the current role can use is shown,
/// and opening the wrong one explains itself instead of rendering a dead page.
/// </summary>
public sealed class UnoLanNavigationRoleTests
{
    [Theory]
    [InlineData("/waiter-devices", PosAppRole.Local, true)]
    [InlineData("/waiter-devices", PosAppRole.LanServer, true)]
    [InlineData("/waiter-devices", PosAppRole.LanClient, false)]
    [InlineData("/connect-server", PosAppRole.Local, false)]
    [InlineData("/connect-server", PosAppRole.LanServer, false)]
    [InlineData("/connect-server", PosAppRole.LanClient, true)]
    [InlineData("/settings", PosAppRole.LanClient, true)]
    public void Lan_entries_belong_to_one_role(string href, PosAppRole role, bool expected)
        => Assert.Equal(expected, NavigationCoordinator.IsHrefAllowedOnRole(href, role));

    [Fact]
    public void Catalog_marks_each_lan_entry_with_its_role()
    {
        var waiters = NavigationCoordinator.Catalog.Single(d => d.Href == "/waiter-devices");
        var client = NavigationCoordinator.Catalog.Single(d => d.Href == "/connect-server");

        Assert.True(waiters.ServerRolesOnly);
        Assert.False(waiters.ClientRolesOnly);
        Assert.True(client.ClientRolesOnly);
        Assert.False(client.ServerRolesOnly);
    }

    [Theory]
    [InlineData(PosAppRole.Local)]
    [InlineData(PosAppRole.LanServer)]
    public async Task Server_machine_never_lists_the_client_join(PosAppRole role)
    {
        await using var fixture = await Fixture.CreateAsync(role).ConfigureAwait(false);

        var destinations = await fixture.Nav.GetVisibleDestinationsAsync().ConfigureAwait(false);

        Assert.DoesNotContain(destinations, d => d.Href == "/connect-server");
    }

    [Fact]
    public void Opening_the_client_join_on_a_server_explains_itself()
    {
        var nav = Fixture.BuildNavigation(PosAppRole.LanServer);
        NavigationChangedEventArgs? last = null;
        nav.Navigated += (_, e) => last = e;

        Assert.Equal(PosRoute.AccessDenied, nav.ResolveAndNavigateAsync("/connect-server").GetAwaiter().GetResult());

        Assert.NotNull(last);
        Assert.Equal("Máy này là máy chủ LAN", last!.Title);
        Assert.Contains("Thiết bị phục vụ", last.Message, StringComparison.Ordinal);
    }

    /// <summary>Navigation with an authenticated, open-shift session, without a live LAN server.</summary>
    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string _dir;
        private readonly ServiceProvider _services;

        private Fixture(string dir, ServiceProvider services, NavigationCoordinator nav, IPosSession session)
        {
            _dir = dir;
            _services = services;
            Nav = nav;
            Session = session;
        }

        public NavigationCoordinator Nav { get; }
        public IPosSession Session { get; }

        public static NavigationCoordinator BuildNavigation(PosAppRole role)
        {
            var services = new ServiceCollection();
            services.AddPosUnoServices(new PosUnoRuntimeOptions(AcquireAuthorityLease: false, CommandLineArgs: [], Role: role));
            return services.BuildServiceProvider().GetRequiredService<NavigationCoordinator>();
        }

        public static async Task<Fixture> CreateAsync(PosAppRole role)
        {
            var dir = Path.Combine(Path.GetTempPath(), "pos-uno-lan-nav-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            var services = new ServiceCollection();
            services.AddPosUnoServices(new PosUnoRuntimeOptions(
                DataDirectoryOverride: dir,
                AcquireAuthorityLease: false,
                CommandLineArgs: [],
                Role: role));
            var provider = services.BuildServiceProvider();
            var auth = provider.GetRequiredService<IPosSession>();
            await auth.SetupAdministratorAsync("Quản trị", "admin", "secret123").ConfigureAwait(false);
            await auth.LoginAsync("admin", "secret123").ConfigureAwait(false);
            var settings = provider.GetRequiredService<ISettingsStore>();
            var templates = await settings.GetWorkShiftTemplatesAsync().ConfigureAwait(false);
            await auth.OpenShiftAsync(templates[0], 0L).ConfigureAwait(false);
            return new Fixture(dir, provider, provider.GetRequiredService<NavigationCoordinator>(), auth);
        }

        public async ValueTask DisposeAsync()
        {
            await _services.DisposeAsync().ConfigureAwait(false);
            try { Directory.Delete(_dir, recursive: true); } catch { /* file lock race */ }
        }
    }
}
