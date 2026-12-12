using Pos.Core;

namespace Pos.Uno.Services;

public enum PosRoute
{
    Setup,
    Login,
    OpenShift,
    OrderScreen,
    Checkout,
    OpenBills,
    Orders,
    TransactionHistory,
    CashLedger,
    CloseShift,
    MenuManagement,
    DiningManagement,
    Kitchen,
    Reservations,
    DailyRevenueReport,
    UserManagement,
    InventoryManagement,
    CustomerManagement,
    PromotionManagement,
    PricingManagement,
    Settings,
    Functions,
    FinancialCorrections,
    EInvoiceOperations,
    PaymentReconciliation,
    BranchReports,
    OnlineOrders,
    Workforce,
    DataProtection,
    DataOnboarding,
    HardwareSupport,
    SupportDiagnostics,
    SelfOrders,
    WaiterDevices,
    ConnectServer,
    AccessDenied,
    Phase2Placeholder
}

public sealed record PosNavDestination(
    string Label,
    string Href,
    string SymbolGlyph,
    PosRoute Route,
    PosPermission Permission,
    bool IsImplementedInPhase1 = false,
    IReadOnlyList<PosPermission>? AnyOfPermissions = null,
    bool ServerRolesOnly = false,
    bool ClientRolesOnly = false);

public sealed record NavigationChangedEventArgs(
    PosRoute Route,
    string Href,
    string? Title = null,
    string? Message = null);

/// <summary>
/// Centralized route guard and navigation coordinator mirroring <c>AppRouteView.razor</c>
/// and <c>PosNavigationCatalog</c> for Uno Platform.
/// </summary>
public sealed class NavigationCoordinator
{
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;
    private readonly Cart _cart;
    private readonly Stack<(PosRoute Route, string Href, string? Title)> _history = new();
    private readonly PosAppRole _role;

