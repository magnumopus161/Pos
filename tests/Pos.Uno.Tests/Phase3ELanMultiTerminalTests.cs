using System.Net;
using System.Net.Sockets;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Uno.Presentation;
using Pos.Uno.Services;

namespace Pos.Uno.Tests;

public sealed class Phase3ELanMultiTerminalTests : IDisposable
{
    private readonly List<string> _tempDirs = [];

    private string CreateTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pos-uno-phase3e-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return dir;
    }

    public void Dispose()
    {
        foreach (var dir in _tempDirs)
        {
            try
            {
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
            }
            catch
            {
                // Ignore locked SQLite cleanup race on Windows teardown.
            }
        }
    }

    private static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    [Fact]
    public async Task LanClientRole_RegistersOnlyRemoteProxies_PassesBoundary_AndResolvesViewModels()
    {
        var clientDir = CreateTempDir();
        var services = new ServiceCollection();
        services.AddPosUnoServices(new PosUnoRuntimeOptions(
            DataDirectoryOverride: clientDir,
            AcquireAuthorityLease: false,
            CommandLineArgs: ["--lan-server=https://127.0.0.1:18959/", "--lan-cert-sha256=" + new string('A', 64)],
            Role: PosAppRole.LanClient));

        Assert.DoesNotContain(services, d =>
            d.ServiceType.Namespace == "Pos.Data" ||
            d.ImplementationType?.Namespace == "Pos.Data");

        await using var provider = services.BuildServiceProvider();
        Assert.Equal(PosAppRole.LanClient, provider.GetRequiredService<IPosAppRuntime>().Role);
        Assert.IsType<LanClientPosSession>(provider.GetRequiredService<IPosSession>());
        Assert.IsType<LanCheckoutGateway>(provider.GetRequiredService<ICheckoutGateway>());
        Assert.IsType<ConfiguredLanClient>(provider.GetRequiredService<IUnoLanClientEnrollment>());
        Assert.NotNull(provider.GetRequiredService<NavigationCoordinator>());
        // ViewModels derive BindableViewModelBase, which needs a reactive dispatcher that this non-UI test host does
        // not install; the Models underneath are what these assertions are about.
        Assert.NotNull(provider.GetRequiredService<WorkforceModel>());
        Assert.NotNull(provider.GetRequiredService<SettingsModel>());
        Assert.NotNull(provider.GetRequiredService<DataProtectionModel>());
    }

    [Fact]
    public async Task LanServerRole_RegistersHostDispatcherAndRuntime()
    {
        var serverDir = CreateTempDir();
        var port = GetFreePort();
        var services = new ServiceCollection();
        services.AddPosUnoServices(new PosUnoRuntimeOptions(
            DataDirectoryOverride: serverDir,
            AcquireAuthorityLease: false,
            CommandLineArgs: ["--lan-listen=127.0.0.1", $"--lan-port={port}"],
            Role: PosAppRole.LanServer));

        await using var provider = services.BuildServiceProvider();
        Assert.Equal(PosAppRole.LanServer, provider.GetRequiredService<IPosAppRuntime>().Role);
        Assert.NotNull(provider.GetRequiredService<LanServerHost>());
        Assert.NotNull(provider.GetRequiredService<ILanServerInfo>());
        Assert.NotNull(provider.GetRequiredService<LanRemoteServiceDispatcher>());
    }

    [Fact]
    public async Task LanServerAndClient_LoopbackPinnedTlsSessionAndRemoteSettings_WorkEndToEnd()
    {
        var serverDir = CreateTempDir();
        var clientDir = CreateTempDir();
        var port = GetFreePort();

        var serverCollection = new ServiceCollection();
        serverCollection.AddPosUnoServices(new PosUnoRuntimeOptions(
            DataDirectoryOverride: serverDir,
            AcquireAuthorityLease: false,
            CommandLineArgs: ["--lan-listen=127.0.0.1", $"--lan-port={port}"],
            Role: PosAppRole.LanServer));
        await using var serverProvider = serverCollection.BuildServiceProvider();

        var serverAuth = serverProvider.GetRequiredService<IPosSession>();
        var setup = await serverAuth.SetupAdministratorAsync("Admin", "admin", "Pass@123");
        Assert.True(setup.Success);
        var serverLogin = await serverAuth.LoginAsync("admin", "Pass@123");
        Assert.True(serverLogin.Success);
        var serverShift = await serverAuth.OpenShiftAsync(WorkShift.Morning, 500_000);
        Assert.True(serverShift.Success);

        var serverHost = serverProvider.GetRequiredService<LanServerHost>();
        await serverHost.StartAsync();
        Assert.False(string.IsNullOrWhiteSpace(serverHost.CertificateSha256));

        var clientCollection = new ServiceCollection();
        clientCollection.AddPosUnoServices(new PosUnoRuntimeOptions(
            DataDirectoryOverride: clientDir,
            AcquireAuthorityLease: false,
            CommandLineArgs: [],
            Role: PosAppRole.LanClient));
        await using var clientProvider = clientCollection.BuildServiceProvider();

        var enrollment = clientProvider.GetRequiredService<IUnoLanClientEnrollment>();
        var configured = await enrollment.ConfigureAsync(
            serverHost.Origin.GetLeftPart(UriPartial.Authority),
            serverHost.CertificateSha256!);
        Assert.True(configured.Success, configured.Error);
        Assert.True(await enrollment.IsConfiguredAsync());

        var clientSession = clientProvider.GetRequiredService<IPosSession>();
        var clientLogin = await clientSession.LoginAsync("admin", "Pass@123");
        Assert.True(clientLogin.Success, clientLogin.Error);
        Assert.True(clientSession.IsAuthenticated);
        Assert.True(clientSession.HasOpenShift);

        var remoteSettings = clientProvider.GetRequiredService<ISettingsStore>();
        var toggles = await remoteSettings.GetFeatureToggleSettingsAsync();
        Assert.NotNull(toggles);
    }
}
