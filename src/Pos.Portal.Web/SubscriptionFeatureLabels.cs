namespace Pos.Portal.Web;

/// <summary>Human-readable rows for the subscription entitlement catalogue; order is shared by every card.</summary>
public static class SubscriptionFeatureLabels
{
    public static IReadOnlyList<(string Code, string Label)> All { get; } =
    [
        ("sales", "Quản lý món và thực đơn"),
        ("sales", "Bán hàng và thanh toán"),
        ("sales", "Đơn hàng và bill đang mở"),
        ("backup", "Backup dữ liệu"),
        ("reports", "Báo cáo cơ bản"),
        ("tables", "Bàn ăn và khu vực"),
        ("reservations", "Đặt bàn"),
        ("promotions", "Khuyến mãi"),
        ("customer-profiles", "Hồ sơ khách hàng"),
        ("self-order", "QR tự gọi món"),
        ("waiter-lan", "Thiết bị phục vụ LAN"),
        ("workforce", "Nhân sự"),
        ("advanced-pricing", "Giá và phụ phí nâng cao"),
        ("inventory", "Kho và nguyên liệu"),
        ("loyalty", "Tích điểm"),
        ("multi-branch-reports", "Báo cáo chi nhánh bằng file"),
    ];
}
