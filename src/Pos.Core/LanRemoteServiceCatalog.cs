namespace Pos.Core;

/// <summary>
/// Allowlist of shared service contracts a LAN Client may use through the remote service layer.
/// Permissions mirror the routes whose pages consume the contract (the Server UI router applies the
/// same gate). The Server's own service graph, including its Authorized* wrappers, still runs for
/// every call with the remote actor. Contracts that hold Server UI state (Cart-bound workspaces,
/// checkout gateways), secrets or the database itself are deliberately absent.
/// </summary>
public static class LanRemoteServiceCatalog
{
    private static LanRemoteServiceRule Rule<T>(params PosPermission[] anyPermission) => new(typeof(T), anyPermission);
    private static LanRemoteServiceRule NoShift<T>(params PosPermission[] anyPermission) => new(typeof(T), anyPermission, RequiresOpenShift: false);
    private static IReadOnlyDictionary<string, IReadOnlyList<PosPermission>> MethodPermissions(
        params (string Method, PosPermission[] Any)[] requirements) => requirements.ToDictionary(
            item => item.Method, item => (IReadOnlyList<PosPermission>)item.Any, StringComparer.Ordinal);

    private static readonly PosPermission[] Catalogue =
    [
        PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.CatalogManage, PosPermission.SettingsManage,
        PosPermission.PricingManage, PosPermission.OnlineOrdersManage, PosPermission.PromotionsManage,
    ];

