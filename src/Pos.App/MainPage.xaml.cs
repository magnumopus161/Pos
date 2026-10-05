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
#if ANDROID
		// Android 15 draws the MAUI window edge-to-edge. Keep the BlazorWebView
		// below system status/navigation bars rather than painting controls under them.
		SafeAreaEdges = new Microsoft.Maui.SafeAreaEdges(Microsoft.Maui.SafeAreaRegions.Container);
#endif
	}
}
