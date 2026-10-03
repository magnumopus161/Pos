namespace Pos.Portal.Web;

public sealed record PortalDesign(string Slug, string Name, string Style, string Headline, string Accent, string Source, string SourceName);

public static class PortalDesignCatalog
{
    public static readonly IReadOnlyList<PortalDesign> All =
    [
        new("zinc", "Zinc / Split", "Trắng zinc · Hero chia đôi · Viền mảnh", "Một quầy hàng.", "Mọi thứ rõ ràng.", "https://ui.shadcn.com", "shadcn/ui"),
        new("slate", "Slate / Cinema", "Slate tối · Video widescreen · Mono", "Quản lý quán.", "Không rối màn hình.", "https://ui.shadcn.com", "shadcn/ui"),
        new("sand", "Navy / Workflow", "Trắng navy · Ba bước vận hành · Flat hoàn toàn", "Từ gọi món", "đến cuối ca.", "https://ui.shadcn.com", "shadcn/ui"),
        new("mint", "Mint / Bento", "Mint nhạt · Lưới 2×2 · Card compact", "Quán nhỏ.", "Workspace đủ dùng.", "https://ui.shadcn.com", "shadcn/ui"),
        new("cobalt", "Cobalt / Product", "Trắng xanh · Hero giữa · Demo rộng", "Nhìn rõ từng đơn.", "Gọn trong một máy.", "https://ui.shadcn.com", "shadcn/ui"),
        new("stone", "Stone / Sidebar", "Stone · Sidebar cố định · Nội dung chia cột", "Một nơi cho", "công việc tại quầy.", "https://ui.shadcn.com", "shadcn/ui"),
        new("rose", "Rose / Portrait", "Rose nhẹ · Ảnh dọc · Story sản phẩm", "Thực đơn rõ ràng.", "Đơn hàng ngăn nắp.", "https://ui.shadcn.com", "shadcn/ui"),
        new("graphite", "Graphite / Panorama", "Graphite tối · Media panorama · Chữ nhỏ", "Không bỏ sót", "nhịp quán hôm nay.", "https://ui.shadcn.com", "shadcn/ui"),
        new("olive", "Olive / Checklist", "Olive · Checklist tính năng · Demo đảo cột", "Gọn để bắt đầu.", "Rõ để vận hành.", "https://ui.shadcn.com", "shadcn/ui"),
        new("indigo", "Indigo / Modules", "Indigo · Navigation rail · Module dạng hàng", "Đơn hàng và dữ liệu.", "Trong một ứng dụng.", "https://ui.shadcn.com", "shadcn/ui"),
        new("copper", "Copper / Showcase", "Copper · Media dọc · Bố cục bất đối xứng", "Bán hàng tại quầy.", "Giữ lịch sử tại máy.", "https://ui.shadcn.com", "shadcn/ui"),
        new("ice", "Ice / Overview", "Ice · Thanh thông tin · Tổng quan dashboard", "ORKOI cho quán.", "Nhẹ phần thu ngân.", "https://ui.shadcn.com", "shadcn/ui")
    ];
}
