namespace Pos.App;

public partial class App : Application
{
	private readonly BackupScheduler _backupScheduler;
	private readonly SelfOrderLanHost _selfOrderLanHost;
	private readonly Pos.Core.CloudSyncCoordinator _cloudSync;

	public App(BackupScheduler backupScheduler, SelfOrderLanHost selfOrderLanHost, Pos.Core.CloudSyncCoordinator cloudSync)
	{
		_backupScheduler = backupScheduler;
		_selfOrderLanHost = selfOrderLanHost;
		_cloudSync = cloudSync;
		InitializeComponent();
		_ = _selfOrderLanHost.StartAsync();
		_cloudSync.Start();
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
		var window = new Window(new MainPage()) { Title = "POS" };

		// MAUI Windows mặc định mở cửa sổ ~366x236 — quá nhỏ cho màn hình thu ngân.
		// ponytail: kích thước cứng; đổi sang maximize khi biết cấu hình máy quầy thật.
#if WINDOWS
		window.Width = 1440;
		window.Height = 900;
		window.MinimumWidth = 1100;
		window.MinimumHeight = 700;
#endif

		return window;
	}
}