    public static readonly IReadOnlyList<PosNavDestination> Catalog =
    [
        new("Bán hàng", "/", "\uE7BF", PosRoute.OrderScreen, PosPermission.SalesAccess, IsImplementedInPhase1: true),
        new("Bill đang mở", "/bills", "\uE8A5", PosRoute.OpenBills, PosPermission.SalesAccess, IsImplementedInPhase1: true),
        new("Đặt bàn", "/reservations", "\uE787", PosRoute.Reservations, PosPermission.ReservationsView, IsImplementedInPhase1: true),
        new("Đơn online", "/online-orders", "\uE774", PosRoute.OnlineOrders, PosPermission.OnlineOrdersManage, IsImplementedInPhase1: true),
        new("Đơn hàng", "/orders", "\uE8C8", PosRoute.Orders, PosPermission.ReportsOrders, IsImplementedInPhase1: true),
        new("Lịch sử", "/history", "\uE81C", PosRoute.TransactionHistory, PosPermission.ReportsHistory, IsImplementedInPhase1: true),
        new("Sổ quỹ", "/cash-ledger", "\uE8C7", PosRoute.CashLedger, PosPermission.CashLedgerView, IsImplementedInPhase1: true),
        new("Kết ca", "/close-shift", "\uE823", PosRoute.CloseShift, PosPermission.ShiftsClose, IsImplementedInPhase1: true),
        new("Nhân sự", "/workforce", "\uE779", PosRoute.Workforce, PosPermission.AttendanceClock, IsImplementedInPhase1: true,
            AnyOfPermissions:
            [
                PosPermission.AttendanceClock, PosPermission.AttendanceView, PosPermission.AttendanceManage,
                PosPermission.ScheduleManage, PosPermission.WorkforceExport
            ]),
        new("Hủy / hoàn tiền", "/financial-corrections", "\uE8EE", PosRoute.FinancialCorrections, PosPermission.FinancialCorrectionsView, IsImplementedInPhase1: true),
        new("Đối soát thanh toán", "/payment-reconciliation", "\uE8C7", PosRoute.PaymentReconciliation, PosPermission.PaymentReconciliationView, IsImplementedInPhase1: true),
        new("Hóa đơn điện tử", "/einvoices", "\uE8A5", PosRoute.EInvoiceOperations, PosPermission.InvoicesManage, IsImplementedInPhase1: true),
        new("Báo cáo", "/reports/daily", "\uE9D2", PosRoute.DailyRevenueReport, PosPermission.ReportsOrders, IsImplementedInPhase1: true),
        new("Báo cáo chi nhánh", "/branch-reports", "\uE9D9", PosRoute.BranchReports, PosPermission.ReportsOrders, IsImplementedInPhase1: true),
        new("Quản lý món", "/menu-management", "\uE8A9", PosRoute.MenuManagement, PosPermission.CatalogManage, IsImplementedInPhase1: true),
        new("Bar / bếp", "/kitchen", "\uE70F", PosRoute.Kitchen, PosPermission.KitchenManage, IsImplementedInPhase1: true),
        new("Bàn", "/tables", "\uE8F1", PosRoute.DiningManagement, PosPermission.DiningManage, IsImplementedInPhase1: true),
        new("Kho", "/inventory", "\uE8B7", PosRoute.InventoryManagement, PosPermission.SettingsManage, IsImplementedInPhase1: true),
        new("Khách hàng", "/customers", "\uE716", PosRoute.CustomerManagement, PosPermission.CustomersManage, IsImplementedInPhase1: true),
        new("Khuyến mãi", "/promotions", "\uE8EC", PosRoute.PromotionManagement, PosPermission.PromotionsManage, IsImplementedInPhase1: true),
        new("Bảng giá", "/pricing", "\uE8EF", PosRoute.PricingManagement, PosPermission.PricingManage, IsImplementedInPhase1: true),
        new("Tài khoản", "/users", "\uE77B", PosRoute.UserManagement, PosPermission.UsersManage, IsImplementedInPhase1: true),
        new("Cài đặt", "/settings", "\uE713", PosRoute.Settings, PosPermission.SettingsManage, IsImplementedInPhase1: true),
        new("Kiểm tra thiết bị", "/hardware-support", "\uE7F4", PosRoute.HardwareSupport, PosPermission.SettingsManage, IsImplementedInPhase1: true),
        new("Sao lưu dữ liệu", "/data-protection", "\uE898", PosRoute.DataProtection, PosPermission.DataBackupManage, IsImplementedInPhase1: true),
        new("Nhập dữ liệu", "/data-onboarding", "\uE896", PosRoute.DataOnboarding, PosPermission.DataImportManage, IsImplementedInPhase1: true),
        new("Hỗ trợ", "/support", "\uE897", PosRoute.SupportDiagnostics, PosPermission.SupportDiagnostics, IsImplementedInPhase1: true),
        new("QR tự gọi món", "/self-orders", "\uED14", PosRoute.SelfOrders, PosPermission.SettingsManage, IsImplementedInPhase1: true),
        // The two LAN entries belong to opposite roles: a Client joins a server, a Server pairs waiter devices.
        // Showing both on every machine made operators open the one that cannot do anything here.
        new("Thiết bị phục vụ", "/waiter-devices", "\uE8EA", PosRoute.WaiterDevices, PosPermission.SettingsManage, IsImplementedInPhase1: true,
            ServerRolesOnly: true),
        new("Kết nối máy chủ LAN", "/connect-server", "\uE704", PosRoute.ConnectServer, PosPermission.SettingsManage, IsImplementedInPhase1: true,
            ClientRolesOnly: true),
    ];

    public NavigationCoordinator(IPosSession auth, ISettingsStore settings, Cart cart, IPosAppRuntime? runtime = null)
    {
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _cart = cart ?? throw new ArgumentNullException(nameof(cart));
        _role = runtime?.Role ?? PosAppRole.Local;
    }

    public PosRoute CurrentRoute { get; private set; } = PosRoute.Login;
    public string CurrentHref { get; private set; } = "/login";
    public string? CurrentTitle { get; private set; }
    public bool CanGoBack => _history.Count > 0;

    public event EventHandler<NavigationChangedEventArgs>? Navigated;
    public event EventHandler? DestinationsChanged;

    public void NotifyDestinationsChanged() => DestinationsChanged?.Invoke(this, EventArgs.Empty);