    public static IReadOnlyList<LanRemoteServiceRule> Rules { get; } =
    [
        // Session and shell. The shift itself is opened through this contract, so it cannot require one.
        NoShift<ILanRemoteSessionService>(),
        // AuthorizedSettingsStore checks each setting; route admission and open-shift templates need it before a shift exists.
        NoShift<ISettingsStore>(),
        Rule<ISubscriptionWriteAccess>(),

        // Sales
        Rule<IOrderStore>(PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.ReportsOrders,
            PosPermission.ReportsHistory, PosPermission.SettingsManage, PosPermission.ReservationsView,
            PosPermission.ShiftsClose, PosPermission.FinancialCorrectionsView, PosPermission.CustomersManage),
        Rule<IProductStore>(Catalogue),
        Rule<ICategoryStore>(Catalogue),
        Rule<IOptionGroupStore>(Catalogue),
        Rule<IProductOptionAssignmentStore>(Catalogue),
        Rule<IComboStore>(Catalogue),
        Rule<IDiningTableStore>(PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.DiningManage,
            PosPermission.ReservationsView, PosPermission.SettingsManage),
        Rule<IOpenBillStore>(PosPermission.SalesAccess, PosPermission.SalesCheckout),
        Rule<ITableReservationClient>(PosPermission.SalesAccess),
        Rule<IKitchenTicketStore>(PosPermission.SalesAccess, PosPermission.KitchenManage),
        Rule<IInventoryStore>(PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.SettingsManage, PosPermission.CatalogManage),
        Rule<IPricingStore>(PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.PricingManage),
        Rule<ICustomerStore>(PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.CustomersManage,
            PosPermission.CustomersLookup, PosPermission.ReservationsView, PosPermission.ReservationsManage),
        Rule<ICustomerTierStore>(PosPermission.CustomersManage, PosPermission.SalesAccess),
        new(typeof(ILoyaltyBalanceReader), [PosPermission.SalesAccess, PosPermission.SalesCheckout],
            AllowedMethods: [nameof(ILoyaltyBalanceReader.AvailablePointsAsync)],
            MethodAnyPermissions: MethodPermissions((nameof(ILoyaltyBalanceReader.AvailablePointsAsync),
                [PosPermission.CustomersLookup, PosPermission.CustomersManage]))),
        new(typeof(ILoyaltyLedgerStore), [PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.CustomersManage],
            AllowedMethods: [nameof(ILoyaltyLedgerStore.AvailablePointsAsync), nameof(ILoyaltyLedgerStore.EntriesAsync),
                nameof(ILoyaltyLedgerStore.EarnedPointsAsync)],
            MethodAnyPermissions: MethodPermissions(
                (nameof(ILoyaltyLedgerStore.AvailablePointsAsync), [PosPermission.CustomersLookup, PosPermission.CustomersManage]),
                (nameof(ILoyaltyLedgerStore.EntriesAsync), [PosPermission.CustomersManage]),
                (nameof(ILoyaltyLedgerStore.EarnedPointsAsync), [PosPermission.CustomersManage]))),
        new(typeof(ILanLoyaltyReservationService), [PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.PromotionsManage],
            AllowedMethods: [nameof(ILanLoyaltyReservationService.ReleaseOwnPendingAsync), nameof(ILanLoyaltyReservationService.RecoverPendingAsync)],
            NoShiftMethods: [nameof(ILanLoyaltyReservationService.ReleaseOwnPendingAsync)],
            MethodAnyPermissions: MethodPermissions(
                (nameof(ILanLoyaltyReservationService.ReleaseOwnPendingAsync), [PosPermission.SalesAccess, PosPermission.SalesCheckout]),
                (nameof(ILanLoyaltyReservationService.RecoverPendingAsync), [PosPermission.PromotionsManage]))),
        new(typeof(ICouponStore), [PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.PromotionsManage],
            AllowedMethods: [nameof(ICouponStore.AllAsync), nameof(ICouponStore.FindActiveByCodeAsync), nameof(ICouponStore.SaveAsync)],
            MethodAnyPermissions: MethodPermissions(
                (nameof(ICouponStore.AllAsync), [PosPermission.PromotionsManage]),
                (nameof(ICouponStore.SaveAsync), [PosPermission.PromotionsManage]))),
        new(typeof(IPromotionStore), [PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.PromotionsManage],
            AllowedMethods: [nameof(IPromotionStore.ActiveAsync), nameof(IPromotionStore.AllAsync), nameof(IPromotionStore.SaveAsync)],
            MethodAnyPermissions: MethodPermissions(
                (nameof(IPromotionStore.AllAsync), [PosPermission.PromotionsManage]),
                (nameof(IPromotionStore.SaveAsync), [PosPermission.PromotionsManage]))),
        Rule<IDiscountAuditStore>(PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.ReportsOrders, PosPermission.ReportsHistory),
        Rule<IManagerApprovalService>(),
        Rule<IReservationService>(PosPermission.ReservationsView, PosPermission.ReservationsManage, PosPermission.ReservationsDeposits,
            PosPermission.SalesAccess, PosPermission.SalesCheckout),

        // Peripherals are the ones attached to the Server device.
        Rule<IReceiptPrinter>(PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.ReceiptsReprint,
            PosPermission.ReportsOrders, PosPermission.ReportsHistory, PosPermission.SettingsManage),
        Rule<ICupLabelPrinter>(PosPermission.SalesAccess, PosPermission.SettingsManage),
        Rule<ICashDrawer>(PosPermission.SalesCheckout, PosPermission.CashDrawerOpen, PosPermission.SettingsManage),
        Rule<IReceiptCompletionService>(PosPermission.SalesCheckout, PosPermission.ReceiptsReprint, PosPermission.ReportsHistory,
            PosPermission.ReportsOrders, PosPermission.InvoicesIssue, PosPermission.InvoicesManage),

        // Money and shift
        Rule<ICashLedgerService>(PosPermission.CashLedgerView, PosPermission.CashLedgerCreate, PosPermission.CashLedgerReverse, PosPermission.ShiftsClose),
        Rule<IFinancialCorrectionService>(PosPermission.FinancialCorrectionsView, PosPermission.FinancialCorrect, PosPermission.FinancialApprove,
            PosPermission.ReportsHistory, PosPermission.ReportsOrders),
        Rule<ICloseShiftService>(PosPermission.ShiftsClose, PosPermission.ReportsHistory),
        Rule<IPaymentReconciliationService>(PosPermission.PaymentReconciliationView, PosPermission.PaymentReconciliationResolve),
        Rule<IEInvoiceOperationsService>(PosPermission.InvoicesManage, PosPermission.InvoicesIssue),

        // Reports
        Rule<IDailyRevenueReportService>(PosPermission.ReportsOrders, PosPermission.ReportsHistory, PosPermission.ShiftsClose),
        Rule<IBranchReportService>(PosPermission.ReportsOrders, PosPermission.DataImportManage),
        Rule<IWorkSessionReportStore>(PosPermission.ReportsHistory),

        // Fulfilment
        Rule<IOnlineOrderStore>(PosPermission.OnlineOrdersManage),
        Rule<IOnlineOrderWorkflow>(PosPermission.OnlineOrdersManage),
        Rule<ISelfOrderWorkflow>(PosPermission.SettingsManage),
        Rule<ISelfOrderLanHost>(PosPermission.SettingsManage),
        Rule<IWaiterWorkflow>(PosPermission.SettingsManage),

        // People
        Rule<IWorkforceStore>(PosPermission.AttendanceClock, PosPermission.AttendanceView, PosPermission.AttendanceManage,
            PosPermission.ScheduleManage, PosPermission.WorkforceExport),
        // Account listing for workforce/admin screens; account writes only through IUserAdministration.
        new(typeof(IUserStore), [PosPermission.AttendanceClock, PosPermission.AttendanceView, PosPermission.UsersManage],
            DeniedMethods: ["SaveAsync", "SaveManagedAsync", "TryCreateFirstAsync"]),
        Rule<IUserAdministration>(PosPermission.UsersManage),
        Rule<IRoleAdministration>(PosPermission.RolesManage, PosPermission.UsersManage),

        // Administration of the Server device, performed remotely with the same permissions as on the Server.
        Rule<IProtectedCredentialStore>(PosPermission.SettingsManage),
        Rule<IPaymentConfigurationService>(PosPermission.SettingsManage),
        Rule<IEInvoiceProvider>(PosPermission.SettingsManage, PosPermission.InvoicesManage, PosPermission.InvoicesIssue),
        Rule<IHardwareSupportService>(PosPermission.SettingsManage),
        Rule<ISupportDiagnosticsService>(PosPermission.SupportDiagnostics),
        Rule<IDistributionService>(PosPermission.SupportDiagnostics, PosPermission.SettingsManage),
        Rule<IDataProtectionService>(PosPermission.DataBackupManage, PosPermission.ShiftsClose),
        Rule<IDataOnboardingService>(PosPermission.DataImportManage),
    ];
}
