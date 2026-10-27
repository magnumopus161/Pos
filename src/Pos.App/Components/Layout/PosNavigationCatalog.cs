using Pos.Core;

namespace Pos.App.Components.Layout;

public sealed record PosNavigationItem(string Label, string Icon, string Href, string Route, bool Exact, PosPermission Permission);

/// <summary>Single route catalogue and visibility policy shared by desktop and mobile navigation.</summary>
internal static class PosNavigationCatalog
{
    public static readonly PosNavigationItem[] Items =
    [
        new("Bán hàng", "shopping-cart", "/", string.Empty, true, PosPermission.SalesAccess),
        new("Bill đang mở", "bookmark", "/bills", "bills", false, PosPermission.SalesAccess),
        new("Đặt bàn", "calendar", "/reservations", "reservations", false, PosPermission.ReservationsView),
        new("QR tự gọi món", "qr-code", "/self-orders", "self-orders", false, PosPermission.SettingsManage),
        new("Thiết bị phục vụ LAN", "send", "/waiter-devices", "waiter-devices", false, PosPermission.SettingsManage),
        new("Đơn online", "globe", "/online-orders", "online-orders", false, PosPermission.OnlineOrdersManage),
        new("Đơn hàng", "receipt", "/orders", "orders", false, PosPermission.ReportsOrders),
        new("Lịch sử", "history", "/history", "history", false, PosPermission.ReportsHistory),
        new("Sổ quỹ", "banknote", "/cash-ledger", "cash-ledger", false, PosPermission.CashLedgerView),
        new("Kết ca", "clock", "/close-shift", "close-shift", false, PosPermission.ShiftsClose),
        new("Nhân sự", "user-plus", "/workforce", "workforce", false, PosPermission.AttendanceClock),
        new("Hủy / hoàn tiền", "repeat", "/financial-corrections", "financial-corrections", false, PosPermission.FinancialCorrectionsView),
        new("Đối soát thanh toán", "wallet-cards", "/payment-reconciliation", "payment-reconciliation", false, PosPermission.PaymentReconciliationView),
        new("Hóa đơn điện tử", "file-text", "/einvoices", "einvoices", false, PosPermission.InvoicesManage),
        new("Báo cáo", "trending-up", "/reports/daily", "reports/daily", false, PosPermission.ReportsOrders),
        new("Báo cáo chi nhánh", "git-branch", "/branch-reports", "branch-reports", false, PosPermission.ReportsOrders),
        new("Khuyến mãi", "badge-check", "/promotions", "promotions", false, PosPermission.PromotionsManage),
        new("Khách hàng", "heart", "/customers", "customers", false, PosPermission.CustomersManage),
        new("Bảng giá", "credit-card", "/pricing", "pricing", false, PosPermission.PricingManage),
        new("Quản lý món", "layout-grid", "/menu-management", "menu-management", false, PosPermission.CatalogManage),
        new("Bar / bếp", "coffee", "/kitchen", "kitchen", false, PosPermission.KitchenManage),
        new("Bàn", "circle", "/tables", "tables", false, PosPermission.DiningManage),
        new("Kho", "folder", "/inventory", "inventory", false, PosPermission.SettingsManage),
        new("Cài đặt", "settings", "/settings", "settings", false, PosPermission.SettingsManage),
        new("Kiểm tra thiết bị", "telescope", "/hardware-support", "hardware-support", false, PosPermission.SettingsManage),
        new("Sao lưu dữ liệu", "upload", "/data-protection", "data-protection", false, PosPermission.DataBackupManage),
        new("Nhập dữ liệu", "download", "/data-onboarding", "data-onboarding", false, PosPermission.DataImportManage),
        new("Hỗ trợ", "message-circle", "/support", "support", false, PosPermission.SupportDiagnostics),
        new("Tài khoản", "user", "/users", "users", false, PosPermission.UsersManage),
    ];

    internal static bool SubscriptionEnabled(string href, LicenseStatus? license)
    {
        var module = SubscriptionAccess.RequiredModuleForPath(href);
        // Licence enforcement removed: a missing licence snapshot no longer hides a route.
        return module is null || license is null || SubscriptionAccess.AllowsExistingOrSubscription(license, module);
    }