    public async Task<PosRoute> ResolveAndNavigateAsync(string? targetHref = null)
    {
        if (string.Equals(targetHref, "/connect-server", StringComparison.OrdinalIgnoreCase))
        {
            if (_auth.IsAuthenticated && !_auth.HasPermission(PosPermission.SettingsManage))
                return SetRoute(PosRoute.AccessDenied, "/access-denied", "Không có quyền truy cập");
            if (_role != PosAppRole.LanClient)
                return SetRoute(PosRoute.AccessDenied, "/access-denied", "Máy này là máy chủ LAN",
                    message: "Máy chủ tự phục vụ dữ liệu, không cần ghép nối. Ghép thiết bị phục vụ tại mục Thiết bị phục vụ.");
            return SetRoute(PosRoute.ConnectServer, "/connect-server", "Kết nối máy chủ LAN",
                pushHistory: _auth.IsAuthenticated && _auth.HasOpenShift);
        }

        if (await _auth.NeedsSetupAsync().ConfigureAwait(false))
            return SetRoute(PosRoute.Setup, "/setup", "Thiết lập quản trị viên", clearHistory: true);

        if (!_auth.IsAuthenticated)
        {
            if (!string.IsNullOrWhiteSpace(targetHref))
                _auth.RememberRequestedPath(targetHref);
            return SetRoute(PosRoute.Login, "/login", "Đăng nhập", clearHistory: true);
        }

        if (!_auth.HasOpenShift)
            return SetRoute(PosRoute.OpenShift, "/open-shift", "Mở ca làm việc", clearHistory: true);

        var requested = string.IsNullOrWhiteSpace(targetHref) ? _auth.TakeDestination() : targetHref;
        if (string.Equals(requested, "/store-setup", StringComparison.OrdinalIgnoreCase))
            requested = "/data-onboarding";

        if (string.Equals(requested, "/checkout", StringComparison.OrdinalIgnoreCase))
        {
            if (!_auth.HasPermission(PosPermission.SalesCheckout))
                return SetRoute(PosRoute.AccessDenied, "/access-denied", "Không có quyền truy cập");
            if (_cart.IsEmpty)
                return SetRoute(PosRoute.OrderScreen, "/", "Bán hàng", clearHistory: true);
            return SetRoute(PosRoute.Checkout, "/checkout", "Thanh toán", pushHistory: true);
        }

        if (string.Equals(requested, "/functions", StringComparison.OrdinalIgnoreCase))
            return SetRoute(PosRoute.Functions, "/functions", "Chức năng", pushHistory: CurrentRoute != PosRoute.Functions);

        var item = Catalog.FirstOrDefault(x => string.Equals(x.Href, requested, StringComparison.OrdinalIgnoreCase));
        if (item is not null)
        {
            var allowed = IsDestinationAllowed(item);
            if (!allowed)
                return SetRoute(PosRoute.AccessDenied, "/access-denied", "Không có quyền truy cập");
            if (!IsRoleAllowed(item))
                return SetRoute(PosRoute.AccessDenied, "/access-denied", "Mục này thuộc máy khác",
                    message: item.ServerRolesOnly
                        ? "Thiết bị phục vụ chỉ quản lý trên máy chủ LAN. Máy này là máy khách — mở Kết nối máy chủ LAN để ghép nối."
                        : "Kết nối máy chủ LAN chỉ dùng trên máy khách. Máy này là máy chủ — quản lý thiết bị tại Thiết bị phục vụ.");
            FeatureToggleSettings toggles;
            try { toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false); }
            catch { toggles = new FeatureToggleSettings(); }
            if (!IsFeatureEnabled(item.Href, toggles))
                return SetRoute(PosRoute.OrderScreen, "/", "Bán hàng", clearHistory: true);
            return SetRoute(item.Route, item.Href, item.Label, clearHistory: item.Route == PosRoute.OrderScreen, pushHistory: item.Route != PosRoute.OrderScreen);
        }

        if (!_auth.HasPermission(PosPermission.SalesAccess))
            return SetRoute(PosRoute.AccessDenied, "/access-denied", "Không có quyền truy cập");

