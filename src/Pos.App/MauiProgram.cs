using BlazorHybrid.TitleBarKit;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.LifecycleEvents;
using Pos.Data;
using Pos.Core;
#if WINDOWS
using Microsoft.UI.Windowing;
#endif

namespace Pos.App;

public static class MauiProgram
{
	public const string ShopName = "Beans & Bills";

	public static MauiApp CreateMauiApp()
	{
		var builder = MauiApp.CreateBuilder();
		builder
			.UseMauiApp<App>()
			.UseBlazorHybridTitleBar(options => options.UseNativeWindowControls = false)
			.ConfigureLifecycleEvents(events =>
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

		// Dữ liệu nằm trong thư mục app của từng máy — quầy chạy offline,
		// không có server nào ở giữa.
		var dataDir = ResolveDataDirectory();
		var databasePath = Path.Combine(dataDir, "pos.db3");
		builder.Services.AddSingleton(_ => new StartupReadinessMarker(dataDir, AppInfo.Current.VersionString,
			int.TryParse(AppInfo.Current.BuildString, out var readinessBuild) ? readinessBuild : 0));
		LocalDataProtectionService.ApplyPendingRestore(dataDir, databasePath);
		var safetyMarker = Path.Combine(dataDir, $".schema-{LocalDataProtectionService.CurrentSchemaVersion}-prepared");
		if (File.Exists(databasePath) && !File.Exists(safetyMarker))
		{
			var safety = StartupSafetyGuard.Prepare(dataDir, databasePath, LocalDataProtectionService.CurrentSchemaVersion);
			if (safety.State == StartupSafetyState.Blocked) throw new InvalidOperationException(safety.Message);
			File.WriteAllText(safetyMarker, safety.CheckedAt.ToString("O"));
		}
		builder.Services.AddSingleton(sp => new SqliteOrderStore(databasePath, licenseStatus: async () =>
            (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License));
		builder.Services.AddSingleton<ICartRecoveryStore>(_ => new SqliteCartRecoveryStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteReceiptInvoiceStore(databasePath));
		builder.Services.AddSingleton<IReceiptCompletionStore>(sp => sp.GetRequiredService<SqliteReceiptInvoiceStore>());
		builder.Services.AddSingleton(_ => new SqliteSettingsStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteProductStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteCategoryStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteOptionGroupStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteProductOptionAssignmentStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteComboStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteCustomerStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteCustomerTierStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteCouponStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteLoyaltyLedger(databasePath));
		builder.Services.AddSingleton(_ => new SqlitePromotionStore(databasePath));
		builder.Services.AddSingleton(_ => new SqlitePricingStore(databasePath));
		builder.Services.AddSingleton<IPricingStore>(sp => new SubscriptionPricingStore(sp.GetRequiredService<SqlitePricingStore>(), sp.GetRequiredService<ISubscriptionWriteAccess>()));
		builder.Services.AddSingleton<IWorkforceStore>(_ => new SqliteWorkforceStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteDiscountAuditStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteInventoryStore(databasePath));
		builder.Services.AddSingleton<ICloudSyncOutbox>(_ => new SqliteCloudSyncStore(databasePath));
		builder.Services.AddSingleton<ICashLedgerStore>(_ => new SqliteCashLedgerStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteCashDrawerEventStore(databasePath));
		builder.Services.AddSingleton<ICashDrawerEventStore>(sp => new AuthorizedCashDrawerEventStore(
			sp.GetRequiredService<SqliteCashDrawerEventStore>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<IFinancialCorrectionStore>(_ => new SqliteFinancialCorrectionStore(databasePath));
		builder.Services.AddSingleton<IEInvoiceOperationsStore>(_ => new SqliteEInvoiceOperationsStore(databasePath));
		builder.Services.AddSingleton<IDataProtectionService>(sp => new LocalDataProtectionService(dataDir, databasePath, sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<IDataOnboardingService>(sp => new SqliteDataOnboardingService(
			databasePath, dataDir, sp.GetRequiredService<AuthSession>(), sp.GetRequiredService<SqliteSettingsStore>()));
		builder.Services.AddSingleton<BackupScheduler>();
		builder.Services.AddSingleton<ISubscriptionWriteAccess>(sp => new SubscriptionWriteAccess(async ct =>
			(await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync(ct)).License));
		builder.Services.AddSingleton<ICustomerStore>(sp =>
			new AuthorizedCustomerStore(sp.GetRequiredService<SqliteCustomerStore>(), sp.GetRequiredService<AuthSession>(),
				sp.GetRequiredService<ISubscriptionWriteAccess>()));
		builder.Services.AddSingleton<ICustomerTierStore>(sp => sp.GetRequiredService<SqliteCustomerTierStore>());
		builder.Services.AddSingleton<ICouponStore>(sp => new SubscriptionCouponStore(sp.GetRequiredService<SqliteCouponStore>(), sp.GetRequiredService<ISubscriptionWriteAccess>()));
		builder.Services.AddSingleton<IPromotionStore>(sp => new SubscriptionPromotionStore(sp.GetRequiredService<SqlitePromotionStore>(), sp.GetRequiredService<ISubscriptionWriteAccess>()));
		builder.Services.AddSingleton<IDiscountAuditStore>(sp => sp.GetRequiredService<SqliteDiscountAuditStore>());
		builder.Services.AddSingleton<ILoyaltyBalanceReader>(sp => sp.GetRequiredService<SqliteLoyaltyLedger>());
		builder.Services.AddSingleton<ILoyaltyLedgerStore>(sp => new SubscriptionLoyaltyStore(sp.GetRequiredService<SqliteLoyaltyLedger>(), sp.GetRequiredService<ISubscriptionWriteAccess>()));
		builder.Services.AddSingleton<IInventoryStore>(sp => new AuthorizedInventoryStore(sp.GetRequiredService<SqliteInventoryStore>(), sp.GetRequiredService<AuthSession>(), sp.GetRequiredService<ISubscriptionWriteAccess>()));
		builder.Services.AddSingleton<CustomerLookupService>();
		builder.Services.AddSingleton<CustomerPurchaseHistoryService>();
		builder.Services.AddSingleton<CouponService>();
		builder.Services.AddSingleton<PromotionEvaluationService>();
		builder.Services.AddSingleton<ManagerApprovalService>();
		builder.Services.AddSingleton<ICashLedgerService, CashLedgerService>();
		builder.Services.AddSingleton<IFinancialCorrectionService, FinancialCorrectionService>();
		builder.Services.AddSingleton(_ => new SqliteUserStore(databasePath));
		builder.Services.AddSingleton<IUserStore>(sp => sp.GetRequiredService<SqliteUserStore>());
		builder.Services.AddSingleton<IRoleStore>(sp => sp.GetRequiredService<SqliteUserStore>());
		builder.Services.AddSingleton(_ => new SqliteWorkSessionStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteDiningTableStore(databasePath));
		builder.Services.AddSingleton(_ => new SqliteSelfOrderStore(databasePath));
		builder.Services.AddSingleton<ISelfOrderStore>(sp => sp.GetRequiredService<SqliteSelfOrderStore>());
		builder.Services.AddSingleton(_ => new SqliteOnlineOrderStore(databasePath));
		builder.Services.AddSingleton<IOnlineOrderStore>(sp => sp.GetRequiredService<SqliteOnlineOrderStore>());
		builder.Services.AddSingleton(_ => new SqliteWaiterStore(databasePath));
		builder.Services.AddSingleton<IWaiterDeviceStore>(sp => sp.GetRequiredService<SqliteWaiterStore>());
		builder.Services.AddSingleton<IReservationStore>(_ => new SqliteReservationStore(databasePath));
		builder.Services.AddSingleton<IReservationService, ReservationService>();
		builder.Services.AddSingleton(_ => new SqliteOpenBillStore(databasePath));
		builder.Services.AddSingleton<IOpenBillStore>(sp => new AuthorizedOpenBillStore(sp.GetRequiredService<SqliteOpenBillStore>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<OpenBillWorkspace>();
		builder.Services.AddSingleton(_ => new SqliteKitchenTicketStore(databasePath));
		builder.Services.AddSingleton(sp => new SelfOrderService(
			sp.GetRequiredService<SqliteSelfOrderStore>(), sp.GetRequiredService<SqliteDiningTableStore>(),
			sp.GetRequiredService<SqliteProductStore>(), sp.GetRequiredService<SqliteOptionGroupStore>(),
			sp.GetRequiredService<SqliteProductOptionAssignmentStore>(), sp.GetRequiredService<SqliteSettingsStore>(),
			sp.GetRequiredService<IPricingStore>(), sp.GetRequiredService<SqliteOpenBillStore>(),
			new KitchenTicketDispatchService(sp.GetRequiredService<SqliteKitchenTicketStore>(),
				async () => (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License),
			new PromotionEvaluationService(sp.GetRequiredService<IPromotionStore>()),
			distribution: sp.GetRequiredService<LocalDistributionService>()));
		builder.Services.AddSingleton(sp => new WaiterOrderingService(
			sp.GetRequiredService<SqliteWaiterStore>(), sp.GetRequiredService<SqliteUserStore>(),
			sp.GetRequiredService<SqliteWorkSessionStore>(), sp.GetRequiredService<IPasswordHasher>(),
			sp.GetRequiredService<SqliteDiningTableStore>(), sp.GetRequiredService<SqliteOpenBillStore>(),
			sp.GetRequiredService<SqliteOrderStore>(), sp.GetRequiredService<SelfOrderService>(),
			new KitchenTicketDispatchService(sp.GetRequiredService<SqliteKitchenTicketStore>(),
				async () => (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License),
			distribution: sp.GetRequiredService<LocalDistributionService>()));
		builder.Services.AddSingleton<SelfOrderLanHost>();
		builder.Services.AddSingleton(sp => new OnlineOrderService(
			sp.GetRequiredService<SqliteOnlineOrderStore>(), sp.GetRequiredService<SqliteProductStore>(),
			sp.GetRequiredService<SqliteOptionGroupStore>(), sp.GetRequiredService<SqliteProductOptionAssignmentStore>(),
			sp.GetRequiredService<SqliteSettingsStore>(), sp.GetRequiredService<IPricingStore>(),
			sp.GetRequiredService<SqliteInventoryStore>(), sp.GetRequiredService<SqliteOrderStore>(),
			new KitchenTicketDispatchService(sp.GetRequiredService<SqliteKitchenTicketStore>(),
				async () => (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License),
			distribution: sp.GetRequiredService<LocalDistributionService>()));
		builder.Services.AddSingleton<IWorkSessionStore>(sp => sp.GetRequiredService<SqliteWorkSessionStore>());
		builder.Services.AddSingleton<IDiningTableStore>(sp =>
			new AuthorizedDiningTableStore(sp.GetRequiredService<SqliteDiningTableStore>(), sp.GetRequiredService<AuthSession>(),
				sp.GetRequiredService<ISubscriptionWriteAccess>()));
		builder.Services.AddSingleton<IKitchenTicketStore>(sp =>
			new AuthorizedKitchenTicketStore(sp.GetRequiredService<SqliteKitchenTicketStore>(), sp.GetRequiredService<AuthSession>(),
				sp.GetRequiredService<ISubscriptionWriteAccess>()));
		builder.Services.AddSingleton(sp => new KitchenTicketDispatchService(sp.GetRequiredService<IKitchenTicketStore>(),
			async () => (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License));
		builder.Services.AddSingleton<IWorkSessionReportStore>(sp =>
			new AuthorizedWorkSessionReportStore(sp.GetRequiredService<SqliteWorkSessionStore>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<ICloseShiftStore>(sp => sp.GetRequiredService<SqliteWorkSessionStore>());
		builder.Services.AddSingleton<ICloseShiftService, CloseShiftService>();
		builder.Services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
		builder.Services.AddSingleton<AuthSession>();
		builder.Services.AddSingleton<CartRecoveryCoordinator>();
		builder.Services.AddSingleton<E2eStartupOptions>();
		builder.Services.AddSingleton<UserAdministration>();
		builder.Services.AddSingleton<RoleAdministration>();
		builder.Services.AddSingleton(sp => new WorkforceReportService(
			sp.GetRequiredService<IWorkforceStore>(), sp.GetRequiredService<SqliteOrderStore>()));
		builder.Services.AddSingleton<IDailyRevenueReportService>(sp => new DailyRevenueReportService(
			sp.GetRequiredService<SqliteOrderStore>(),
			sp.GetRequiredService<SqliteWorkSessionStore>(),
			sp.GetRequiredService<AuthSession>(),
			null,
			sp.GetRequiredService<IFinancialCorrectionStore>(),
			sp.GetRequiredService<ILoyaltyBalanceReader>(),
			sp.GetRequiredService<SqliteSettingsStore>()));
		builder.Services.AddSingleton<IBranchReportService>(sp => new AuthorizedBranchReportService(
			new BranchReportService(
				sp.GetRequiredService<IDailyRevenueReportService>(),
				sp.GetRequiredService<SqliteSettingsStore>(),
				sp.GetRequiredService<ICashLedgerStore>(),
				defaultDirectory: Path.Combine(dataDir, "branch-reports")),
			sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<CatalogAdministration>(sp => new CatalogAdministration(
			sp.GetRequiredService<ICategoryStore>(),
			sp.GetRequiredService<IOptionGroupStore>(),
			sp.GetRequiredService<IProductOptionAssignmentStore>(),
			sp.GetRequiredService<IComboStore>(),
			sp.GetRequiredService<IProductStore>()));
		builder.Services.AddSingleton<IOrderStore>(sp =>
			new AuthorizedOrderStore(sp.GetRequiredService<SqliteOrderStore>(), sp.GetRequiredService<AuthSession>(),
                sp.GetRequiredService<LocalDistributionService>()));
		builder.Services.AddSingleton<ISettingsStore>(sp =>
			new AuthorizedSettingsStore(sp.GetRequiredService<SqliteSettingsStore>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<IProductStore>(sp =>
			new AuthorizedProductStore(sp.GetRequiredService<SqliteProductStore>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<ICategoryStore>(sp =>
			new AuthorizedCategoryStore(sp.GetRequiredService<SqliteCategoryStore>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<IOptionGroupStore>(sp =>
			new AuthorizedOptionGroupStore(sp.GetRequiredService<SqliteOptionGroupStore>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<IProductOptionAssignmentStore>(sp =>
			new AuthorizedProductOptionAssignmentStore(sp.GetRequiredService<SqliteProductOptionAssignmentStore>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<IComboStore>(sp =>
			new AuthorizedComboStore(sp.GetRequiredService<SqliteComboStore>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<IReceiptPrinter>(
			_ => new ProfileReceiptPrinter(Path.Combine(dataDir, "receipts"), ShopName));
		builder.Services.AddSingleton(new HttpClient { Timeout = Timeout.InfiniteTimeSpan });
		builder.Services.AddSingleton(sp => new LocalDistributionService(
			dataDir, databasePath, sp.GetRequiredService<HttpClient>(),
			AppInfo.Current.VersionString,
			int.TryParse(AppInfo.Current.BuildString, out var buildNumber) ? buildNumber : 0,
			LocalDataProtectionService.CurrentSchemaVersion));
		builder.Services.AddSingleton<IDistributionService>(sp => new AuthorizedDistributionService(
			sp.GetRequiredService<LocalDistributionService>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<ICloudSecretResolver, EnvironmentCloudSecretResolver>();
		builder.Services.AddSingleton<ICloudSyncTransport, CloudSyncHttpClient>();
		builder.Services.AddSingleton<ICloudDashboardSnapshotSource>(sp => new LocalCloudDashboardSnapshotSource(
			sp.GetRequiredService<SqliteOrderStore>(), sp.GetRequiredService<SqliteWorkSessionStore>(),
			sp.GetRequiredService<SqliteInventoryStore>(), sp.GetRequiredService<SqliteSettingsStore>(),
			new SqliteFinancialCorrectionStore(databasePath)));
		builder.Services.AddSingleton<CloudSyncCoordinator>(sp => new CloudSyncCoordinator(
			sp.GetRequiredService<SqliteSettingsStore>(), sp.GetRequiredService<ICloudSyncOutbox>(),
			sp.GetRequiredService<ICloudDashboardSnapshotSource>(), sp.GetRequiredService<ICloudSyncTransport>()));
		builder.Services.AddSingleton(_ => new WindowsProtectedCredentialStore(dataDir));
		builder.Services.AddSingleton<IPaymentSecretResolver>(sp => sp.GetRequiredService<WindowsProtectedCredentialStore>());
		builder.Services.AddSingleton<IProtectedCredentialStore>(sp => sp.GetRequiredService<WindowsProtectedCredentialStore>());
		builder.Services.AddSingleton<IPaymentConfigurationAuditStore>(_ => new SqlitePaymentConfigurationAuditStore(databasePath));
		builder.Services.AddSingleton<PaymentConfigurationService>();
		builder.Services.AddSingleton<IPaymentReconciliationStore>(_ => new SqlitePaymentReconciliationStore(databasePath));
		builder.Services.AddSingleton<ICupLabelPrinter>(
			_ => new ProfileCupLabelPrinter(Path.Combine(dataDir, "labels")));
#if DEBUG
		builder.Services.AddSingleton<IPaymentProviderRegistry>(sp => new LocalPaymentProviderRegistry(
			settings => string.Equals(settings.QrProvider, "PayOS", StringComparison.OrdinalIgnoreCase)
				? string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("POS_E2E_PAYOS"))
					? new PayOsPaymentProvider(settings, sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<IPaymentSecretResolver>())
					: new E2ePayOsPaymentProvider(dataDir, Environment.GetEnvironmentVariable("POS_E2E_PAYOS")!) : null,
			settings => string.Equals(settings.QrProvider, "PayOS", StringComparison.OrdinalIgnoreCase)
				? string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("POS_E2E_PAYOS"))
					? new PayOsPaymentProvider(settings, sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<IPaymentSecretResolver>())
					: new E2ePayOsPaymentProvider(dataDir, Environment.GetEnvironmentVariable("POS_E2E_PAYOS")!) : null));
#else
		builder.Services.AddSingleton<IPaymentProviderRegistry>(sp => new LocalPaymentProviderRegistry(
			settings => string.Equals(settings.QrProvider, "PayOS", StringComparison.OrdinalIgnoreCase)
				? new PayOsPaymentProvider(settings, sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<IPaymentSecretResolver>()) : null,
			settings => string.Equals(settings.QrProvider, "PayOS", StringComparison.OrdinalIgnoreCase)
				? new PayOsPaymentProvider(settings, sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<IPaymentSecretResolver>()) : null));
#endif
		builder.Services.AddSingleton<IPaymentReconciliationService, PaymentReconciliationService>();
		builder.Services.AddSingleton<IPaymentWebhookProcessor, PaymentWebhookProcessor>();
		builder.Services.AddSingleton<DisabledCashDrawer>();
		builder.Services.AddSingleton<ICashDrawer>(sp => new AuditedCashDrawer(
			new AuthorizedCashDrawer(sp.GetRequiredService<DisabledCashDrawer>(), sp.GetRequiredService<AuthSession>()),
			sp.GetRequiredService<ICashDrawerEventStore>()));
		builder.Services.AddSingleton<INetworkEndpointProbe, TcpNetworkEndpointProbe>();
		builder.Services.AddSingleton<LocalHardwareSupportService>(sp => new LocalHardwareSupportService(
			dataDir,
			sp.GetRequiredService<ISettingsStore>(),
			sp.GetRequiredService<IReceiptPrinter>(),
			sp.GetRequiredService<ICupLabelPrinter>(),
			sp.GetRequiredService<ICashDrawer>(),
			sp.GetRequiredService<INetworkEndpointProbe>(),
			sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<IHardwareSupportService>(sp => new AuthorizedHardwareSupportService(
			sp.GetRequiredService<LocalHardwareSupportService>(), sp.GetRequiredService<AuthSession>()));
		builder.Services.AddSingleton<SandboxEInvoiceProvider>();
#if DEBUG
		// Development binaries cannot POST to the legal issuance endpoint.
		builder.Services.AddSingleton(sp => new XinvoiceEInvoiceProvider(
			sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<IPaymentSecretResolver>(), draftOnly: true));
#else
		builder.Services.AddSingleton<XinvoiceEInvoiceProvider>();
#endif
		builder.Services.AddSingleton<IEInvoiceProvider, ConfiguredEInvoiceProvider>();
		builder.Services.AddSingleton<IReceiptCompletionService, ReceiptCompletionService>();
		builder.Services.AddSingleton<IEInvoiceOperationsService, EInvoiceOperationsService>();
		builder.Services.AddSingleton<ISupportEventLog>(_ => new RotatingSupportEventLog(Path.Combine(dataDir, "logs")));
		builder.Services.AddSingleton<ISupportDiagnosticsService>(sp => new SupportDiagnosticsService(
			dataDir, databasePath, sp.GetRequiredService<AuthSession>(), sp.GetRequiredService<SqliteSettingsStore>(),
			sp.GetRequiredService<IReceiptPrinter>(), sp.GetRequiredService<ICupLabelPrinter>(),
			sp.GetRequiredService<ICashDrawer>(), sp.GetRequiredService<ISupportEventLog>(),
			sp.GetRequiredService<IDistributionService>()));

#if DEBUG
		// Keep debug logging, but do not register BlazorWebView developer tools by default.
		// WebView2 DevTools can auto-open or leave stale renderers during rapid UAT/test navigation.
		builder.Logging.AddDebug();
#endif

		return builder.Build();
	}

	private static string ResolveDataDirectory()
	{
#if DEBUG
		const string argumentPrefix = "--e2e-data=";
		var requested = Environment.GetCommandLineArgs()
			.FirstOrDefault(argument => argument.StartsWith(argumentPrefix, StringComparison.OrdinalIgnoreCase));
		if (requested is not null)
		{
			var path = Path.GetFullPath(requested[argumentPrefix.Length..].Trim('"'));
			Directory.CreateDirectory(path);
			return path;
		}
#endif
		var stableDirectory = StartupSafetyGuard.ResolveStableDataDirectory();
		StartupSafetyGuard.MigrateLegacyData(FileSystem.AppDataDirectory, stableDirectory);
		return stableDirectory;
	}
}
