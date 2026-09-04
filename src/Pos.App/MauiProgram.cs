using Microsoft.Extensions.Logging;
using Pos.Data;
using Pos.Core;

namespace Pos.App;

public static class MauiProgram
{
	public const string ShopName = "Beans & Bills";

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

		// Một quầy chỉ mở một đơn tại một thời điểm, nên giỏ hàng là singleton
		// dùng chung giữa màn bán hàng và màn thanh toán.
		builder.Services.AddSingleton<Cart>();

		// Dữ liệu nằm trong thư mục app của từng máy — quầy chạy offline,
		// không có server nào ở giữa.
		var dataDir = FileSystem.AppDataDirectory;
		builder.Services.AddSingleton<IOrderStore>(
			_ => new SqliteOrderStore(Path.Combine(dataDir, "pos.db3")));
		builder.Services.AddSingleton<IReceiptPrinter>(
			_ => new FilePreviewReceiptPrinter(Path.Combine(dataDir, "receipts"), ShopName));

#if DEBUG
		builder.Services.AddBlazorWebViewDeveloperTools();
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}
}