        return SetRoute(PosRoute.OrderScreen, "/", "Bán hàng", clearHistory: true);
    }

    public Task<PosRoute> NavigateToCheckoutAsync() => ResolveAndNavigateAsync("/checkout");

    public async Task<IReadOnlyList<PosNavDestination>> GetVisibleDestinationsAsync()
    {
        if (!_auth.IsAuthenticated) return [];
        FeatureToggleSettings toggles;
        try { toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false); }
        catch { toggles = new FeatureToggleSettings(); }

        return Catalog
            .Where(item => IsFeatureEnabled(item.Href, toggles) && IsDestinationAllowed(item) && IsRoleAllowed(item))
            .ToArray();
    }

    /// <summary>
    /// A LAN entry only makes sense on its own role: joining a server is a Client task, pairing waiter phones is a
    /// Server task. Local behaves like a Server because it hosts the shop database.
    /// </summary>
    private bool IsRoleAllowed(PosNavDestination item) => IsHrefAllowedOnRole(item.Href, _role);

    /// <summary>Role rule for the two LAN entries, exposed so a test can check it without a live server.</summary>
    public static bool IsHrefAllowedOnRole(string href, PosAppRole role) => href switch
    {
        "/waiter-devices" => role != PosAppRole.LanClient,
        "/connect-server" => role == PosAppRole.LanClient,
        _ => true
    };

    /// <summary>
    /// A destination is reachable when the operator holds its primary permission or any of its declared
    /// alternatives; a workforce supervisor who reviews rosters but never clocks in must still get the entry.
    /// </summary>
    private bool IsDestinationAllowed(PosNavDestination item)
        => _auth.HasPermission(item.Permission)
           || (item.AnyOfPermissions?.Any(_auth.HasPermission) ?? false)
           || (item.Href == "/kitchen" && _auth.HasPermission(PosPermission.SalesAccess))
           || (item.Href == "/users" && _auth.HasPermission(PosPermission.RolesManage));

    public Task NavigateToDestinationAsync(PosNavDestination destination)
        => ResolveAndNavigateAsync(destination.Href);

    public void GoBack()
    {
        if (_history.Count == 0) return;
        var previous = _history.Pop();
        CurrentRoute = previous.Route;
        CurrentHref = previous.Href;
        CurrentTitle = previous.Title;
        Navigated?.Invoke(this, new(previous.Route, previous.Href, previous.Title));
    }

    public void Logout()
    {
        _cart.Clear();
        _auth.Logout();
        SetRoute(PosRoute.Login, "/login", "Đăng nhập", clearHistory: true);
    }

    private PosRoute SetRoute(PosRoute route, string href, string? title, bool clearHistory = false, bool pushHistory = false,
        string? message = null)
    {
        if (clearHistory)
        {
            _history.Clear();
        }
        else if (pushHistory && !string.Equals(CurrentHref, href, StringComparison.OrdinalIgnoreCase) &&
                 (CurrentRoute == PosRoute.OrderScreen || (route == PosRoute.Checkout && CurrentRoute == PosRoute.OpenBills)))
        {
            _history.Push((CurrentRoute, CurrentHref, CurrentTitle));
        }

        CurrentRoute = route;
        CurrentHref = href;
        CurrentTitle = title;
        Navigated?.Invoke(this, new(route, href, title, message));
        return route;
    }

    private static bool IsFeatureEnabled(string href, FeatureToggleSettings features) => href switch
    {
        "/reservations" => features.ReservationsEnabled,
        "/online-orders" => features.OnlineOrdersEnabled,
        "/orders" or "/history" or "/reports/daily" => features.ReportsEnabled,
        "/branch-reports" => features.BranchReportsEnabled && features.ReportsEnabled,
        "/cash-ledger" => features.CashLedgerEnabled,
        "/close-shift" => features.ShiftsEnabled,
        "/workforce" => features.WorkforceEnabled,
        "/financial-corrections" => features.FinancialCorrectionsEnabled,
        "/payment-reconciliation" => features.PaymentReconciliationEnabled,
        "/einvoices" => features.EInvoicesEnabled,
        "/tables" => features.DiningEnabled,
        "/inventory" => features.InventoryEnabled,
        "/customers" => features.CustomersEnabled,
        "/promotions" => features.PromotionsEnabled,
        "/pricing" => features.PricingEnabled,
        "/hardware-support" => features.HardwareSupportEnabled,
        "/data-protection" => features.DataProtectionEnabled,
        "/data-onboarding" => features.DataOnboardingEnabled,
        "/support" => features.SupportEnabled,
        "/self-orders" => features.SelfOrderEnabled,
        _ => true
    };
}
