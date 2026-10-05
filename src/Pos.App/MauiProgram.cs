#if WINDOWS
using BlazorHybrid.TitleBarKit;
#endif
using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using Pos.Data;
using Pos.Core;
#if WINDOWS
using Microsoft.UI.Windowing;
#endif

namespace Pos.App;

public static partial class MauiProgram
{
	public const string ShopName = "Beans & Bills";

	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder.UseMauiApp<App>();
#if WINDOWS
		builder.UseBlazorHybridTitleBar(options => options.UseNativeWindowControls = false);
#endif
		builder.ConfigureLifecycleEvents(events =>
			{
#if WINDOWS
				events.AddWindows(windows => windows.OnWindowCreated(window =>
				{
					if (window.AppWindow.Presenter is OverlappedPresenter presenter)
						presenter.Maximize();
				}));
#endif
			})
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});

		builder.Services.AddMauiBlazorWebView();

		// Một quầy chỉ mở một đơn tại một thời điểm, nên giỏ hàng là singleton
		// dùng chung giữa màn bán hàng và màn thanh toán.
		builder.Services.AddSingleton<Cart>();

		// One loaded view of navigation visibility for the sidebar, the mobile bottom bar and the launcher.
		builder.Services.AddScoped<Components.Layout.PosNavigationState>();

#if POS_LAN_CLIENT
		var authorityLease = RegisterLanClient(builder);
#else
		var authorityLease = RegisterLocalAuthority(builder);
#if POS_LAN_SERVER
		RegisterLanServer(builder);
#endif
#endif

#if DEBUG && WINDOWS
		// Keep debug logging, but do not register BlazorWebView developer tools by default.
		// WebView2 DevTools can auto-open or leave stale renderers during rapid UAT/test navigation.
		builder.Logging.AddDebug();
#endif

		try { return builder.Build(); }
		catch
		{
			authorityLease.Dispose();
			throw;
		}
	}


}
