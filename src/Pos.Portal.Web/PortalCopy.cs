using System.Globalization;

namespace Pos.Portal.Web;

/// <summary>Vietnamese copy shared by the price cards, the comparison table and the guides.</summary>
public static class PortalCopy
{
    /// <summary>Every module that can appear on the comparison table, in display order.</summary>
    public static readonly string[] Modules =
    [
        "sales",
        "backup",
        "tables",
        "kitchen",
        "inventory",
        "loyalty",
        "promotions",
        "reports",
        "multi-branch-reports",
    ];

    // The three everyday workflows are one signed 'sales' entitlement, not separate licence switches.
    public static IReadOnlyList<(string Module, string Label)> ComparisonRows { get; } =
    [
        ("sales", "Quản lý món và thực đơn"),
        ("sales", "Bán hàng và thanh toán"),
        ("sales", "Đơn hàng và bill đang mở"),
        .. Modules.Where(module => module != "sales").Select(module => (module, ModuleLabel(module))),
    ];

    public static string FormatVnd(int value) =>
        string.Create(CultureInfo.GetCultureInfo("vi-VN"), $"{value:N0} đ");

    public static string PlanDescription(string code) => code switch
    {
        "mini" => "Quán bán tại quầy, không quản lý bàn; mua một lần, chạy local/offline.",
        "lite" => "Đủ quản lý món, bán hàng, đơn hàng, bàn/khu vực và backup local.",
        "standard" => "Gồm toàn bộ Lite; thêm bếp/bar và khuyến mãi khi quán cần.",
        "pro-fnb" => "Quán vừa hoặc chuỗi nhỏ local-first cần kho, loyalty và tổng hợp báo cáo file.",
        _ => "Gói license local/offline của Pos.",
    };

    public static string ModuleLabel(string module) => module switch
    {
        "sales" => "Bán hàng tại quầy",
        "backup" => "Backup/restore dữ liệu local",
        "tables" => "Bàn/khu vực và chuyển bàn",
        "kitchen" => "Bếp/bar và phiếu chế biến",
        "inventory" => "Kho, công thức và nhà cung cấp",
        "loyalty" => "Khách hàng, tích điểm và hạng",
        "promotions" => "Khuyến mãi, coupon, combo",
        "reports" => "Báo cáo doanh thu và vận hành",
        "multi-branch-reports" => "Tổng hợp chi nhánh bằng file",
        _ => module,
    };
}
