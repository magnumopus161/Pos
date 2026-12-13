using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Pos.Core;
using Pos.Uno.Presentation;
using Pos.Uno.Services;

namespace Pos.Uno;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;
    private Window? _mainWindow;
    private Exception? _bootstrapFailure;

    public App()
    {
        try
        {
            InitializeComponent();
        }
        catch (Exception ex)
        {
            _bootstrapFailure = ex;
            _ = TryWriteStartupCrashLog(ex);
        }
    }

    public static IServiceProvider Services =>
        ((App)Current)._serviceProvider ?? throw new InvalidOperationException("Services are not initialized.");

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        if (_bootstrapFailure is not null)
        {
            ShowFatalStartupError(_bootstrapFailure);
            return;
        }

        try
        {
            LaunchCore();
        }
        catch (Exception ex)
        {
            ShowFatalStartupError(ex);
        }
    }

    private void LaunchCore()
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
        collection.Replace(ServiceDescriptor.Singleton<IReceiptPrinter>(_ => new Platforms.Android.AndroidUsbReceiptPrinter()));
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

        InitializeShellAsync(shell);
        _serviceProvider.GetRequiredService<IPosAppRuntime>().Start();
    }

    private async void InitializeShellAsync(MainShellPage shell)
    {
        try
        {
            await shell.InitializeAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            ShowFatalStartupError(ex);
        }
    }

    private void ShowFatalStartupError(Exception exception)
    {
        var logPath = TryWriteStartupCrashLog(exception);
#if __ANDROID__
        try { Android.Util.Log.Error("ORKOI", exception.ToString()); } catch { }
#endif

        var detail = string.IsNullOrWhiteSpace(logPath)
            ? "Không thể ghi file log lỗi khởi động."
            : $"Log: {logPath}";
        var message = $"Ứng dụng gặp lỗi khi khởi tạo và không thể mở màn hình đăng nhập.{Environment.NewLine}{Environment.NewLine}{detail}{Environment.NewLine}{Environment.NewLine}{exception.Message}";

        _mainWindow ??= new Window { Title = "ORKOI" };
        _mainWindow.Content = new ScrollViewer
        {
            Content = new TextBlock
            {
                Text = message,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(20),
                IsTextSelectionEnabled = true
            }
        };
        _mainWindow.Activate();
    }

    private static string? TryWriteStartupCrashLog(Exception exception)
    {
        try
        {
            var dataDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "POS");
            Directory.CreateDirectory(dataDirectory);
            var logPath = Path.Combine(dataDirectory, "startup-crash.log");
            var payload = new StringBuilder()
                .AppendLine("==== ORKOI startup crash ====")
                .AppendLine(DateTimeOffset.Now.ToString("O"))
                .AppendLine(exception.ToString())
                .AppendLine()
                .ToString();
            File.AppendAllText(logPath, payload, Encoding.UTF8);
            return logPath;
        }
        catch
        {
            return null;
        }
    }
}
