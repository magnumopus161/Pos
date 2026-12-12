using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Data;
using Pos.Uno.Presentation;

namespace Pos.Uno.Services;

public sealed record PosUnoRuntimeOptions(
    string? DataDirectoryOverride = null,
    bool AcquireAuthorityLease = true,
    string[]? CommandLineArgs = null,
    PosAppRole Role = PosAppRole.Local);

public static class PosUnoServiceRegistration
{
    public static IServiceCollection AddPosUnoServices(this IServiceCollection services, PosUnoRuntimeOptions? options = null)
    {
        options ??= new PosUnoRuntimeOptions(CommandLineArgs: Environment.GetCommandLineArgs());
        var environment = new PosAppEnvironment(options.DataDirectoryOverride, options.CommandLineArgs, options.Role);
        var commandArgs = options.CommandLineArgs ?? [];

        services.AddSingleton<IPosAppEnvironment>(environment);
        services.AddSingleton<IPosSecureStorage, PosSecureStorage>();
        services.AddSingleton(new HttpClient { Timeout = Timeout.InfiniteTimeSpan });
        services.AddSingleton<IAppUpdatePaymentGuard, AppUpdatePaymentGuard>();
        services.AddSingleton<IAppUpdatePackageLauncher, DefaultAppUpdatePackageLauncher>();
        services.AddSingleton<IAppSelfUpdateService, AppSelfUpdateService>();

        if (options.Role == PosAppRole.LanClient)
        {
            services.AddSingleton<ILanServerInfo, NoLanServerInfo>();
            RegisterLanClientServices(services, commandArgs);
            RegisterMvuxModels(services);
            LanClientServiceBoundary.Validate(services);
            return services;
        }

        var dataDir = environment.AppDataDirectory;
        var databasePath = Path.Combine(dataDir, "pos.db3");

        if (options.AcquireAuthorityLease)
        {
            var lease = LocalDatabaseAuthorityLease.Acquire(dataDir);
            LocalHandoverFence.EnsureCanStart(dataDir);
            services.AddSingleton(lease);
        }

        // Core SQLite stores (Pos.Data)
        services.AddSingleton(_ => new SqliteSettingsStore(databasePath));
        services.AddSingleton(_ => new SqliteProductStore(databasePath));
        services.AddSingleton(_ => new SqliteCategoryStore(databasePath));
        services.AddSingleton(_ => new SqliteOptionGroupStore(databasePath));
        services.AddSingleton(_ => new SqliteProductOptionAssignmentStore(databasePath));
        services.AddSingleton(_ => new SqliteComboStore(databasePath));
        services.AddSingleton(_ => new SqliteDiningTableStore(databasePath));
        services.AddSingleton(_ => new SqliteUserStore(databasePath));
        services.AddSingleton(_ => new SqliteWorkSessionStore(databasePath));
        services.AddSingleton(_ => new SqlitePricingStore(databasePath));
        services.AddSingleton(_ => new SqlitePromotionStore(databasePath));
        services.AddSingleton(_ => new SqliteCouponStore(databasePath));
        services.AddSingleton(_ => new SqliteCustomerStore(databasePath));
        services.AddSingleton(_ => new SqliteCustomerTierStore(databasePath));
        services.AddSingleton(_ => new SqliteLoyaltyLedger(databasePath));
        services.AddSingleton(_ => new SqliteInventoryStore(databasePath));
        services.AddSingleton(_ => new SqliteDiscountAuditStore(databasePath));
        services.AddSingleton(_ => new SqliteCartRecoveryStore(databasePath));
        services.AddSingleton<ICartRecoveryStore>(sp => sp.GetRequiredService<SqliteCartRecoveryStore>());
        services.AddSingleton(_ => new SqliteOnlineOrderStore(databasePath));
        services.AddSingleton<IOnlineOrderStore>(sp => sp.GetRequiredService<SqliteOnlineOrderStore>());
        services.AddSingleton<IWorkforceStore>(_ => new SqliteWorkforceStore(databasePath));
        services.AddSingleton<IEInvoiceOperationsStore>(_ => new SqliteEInvoiceOperationsStore(databasePath));

        services.AddSingleton(sp => new LocalDistributionService(
            dataDir, databasePath, sp.GetRequiredService<HttpClient>(),
            environment.VersionString, environment.BuildNumber,
            LocalDataProtectionService.CurrentSchemaVersion));
        services.AddSingleton<ILicenseStatusSource>(sp => sp.GetRequiredService<LocalDistributionService>());
        services.AddSingleton<IDistributionService>(sp => new AuthorizedDistributionService(
            sp.GetRequiredService<LocalDistributionService>(), sp.GetRequiredService<AuthSession>()));

        services.AddSingleton(sp => new SqliteOrderStore(databasePath, licenseStatus: async () =>
            (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License));
        services.AddSingleton(sp => new SqliteOpenBillStore(databasePath, licenseStatus: async () =>
            (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License));
        services.AddSingleton<ILanTableReservationStore>(_ => new SqliteLanTableReservationStore(databasePath));

        // Authentication & session
        services.AddSingleton<IUserStore>(sp => sp.GetRequiredService<SqliteUserStore>());
        services.AddSingleton<IRoleStore>(sp => sp.GetRequiredService<SqliteUserStore>());
        services.AddSingleton<IWorkSessionStore>(sp => sp.GetRequiredService<SqliteWorkSessionStore>());
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddSingleton<AuthSession>();
        services.AddSingleton<IPosSession>(sp => sp.GetRequiredService<AuthSession>());
        services.AddSingleton<UserAdministration>();
        services.AddSingleton<RoleAdministration>();
        services.AddSingleton<IUserAdministration>(sp => sp.GetRequiredService<UserAdministration>());
        services.AddSingleton<IRoleAdministration>(sp => sp.GetRequiredService<RoleAdministration>());

        // Subscription & Authorized store wrappers
        services.AddSingleton<ISubscriptionWriteAccess>(sp => new SubscriptionWriteAccess(async ct =>
            (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync(ct)).License));
        services.AddSingleton<IOrderStore>(sp => new AuthorizedOrderStore(
            sp.GetRequiredService<SqliteOrderStore>(), sp.GetRequiredService<AuthSession>(),
            sp.GetRequiredService<LocalDistributionService>()));
        services.AddSingleton<ISettingsStore>(sp => new AuthorizedSettingsStore(
            sp.GetRequiredService<SqliteSettingsStore>(), sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<IProductStore>(sp => new AuthorizedProductStore(
            sp.GetRequiredService<SqliteProductStore>(), sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<ICategoryStore>(sp => new AuthorizedCategoryStore(
            sp.GetRequiredService<SqliteCategoryStore>(), sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<IOptionGroupStore>(sp => new AuthorizedOptionGroupStore(
            sp.GetRequiredService<SqliteOptionGroupStore>(), sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<IProductOptionAssignmentStore>(sp => new AuthorizedProductOptionAssignmentStore(
            sp.GetRequiredService<SqliteProductOptionAssignmentStore>(), sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<IComboStore>(sp => new AuthorizedComboStore(
            sp.GetRequiredService<SqliteComboStore>(), sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<IDiningTableStore>(sp => new AuthorizedDiningTableStore(
            sp.GetRequiredService<SqliteDiningTableStore>(), sp.GetRequiredService<AuthSession>(),
            sp.GetRequiredService<ISubscriptionWriteAccess>()));
        services.AddSingleton<IOpenBillStore>(sp => new AuthorizedOpenBillStore(
            sp.GetRequiredService<SqliteOpenBillStore>(), sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<ITableReservationClient>(sp => new AuthorizedTableReservationClient(
            sp.GetRequiredService<ILanTableReservationStore>(), sp.GetRequiredService<IPosSession>(),
            sp.GetRequiredService<ISubscriptionWriteAccess>()));
        services.AddSingleton<IPricingStore>(sp => new SubscriptionPricingStore(
            sp.GetRequiredService<SqlitePricingStore>(), sp.GetRequiredService<ISubscriptionWriteAccess>()));
        services.AddSingleton<IPromotionStore>(sp => new SubscriptionPromotionStore(
            sp.GetRequiredService<SqlitePromotionStore>(), sp.GetRequiredService<ISubscriptionWriteAccess>()));
        services.AddSingleton<ICouponStore>(sp => new SubscriptionCouponStore(
            sp.GetRequiredService<SqliteCouponStore>(), sp.GetRequiredService<ISubscriptionWriteAccess>()));
        services.AddSingleton<ICustomerStore>(sp => new AuthorizedCustomerStore(
            sp.GetRequiredService<SqliteCustomerStore>(), sp.GetRequiredService<AuthSession>(),
            sp.GetRequiredService<ISubscriptionWriteAccess>()));
        services.AddSingleton<ICustomerTierStore>(sp => sp.GetRequiredService<SqliteCustomerTierStore>());
        services.AddSingleton<CustomerPurchaseHistoryService>();
        services.AddSingleton<IInventoryStore>(sp => new AuthorizedInventoryStore(
            sp.GetRequiredService<SqliteInventoryStore>(), sp.GetRequiredService<AuthSession>(),
            sp.GetRequiredService<ISubscriptionWriteAccess>()));
        services.AddSingleton<IDiscountAuditStore>(sp => sp.GetRequiredService<SqliteDiscountAuditStore>());
        services.AddSingleton<IPaymentConfigurationAuditStore>(_ => new SqlitePaymentConfigurationAuditStore(databasePath));
        services.AddSingleton<PaymentConfigurationService>();
        services.AddSingleton<IPaymentConfigurationService>(sp => sp.GetRequiredService<PaymentConfigurationService>());
        services.AddSingleton<ICupLabelPrinter>(_ => new ProfileCupLabelPrinter(Path.Combine(dataDir, "labels")));
        services.AddSingleton<IDataOnboardingService>(sp => new SqliteDataOnboardingService(
            databasePath, dataDir, sp.GetRequiredService<AuthSession>(), sp.GetRequiredService<SqliteSettingsStore>()));

        // Phase 2 Cash, Shift, Protection, Drawer, Receipt & E-Invoice, Payment Gateway
        services.AddSingleton<ICashLedgerStore>(_ => new SqliteCashLedgerStore(databasePath));
        services.AddSingleton<ICashLedgerService, CashLedgerService>();
        services.AddSingleton(_ => new SqliteCashDrawerEventStore(databasePath));
        services.AddSingleton<ICashDrawerEventStore>(sp => new AuthorizedCashDrawerEventStore(
            sp.GetRequiredService<SqliteCashDrawerEventStore>(), sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<PrinterCashDrawer>();
        services.AddSingleton<ICashDrawer>(sp => new AuditedCashDrawer(
            new AuthorizedCashDrawer(sp.GetRequiredService<PrinterCashDrawer>(), sp.GetRequiredService<AuthSession>()),
            sp.GetRequiredService<ICashDrawerEventStore>()));
        services.AddSingleton<IFinancialCorrectionStore>(_ => new SqliteFinancialCorrectionStore(databasePath));
        services.AddSingleton<IFinancialCorrectionService, FinancialCorrectionService>();
        services.AddSingleton<IWorkSessionReportStore>(sp => new AuthorizedWorkSessionReportStore(
            sp.GetRequiredService<SqliteWorkSessionStore>(), sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<ICloseShiftStore>(sp => sp.GetRequiredService<SqliteWorkSessionStore>());
        services.AddSingleton<ICloseShiftService, CloseShiftService>();
        services.AddSingleton<IDataProtectionService>(sp => new LocalDataProtectionService(
            dataDir, databasePath, sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<IReservationStore>(_ => new SqliteReservationStore(databasePath));
        services.AddSingleton<IReservationService, ReservationService>();

        services.AddSingleton(_ => new SqliteReceiptInvoiceStore(databasePath));
        services.AddSingleton<IReceiptCompletionStore>(sp => sp.GetRequiredService<SqliteReceiptInvoiceStore>());
        services.AddSingleton<IReceiptPrinter>(_ => new ProfileReceiptPrinter(Path.Combine(dataDir, "receipts"), SellerSnapshot.Default.DisplayName));

        if (OperatingSystem.IsWindows())
        {
            services.AddSingleton(_ => new WindowsProtectedCredentialStore(dataDir));
            services.AddSingleton<IPaymentSecretResolver>(sp => sp.GetRequiredService<WindowsProtectedCredentialStore>());
            services.AddSingleton<IProtectedCredentialStore>(sp => sp.GetRequiredService<WindowsProtectedCredentialStore>());
        }
        else
        {
            services.AddSingleton<FallbackUnavailableCredentialStore>();
            services.AddSingleton<IPaymentSecretResolver>(sp => sp.GetRequiredService<FallbackUnavailableCredentialStore>());
            services.AddSingleton<IProtectedCredentialStore>(sp => sp.GetRequiredService<FallbackUnavailableCredentialStore>());
        }

        services.AddSingleton<IPaymentProviderRegistry>(sp => new LocalPaymentProviderRegistry(
            qrSettings => string.Equals(qrSettings.QrProvider, "PayOS", StringComparison.OrdinalIgnoreCase)
                ? new PayOsPaymentProvider(qrSettings, sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<IPaymentSecretResolver>())
                : null,
            qrSettings => string.Equals(qrSettings.QrProvider, "PayOS", StringComparison.OrdinalIgnoreCase)
                ? new PayOsPaymentProvider(qrSettings, sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<IPaymentSecretResolver>())
                : null));

        services.AddSingleton<SandboxEInvoiceProvider>();
#if DEBUG
        services.AddSingleton(sp => new XinvoiceEInvoiceProvider(
            sp.GetRequiredService<HttpClient>(), sp.GetRequiredService<IPaymentSecretResolver>(), draftOnly: true));
#else
        services.AddSingleton<XinvoiceEInvoiceProvider>();
#endif
        services.AddSingleton<IEInvoiceProvider, ConfiguredEInvoiceProvider>();
        services.AddSingleton<IReceiptCompletionService, ReceiptCompletionService>();

        // Cart singleton & MVUX bridge
        services.AddSingleton<Cart>();
        services.AddSingleton<CartMvuxBridge>();
        services.AddSingleton<ISalesOrderCodeIssuer>(sp => new OrderStoreCodeIssuer(sp.GetRequiredService<IOrderStore>()));
        services.AddSingleton<OpenBillWorkspace>();
        services.AddSingleton<ISalesBillWorkspace>(sp => sp.GetRequiredService<OpenBillWorkspace>());
        services.AddSingleton<PromotionEvaluationService>();
        services.AddSingleton<CouponService>();
        services.AddSingleton<CustomerLookupService>();
        services.AddSingleton<ManagerApprovalService>();
        services.AddSingleton<CatalogAdministration>(sp => new CatalogAdministration(
            sp.GetRequiredService<ICategoryStore>(),
            sp.GetRequiredService<IOptionGroupStore>(),
            sp.GetRequiredService<IProductOptionAssignmentStore>(),
            sp.GetRequiredService<IComboStore>(),
            sp.GetRequiredService<IProductStore>()));
        services.AddSingleton(_ => new SqliteKitchenTicketStore(databasePath));
        services.AddSingleton<IKitchenTicketStore>(sp => new AuthorizedKitchenTicketStore(
            sp.GetRequiredService<SqliteKitchenTicketStore>(),
            sp.GetRequiredService<AuthSession>(),
            sp.GetRequiredService<ISubscriptionWriteAccess>()));
        services.AddSingleton(sp => new KitchenTicketDispatchService(
            sp.GetRequiredService<IKitchenTicketStore>(),
            async () => (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License));
        services.AddSingleton<SubscriptionLoyaltyStore>(sp => new SubscriptionLoyaltyStore(
            sp.GetRequiredService<SqliteLoyaltyLedger>(),
            sp.GetRequiredService<ISubscriptionWriteAccess>()));
        services.AddSingleton<ILoyaltyBalanceReader>(sp => sp.GetRequiredService<SubscriptionLoyaltyStore>());
        services.AddSingleton<ILoyaltyLedgerStore>(sp => sp.GetRequiredService<SubscriptionLoyaltyStore>());
        services.AddSingleton<IDailyRevenueReportService>(sp => new DailyRevenueReportService(
            sp.GetRequiredService<SqliteOrderStore>(),
            sp.GetRequiredService<SqliteWorkSessionStore>(),
            sp.GetRequiredService<AuthSession>(),
            null,
            sp.GetRequiredService<IFinancialCorrectionStore>(),
            sp.GetRequiredService<ILoyaltyBalanceReader>(),
            sp.GetRequiredService<SqliteSettingsStore>()));
        services.AddTransient<ICheckoutGateway>(sp => new UnoLocalCheckoutGateway(
            sp.GetRequiredService<IOrderStore>(), sp.GetRequiredService<ISettingsStore>(),
            sp.GetRequiredService<IPosSession>(), sp));

        services.AddSingleton<IPaymentReconciliationStore>(_ => new SqlitePaymentReconciliationStore(databasePath));
        services.AddSingleton<IPaymentReconciliationService, PaymentReconciliationService>();
        services.AddSingleton<IEInvoiceOperationsService, EInvoiceOperationsService>();
        services.AddSingleton<IBranchReportService>(sp => new AuthorizedBranchReportService(
            new BranchReportService(
                sp.GetRequiredService<IDailyRevenueReportService>(),
                sp.GetRequiredService<SqliteSettingsStore>(),
                sp.GetRequiredService<ICashLedgerStore>(),
                defaultDirectory: Path.Combine(dataDir, "branch-reports")),
            sp.GetRequiredService<AuthSession>()));
        services.AddSingleton(sp => new OnlineOrderService(
            sp.GetRequiredService<SqliteOnlineOrderStore>(),
            sp.GetRequiredService<SqliteProductStore>(),
            sp.GetRequiredService<SqliteOptionGroupStore>(),
            sp.GetRequiredService<SqliteProductOptionAssignmentStore>(),
            sp.GetRequiredService<SqliteSettingsStore>(),
            sp.GetRequiredService<IPricingStore>(),
            sp.GetRequiredService<SqliteInventoryStore>(),
            sp.GetRequiredService<SqliteOrderStore>(),
            new KitchenTicketDispatchService(
                sp.GetRequiredService<SqliteKitchenTicketStore>(),
                async () => (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License),
            distribution: sp.GetRequiredService<LocalDistributionService>()));
        services.AddSingleton<IOnlineOrderWorkflow>(sp => sp.GetRequiredService<OnlineOrderService>());
        services.AddSingleton(sp => new WorkforceReportService(
            sp.GetRequiredService<IWorkforceStore>(),
            sp.GetRequiredService<SqliteOrderStore>()));
        services.AddSingleton<INetworkEndpointProbe, TcpNetworkEndpointProbe>();
        services.AddSingleton(sp => new LocalHardwareSupportService(
            dataDir,
            sp.GetRequiredService<ISettingsStore>(),
            sp.GetRequiredService<IReceiptPrinter>(),
            sp.GetRequiredService<ICupLabelPrinter>(),
            sp.GetRequiredService<ICashDrawer>(),
            sp.GetRequiredService<INetworkEndpointProbe>(),
            sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<IHardwareSupportService>(sp => new AuthorizedHardwareSupportService(
            sp.GetRequiredService<LocalHardwareSupportService>(),
            sp.GetRequiredService<AuthSession>()));
        services.AddSingleton<ISupportEventLog>(_ => new RotatingSupportEventLog(Path.Combine(dataDir, "logs")));
        services.AddSingleton<ISupportDiagnosticsService>(sp => new SupportDiagnosticsService(
            dataDir,
            databasePath,
            sp.GetRequiredService<AuthSession>(),
            sp.GetRequiredService<SqliteSettingsStore>(),
            sp.GetRequiredService<IReceiptPrinter>(),
            sp.GetRequiredService<ICupLabelPrinter>(),
            sp.GetRequiredService<ICashDrawer>(),
            sp.GetRequiredService<ISupportEventLog>(),
            sp.GetRequiredService<IDistributionService>()));

        // Phase 3D LAN Self-Order, Waiter Devices & Client Enrollment
        services.AddSingleton<ISelfOrderStore>(_ => new SqliteSelfOrderStore(databasePath));
        services.AddSingleton<IWaiterDeviceStore>(_ => new SqliteWaiterStore(databasePath));
        services.AddSingleton(sp => new SelfOrderService(
            sp.GetRequiredService<ISelfOrderStore>(),
            sp.GetRequiredService<SqliteDiningTableStore>(),
            sp.GetRequiredService<SqliteProductStore>(),
            sp.GetRequiredService<SqliteOptionGroupStore>(),
            sp.GetRequiredService<SqliteProductOptionAssignmentStore>(),
            sp.GetRequiredService<SqliteSettingsStore>(),
            sp.GetRequiredService<SqlitePricingStore>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            new KitchenTicketDispatchService(
                sp.GetRequiredService<SqliteKitchenTicketStore>(),
                async () => (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License),
            new PromotionEvaluationService(sp.GetRequiredService<SqlitePromotionStore>()),
            distribution: sp.GetRequiredService<LocalDistributionService>()));
        services.AddSingleton<ISelfOrderWorkflow>(sp => sp.GetRequiredService<SelfOrderService>());
        services.AddSingleton(sp => new WaiterOrderingService(
            sp.GetRequiredService<IWaiterDeviceStore>(),
            sp.GetRequiredService<SqliteUserStore>(),
            sp.GetRequiredService<SqliteWorkSessionStore>(),
            sp.GetRequiredService<IPasswordHasher>(),
            sp.GetRequiredService<SqliteDiningTableStore>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<SqliteOrderStore>(),
            sp.GetRequiredService<SelfOrderService>(),
            new KitchenTicketDispatchService(
                sp.GetRequiredService<SqliteKitchenTicketStore>(),
                async () => (await sp.GetRequiredService<LocalDistributionService>().GetStatusAsync()).License),
            distribution: sp.GetRequiredService<LocalDistributionService>()));
        services.AddSingleton<IWaiterWorkflow>(sp => sp.GetRequiredService<WaiterOrderingService>());
        services.AddSingleton<UnoSelfOrderLanHost>();
        services.AddSingleton<ISelfOrderLanHost>(sp => sp.GetRequiredService<UnoSelfOrderLanHost>());
        services.AddSingleton<IUnoLanClientEnrollment, UnoLanClientEnrollment>();

        services.AddSingleton<BackupScheduler>();
        services.AddSingleton<ICloudSyncOutbox>(_ => new SqliteCloudSyncStore(databasePath));
        services.AddSingleton<ICloudSecretResolver, EnvironmentCloudSecretResolver>();
        services.AddSingleton<ICloudSyncTransport, CloudSyncHttpClient>();
        services.AddSingleton<ICloudDashboardSnapshotSource>(sp => new LocalCloudDashboardSnapshotSource(
            sp.GetRequiredService<SqliteOrderStore>(),
            sp.GetRequiredService<SqliteWorkSessionStore>(),
            sp.GetRequiredService<SqliteInventoryStore>(),
            sp.GetRequiredService<SqliteSettingsStore>(),
            new SqliteFinancialCorrectionStore(databasePath)));
        services.AddSingleton<CloudSyncCoordinator>(sp => new CloudSyncCoordinator(
            sp.GetRequiredService<SqliteSettingsStore>(),
            sp.GetRequiredService<ICloudSyncOutbox>(),
            sp.GetRequiredService<ICloudDashboardSnapshotSource>(),
            sp.GetRequiredService<ICloudSyncTransport>()));
        services.AddSingleton<ILanLoyaltyReservationService, LanLoyaltyReservationService>();

        if (options.Role == PosAppRole.LanServer)
        {
            RegisterLanServerServices(services, dataDir, databasePath, commandArgs);
        }
        else
        {
            services.AddSingleton<ILanServerInfo, NoLanServerInfo>();
            services.AddSingleton<IPosAppRuntime, UnoLocalPosAppRuntime>();
        }

        RegisterMvuxModels(services);
        return services;
    }

    private static void RegisterLanServerServices(
        IServiceCollection services,
        string dataDir,
        string databasePath,
        string[] commandArgs)
    {
        services.AddSingleton<ILanTableCommandStore>(_ => new SqliteLanTableCommandStore(databasePath));
        services.AddSingleton<ILanBillEventJournal>(_ => new SqliteLanBillEventJournal(databasePath));
        services.AddSingleton<SqliteLanWorkspaceStore>(_ => new SqliteLanWorkspaceStore(databasePath));
        services.AddSingleton<ILanWorkspaceSnapshotStore>(sp => sp.GetRequiredService<SqliteLanWorkspaceStore>());
        services.AddSingleton<ILanWorkspaceEventJournal>(sp => sp.GetRequiredService<SqliteLanWorkspaceStore>());
        services.AddSingleton<LanSessionRegistry>(sp => new LanSessionRegistry(
            sp.GetRequiredService<IUserStore>(),
            sp.GetRequiredService<IWorkSessionStore>(),
            sp.GetRequiredService<IPasswordHasher>()));
        services.AddSingleton<ILanSalesCatalogReader>(sp => new SqliteLanSalesCatalogReader(
            databasePath,
            sp.GetRequiredService<SqliteProductStore>(),
            sp.GetRequiredService<SqliteCategoryStore>(),
            sp.GetRequiredService<SqliteOptionGroupStore>(),
            sp.GetRequiredService<SqliteProductOptionAssignmentStore>(),
            sp.GetRequiredService<SqliteComboStore>(),
            sp.GetRequiredService<SqliteSettingsStore>()));
        services.AddSingleton<ILanRemoteSessionService>(sp => new LanRemoteSessionService(sp.GetRequiredService<AuthSession>()));
        services.AddSingleton(sp => new LanRemoteServiceDispatcher(sp.GetService));
        services.AddSingleton(sp => new LanServerHost(
            sp.GetRequiredService<LanSessionRegistry>(),
            sp.GetRequiredService<ILicenseStatusSource>(),
            dataDir,
            commandArgs,
            sp.GetRequiredService<SqliteDiningTableStore>(),
            sp.GetRequiredService<SqliteProductStore>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<ILanBillEventJournal>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<SqliteOrderStore>(),
            sp.GetRequiredService<ILanTableCommandStore>(),
            sp.GetRequiredService<ILanWorkspaceSnapshotStore>(),
            sp.GetRequiredService<ILanWorkspaceEventJournal>(),
            sp.GetRequiredService<SqliteOpenBillStore>(),
            sp.GetRequiredService<ILanTableReservationStore>(),
            salesCatalog: sp.GetRequiredService<ILanSalesCatalogReader>(),
            draftBills: sp.GetRequiredService<SqliteOpenBillStore>(),
            checkoutPreparation: sp.GetRequiredService<SqliteOpenBillStore>(),
            preparedSettlement: sp.GetRequiredService<SqliteOrderStore>(),
            preparedDeposit: sp.GetRequiredService<SqliteOrderStore>(),
            sessionQr: UnoLanServerPosAppRuntime.SessionQr(sp),
            sessionQrSettlement: UnoLanServerPosAppRuntime.SessionQrSettlement(sp),
            secureStorage: sp.GetRequiredService<IPosSecureStorage>())
            .WithSharedServices(sp.GetRequiredService<LanRemoteServiceDispatcher>()));
        services.AddSingleton(sp => new LanServerStartupState(() => sp.GetRequiredService<LanServerHost>(), async () =>
        {
            var session = sp.GetRequiredService<IPosSession>();
            await session.RefreshAsync().ConfigureAwait(false);
            return session.IsAuthenticated && session.HasPermission(PosPermission.SettingsManage);
        }));
        services.AddSingleton<ILanServerInfo>(sp => sp.GetRequiredService<LanServerStartupState>());
        services.AddSingleton<IPosAppRuntime, UnoLanServerPosAppRuntime>();
    }

    private static void RegisterLanClientServices(IServiceCollection services, string[] commandArgs)
    {
        services.AddSingleton(sp => new ConfiguredLanClient(commandArgs, sp.GetRequiredService<IPosSecureStorage>()));
        services.AddSingleton<ILanSessionClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanSessionReadClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanLicenseClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanBusinessClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<IUnoLanClientEnrollment>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanUnauthorizedNotifier>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanCheckoutPaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanQrPaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanCashPaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanReleasePaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanBillEditIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanDraftBillIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanCheckoutPreparationIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanPreparedSettlementIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanPreparedDepositIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanSessionQrIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanSessionQrSettlementIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        services.AddSingleton<ILanServiceInvoker>(sp => sp.GetRequiredService<ConfiguredLanClient>());

        LanRemoteServiceRegistration.AddRemoteServices(services);

        services.AddSingleton<IPosSession, LanClientPosSession>();
        services.AddSingleton<Cart>();
        services.AddSingleton<CartMvuxBridge>();
        services.AddSingleton<ISalesBillWorkspace, LanSalesBillWorkspace>();
        services.AddSingleton<ISalesOrderCodeIssuer, OrderStoreCodeIssuer>();
        services.AddSingleton<CustomerLookupService>();
        services.AddSingleton<CustomerPurchaseHistoryService>();
        services.AddSingleton<CouponService>();
        services.AddSingleton<PromotionEvaluationService>();
        services.AddSingleton(sp => new WorkforceReportService(
            sp.GetRequiredService<IWorkforceStore>(),
            sp.GetRequiredService<IOrderStore>()));
        services.AddSingleton(sp => new CatalogAdministration(
            sp.GetRequiredService<ICategoryStore>(),
            sp.GetRequiredService<IOptionGroupStore>(),
            sp.GetRequiredService<IProductOptionAssignmentStore>(),
            sp.GetRequiredService<IComboStore>(),
            sp.GetRequiredService<IProductStore>()));
        services.AddTransient<ICheckoutGateway, LanCheckoutGateway>();
        services.AddSingleton<LanDraftBillWorkflow>();
        services.AddSingleton<ILicenseStatusSource, LanClientLicenseStatusSource>();
        services.AddSingleton<IPosAppRuntime, UnoLanClientPosAppRuntime>();
    }

    private static void RegisterMvuxModels(IServiceCollection services)
    {
        // Navigation & Phase 1-3D MVUX Models + generated ViewModels
        services.AddSingleton<NavigationCoordinator>();
        services.AddTransient<SetupModel>();
        services.AddTransient<SetupViewModel>();
        services.AddTransient<LoginModel>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<OpenShiftModel>();
        services.AddTransient<OpenShiftViewModel>();
        services.AddTransient<OrderScreenModel>();
        services.AddTransient<OrderScreenViewModel>();
        services.AddTransient<CheckoutModel>();
        services.AddTransient<CheckoutViewModel>();
        services.AddTransient<OpenBillsModel>();
        services.AddTransient<OpenBillsViewModel>();
        services.AddTransient<OrdersModel>();
        services.AddTransient<OrdersViewModel>();
        services.AddTransient<TransactionHistoryModel>();
        services.AddTransient<TransactionHistoryViewModel>();
        services.AddTransient<CashLedgerModel>();
        services.AddTransient<CashLedgerViewModel>();
        services.AddTransient<CloseShiftModel>();
        services.AddTransient<CloseShiftViewModel>();
        services.AddTransient<MenuManagementModel>();
        services.AddTransient<MenuManagementViewModel>();
        services.AddTransient<DiningManagementModel>();
        services.AddTransient<DiningManagementViewModel>();
        services.AddTransient<KitchenModel>();
        services.AddTransient<KitchenViewModel>();
        services.AddTransient<ReservationsModel>();
        services.AddTransient<ReservationsViewModel>();
        services.AddTransient<DailyRevenueReportModel>();
        services.AddTransient<DailyRevenueReportViewModel>();
        services.AddTransient<UserManagementModel>();
        services.AddTransient<UserManagementViewModel>();
        services.AddTransient<InventoryManagementModel>();
        services.AddTransient<InventoryManagementViewModel>();
        services.AddTransient<CustomerManagementModel>();
        services.AddTransient<CustomerManagementViewModel>();
        services.AddTransient<PromotionManagementModel>();
        services.AddTransient<PromotionManagementViewModel>();
        services.AddTransient<PricingManagementModel>();
        services.AddTransient<PricingManagementViewModel>();
        services.AddTransient<SettingsModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<FunctionsModel>();
        services.AddTransient<FunctionsViewModel>();
        services.AddTransient<FinancialCorrectionsModel>();
        services.AddTransient<FinancialCorrectionsViewModel>();
        services.AddTransient<EInvoiceOperationsModel>();
        services.AddTransient<EInvoiceOperationsViewModel>();
        services.AddTransient<PaymentReconciliationModel>();
        services.AddTransient<PaymentReconciliationViewModel>();
        services.AddTransient<BranchReportsModel>();
        services.AddTransient<BranchReportsViewModel>();
        services.AddTransient<OnlineOrdersModel>();
        services.AddTransient<OnlineOrdersViewModel>();
        services.AddTransient<WorkforceModel>();
        services.AddTransient<WorkforceViewModel>();
        services.AddTransient<DataProtectionModel>();
        services.AddTransient<DataProtectionViewModel>();
        services.AddTransient<DataOnboardingModel>();
        services.AddTransient<DataOnboardingViewModel>();
        services.AddTransient<HardwareSupportModel>();
        services.AddTransient<HardwareSupportViewModel>();
        services.AddTransient<SupportDiagnosticsModel>();
        services.AddTransient<SupportDiagnosticsViewModel>();
        services.AddTransient<SelfOrdersModel>();
        services.AddTransient<SelfOrdersViewModel>();
        services.AddTransient<WaiterDevicesModel>();
        services.AddTransient<WaiterDevicesViewModel>();
        services.AddTransient<ConnectServerModel>();
        services.AddTransient<ConnectServerViewModel>();
    }
}
