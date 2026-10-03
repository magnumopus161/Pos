namespace Pos.App;

public partial class App : Application
{
	public App(IPosAppRuntime runtime)
	{
		InitializeComponent();
		runtime.Start();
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