    internal static bool FeatureEnabled(string href, FeatureToggleSettings features) => href switch
    {
        "/reservations" => features.ReservationsEnabled,
        "/self-orders" => features.SelfOrderEnabled,
        "/online-orders" => features.OnlineOrdersEnabled,
        "/orders" or "/history" or "/reports/daily" => features.ReportsEnabled,
        "/cash-ledger" => features.CashLedgerEnabled,
        "/close-shift" => features.ShiftsEnabled,
        "/workforce" => features.WorkforceEnabled,
        "/financial-corrections" => features.FinancialCorrectionsEnabled,
        "/payment-reconciliation" => features.PaymentReconciliationEnabled,
        "/einvoices" => features.EInvoicesEnabled,
        "/branch-reports" => features.BranchReportsEnabled && features.ReportsEnabled,
        "/promotions" => features.PromotionsEnabled,
        "/customers" => features.CustomersEnabled,
        "/pricing" => features.PricingEnabled,
        "/tables" => features.DiningEnabled,
        "/inventory" => features.InventoryEnabled,
        "/hardware-support" => features.HardwareSupportEnabled,
        "/data-protection" => features.DataProtectionEnabled,
        "/data-onboarding" => features.DataOnboardingEnabled,
        "/support" => features.SupportEnabled,
        _ => true,
    }; 

    private static readonly string[] FrequentPaths =
        ["/", "/bills", "/tables", "/orders", "/kitchen", "/history", "/reports/daily", "/cash-ledger", "/close-shift", "/reservations"];

    /// <summary>Role-neutral: a LAN Client sees exactly the Server's navigation for the same account.</summary>
    internal static bool CanSee(PosNavigationItem item, Func<PosPermission, bool> hasPermission,
        FeatureToggleSettings features, LicenseStatus? license) =>
        SubscriptionEnabled(item.Href, license) && FeatureEnabled(item.Href, features) &&
        (hasPermission(item.Permission) ||
         (item.Href == "/kitchen" && hasPermission(PosPermission.SalesAccess)) ||
         (item.Href == "/users" && hasPermission(PosPermission.RolesManage)));

    internal static IReadOnlyList<PosNavigationItem> FrequentItems(IEnumerable<PosNavigationItem> visible)
    {
        var byPath = visible.ToDictionary(item => item.Href, StringComparer.Ordinal);
        return FrequentPaths.Where(byPath.ContainsKey).Take(4).Select(path => byPath[path]).ToArray();
    }

    /// <summary>The launcher route. It is a shell page, deliberately not part of <see cref="Items"/>.</summary>
    internal const string FunctionsPath = "/functions";

    internal static readonly string[] GroupOrder =
        ["Bán hàng & phục vụ", "Đơn & tiền", "Báo cáo", "Khách hàng & giá", "Thực đơn & kho", "Hệ thống & nhân sự"];

    /// <summary>Short label for a bottom-bar tab; the long sidebar label would wrap in a 1/5-width tab.</summary>
    internal static string TabLabel(PosNavigationItem item) => item.Href switch
    {
        "/bills" => "Bill",
        "/kitchen" => "Bar/bếp",
        "/reports/daily" => "Báo cáo",
        _ => item.Label
    };

    internal static string GroupFor(string path) => path switch
    {
        "/" or "/bills" or "/tables" or "/reservations" or "/kitchen" or "/online-orders" or "/self-orders" or "/waiter-devices" => "Bán hàng & phục vụ",
        "/orders" or "/history" or "/cash-ledger" or "/close-shift" or "/financial-corrections" or "/payment-reconciliation" or "/einvoices" => "Đơn & tiền",
        "/reports/daily" or "/branch-reports" => "Báo cáo",
        "/customers" or "/promotions" or "/pricing" => "Khách hàng & giá",
        "/menu-management" or "/inventory" => "Thực đơn & kho",
        _ => "Hệ thống & nhân sự"
    };
}
