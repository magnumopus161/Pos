using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.UI.Xaml;
using Pos.Core;
using Pos.Uno.Presentation;
using Pos.Uno.Services;

namespace Pos.Uno;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;
    private Window? _mainWindow;

    public App()
    {
        InitializeComponent();
    }

    public static IServiceProvider Services =>
        ((App)Current)._serviceProvider ?? throw new InvalidOperationException("Services are not initialized.");

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
#if POS_LAN_CLIENT
        var role = PosAppRole.LanClient;
#elif POS_LAN_SERVER
        var role = PosAppRole.LanServer;
#else
        var role = PosAppRole.Local;
#endif
        var collection = new ServiceCollection();
        collection.AddPosUnoServices(new PosUnoRuntimeOptions(
            AcquireAuthorityLease: role != PosAppRole.LanClient,
            CommandLineArgs: Environment.GetCommandLineArgs(),
            Role: role));
#if __ANDROID__
        collection.Replace(ServiceDescriptor.Singleton<IAppUpdatePackageLauncher, Platforms.Android.AndroidAppUpdatePackageLauncher>());
#endif
        _serviceProvider = collection.BuildServiceProvider();

        _mainWindow = new Window
        {
            Title = "ORKOI"
        };

#if WINDOWS
        if (_mainWindow.AppWindow?.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
        {
            presenter.Maximize();
        }
#endif

        var shell = new MainShellPage(_serviceProvider);
        _mainWindow.Content = shell;
        _mainWindow.Activate();

        _ = shell.InitializeAsync();
        _serviceProvider.GetRequiredService<IPosAppRuntime>().Start();
    }
}
