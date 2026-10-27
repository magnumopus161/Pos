namespace Pos.App;

public partial class MainPage : ContentPage
{
	public MainPage()
	{
		InitializeComponent();
#if POS_TAILWIND3_PREVIEW
		// Default v3 host; PosTailwind3Preview=false selects the v4 rollback host.
		blazorWebView.HostPage = "wwwroot/index.v3.html";
#endif
#if DEBUG && WINDOWS
		// Enable WebView2's built-in F12 / Ctrl+Shift+I shortcuts for local debugging,
		// without registering services that automatically open a DevTools window.
		blazorWebView.BlazorWebViewInitialized += (_, args) =>
		{
			var core = args.WebView.CoreWebView2;
			core.Settings.AreDevToolsEnabled = true;
			core.Settings.AreBrowserAcceleratorKeysEnabled = true;
			if (Environment.GetCommandLineArgs().Contains("--open-devtools", StringComparer.OrdinalIgnoreCase))
			{
				// Wait until navigation completes, then leave initialization before invoking
				// native DevTools. Never open a second native window during WebView setup.
				var opened = false;
				core.NavigationCompleted += (_, _) =>
				{
					if (opened) return;
					opened = true;
					args.WebView.DispatcherQueue.TryEnqueue(() => core.OpenDevToolsWindow());
				};
			}
		};
#endif
#if ANDROID
		// Android 15 draws the MAUI window edge-to-edge. Keep the BlazorWebView
		// below system status/navigation bars rather than painting controls under them.
		SafeAreaEdges = new Microsoft.Maui.SafeAreaEdges(Microsoft.Maui.SafeAreaRegions.Container);
		blazorWebView.BlazorWebViewInitialized += (_, args) =>
		{
			// The POS ships a compact-density design (12px labels, 14px controls) measured at a
			// 320–430dp phone viewport. Android multiplies every font by the OS font scale
			// (Settings → Display → Font size; measured 1.54× on a V2134) while the layout width
			// stays unchanged, which overflows shift buttons, preset chips and tables — the
			// screens become unusable ("rối"). Pin TextZoom to 100 so the app renders the design
			// as authored regardless of the OS font scale. Revisit if an accessibility
			// requirement asks for operator-selectable text scaling.
			args.WebView.Settings.TextZoom = 100;
		};
#endif
	}
}
