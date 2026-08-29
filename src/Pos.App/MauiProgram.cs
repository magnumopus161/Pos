using Lumeo;
using Pos.Core;
using Microsoft.Extensions.Logging;

namespace Pos.App;

public static class MauiProgram
{
	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.ConfigureFonts(fonts =>
			{
				fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
			});

		builder.Services.AddMauiBlazorWebView();
		builder.Services.AddLumeo();

		// Một quầy chỉ mở một đơn tại một thời điểm, nên giỏ hàng là singleton
		// dùng chung giữa màn bán hàng và màn thanh toán.
		builder.Services.AddSingleton<Cart>();

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
