using System.Windows.Automation;
using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("UiAudit")]
[NonParallelizable]
public sealed class UnoUiLayoutAndScrollAuditTests
{
    [Test]
    public async Task OperationalRoutes_HaveNoDoubleScrollOrHorizontalOverflowAtDesktopAndNarrowSizes()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.EnableAllFeaturesAsync(dbPath);
            var admin = await UnoTestSeeds.SeedAdminAsync(dbPath);
            await UnoTestSeeds.SeedDiningAreaWithTablesAsync(dbPath);
            await UnoTestSeeds.SeedOpenShiftAsync(dbPath, admin);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.WaitForTextAsync("Đăng nhập POS");
            Assert.That(app.Ui.HasText("Kết nối máy chủ LAN", exactMatch: true), Is.False,
                "Local role login screen must not show the LAN Client pairing button.");

            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");

            var routes = new[]
            {
                ("Cài đặt", "Định danh cửa hàng local"),
                ("Chức năng", "Tất cả chức năng"),
                ("Khách hàng", "Thêm khách"),
                ("Quản lý món", "Thêm món"),
                ("Kho", "Nguyên liệu & tồn"),
                ("Đặt bàn", "Tạo booking"),
                ("QR tự gọi món", "Danh sách QR cửa hàng"),
                ("Thiết bị phục vụ", "Thiết bị đã ghép nối"),
                ("Nhân sự", "Chấm công & lịch làm"),
                ("Bảng giá", "Bảng giá & phụ thu"),
                ("Khuyến mãi", "Khuyến mãi & coupon"),
                ("Đơn hàng", "Đơn hàng"),
                ("Lịch sử", "Lịch sử giao dịch"),
                ("Báo cáo", "Báo cáo doanh thu cuối ngày"),
                ("Sổ quỹ", "Lịch sử movement"),
                ("Kết ca", "Đối soát tiền mặt"),
                ("Kiểm tra thiết bị", "Kiểm tra thiết bị ngoại vi"),
                ("Hỗ trợ", "Định danh cửa hàng & bản quyền")
            };

            foreach (var (width, height) in new[] { (1500, 900), (1024, 640), (820, 640) })
            {
                await app.ResizeWindowAsync(width, height);
                var auditNarrowSubset = width < 1024;
                AuditCurrentScreen(app, $"[{width}x{height}] Bán hàng", isSplitLayout: true);

                foreach (var (navLabel, expectedText) in routes)
                {
                    if (auditNarrowSubset && navLabel is not ("Cài đặt" or "Kho" or "Đặt bàn" or "Chức năng" or "Nhân sự"))
                    {
                        continue;
                    }

                    if (!app.Ui.HasText(navLabel, exactMatch: true))
                    {
                        await app.Ui.ClickByTextAsync("Chức năng", exactMatch: true);
                        await app.Ui.WaitForTextAsync("Tất cả chức năng");
                    }

                    await app.Ui.NavigateAndAssertAsync(navLabel, expectedText);
                    AuditCurrentScreen(
                        app,
                        $"[{width}x{height}] {navLabel}",
                        isSplitLayout: false,
                        verifyControlBounds: navLabel is "Cài đặt" or "Kho" or "Đặt bàn" or "Chức năng" or "Nhân sự");

                    if (navLabel == "Cài đặt")
                    {
                        var tabs = new[]
                        {
                            ("Thanh toán & Két", "Phương thức thanh toán & PayOS"),
                            ("Máy in & HĐĐT", "Đơn vị bán hàng & Máy in hóa đơn"),
                            ("Ca làm & Loyalty", "Cấu hình ca làm việc chuẩn"),
                            ("Tính năng tùy chọn", "Bật / tắt module & tính năng cửa hàng")
                        };
                        foreach (var (tab, marker) in tabs)
                        {
                            await app.Ui.ClickByTextAsync(tab, exactMatch: true);
                            await app.Ui.WaitForTextAsync(marker);
                            AuditCurrentScreen(app, $"[{width}x{height}] Cài đặt/{tab}", isSplitLayout: false, verifyControlBounds: true);
                        }

                        await app.Ui.ClickByTextAsync("Định danh & VAT", exactMatch: true);
                        await app.Ui.WaitForTextAsync("Chính sách thuế VAT toàn cửa hàng");
                    }
                }

                await app.Ui.NavigateAndAssertAsync("Bán hàng", "Đơn hàng hiện tại");
            }
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }

    [Test]
    public async Task LanRoles_ConnectServerOnClient_RendersSingleScrollAndNoOverflow()
    {
        await using var client = await UnoDesktopApp.StartAsync(dllPath: UnoDesktopApp.EnsureRoleDll("LanClient"));
        await client.Ui.WaitForTextAsync("Thiết bị chưa ghép máy chủ");
        await client.Ui.ClickByTextAsync("Kết nối máy chủ LAN", exactMatch: true);
        await client.Ui.WaitForTextAsync("Tìm & xin kết nối máy chủ");
        Assert.That(client.Ui.HasText("Dùng trên máy khách"), Is.True);

        foreach (var (width, height) in new[] { (1500, 900), (1024, 640), (820, 640) })
        {
            await client.ResizeWindowAsync(width, height);
            await client.Ui.WaitForTextAsync("Tìm & xin kết nối máy chủ");
            AuditCurrentScreen(client, $"[{width}x{height}] ConnectServer", isSplitLayout: false, verifyControlBounds: true);
        }
    }

    private static void AuditCurrentScreen(
        UnoDesktopApp app,
        string label,
        bool isSplitLayout,
        bool verifyControlBounds = false)
    {
        var containers = app.Ui.GetScrollableContainers();
        var bars = app.Ui.GetVisibleScrollBars();
        if (containers.Count == 0 && bars.Count > 0)
        {
            containers = app.Ui.GetScrollableContainers();
            bars = app.Ui.GetVisibleScrollBars();
        }

        var winRect = app.Root.Current.BoundingRectangle;
        var state = $"WindowRect={winRect}; "
            + $"ScrollBars({bars.Count})=[{string.Join(" | ", bars.Select(b => $"{b.Orientation}:'{b.AutomationId}'/'{b.Name}'@{b.Left:0},{b.Top:0} {b.Width:0}x{b.Height:0}"))}]; "
            + $"ScrollContainers({containers.Count})=[{string.Join(" | ", containers.Select(c => $"'{c.AutomationId}'/'{c.Name}' H={c.HorizontallyScrollable}({c.HorizontalViewSize:0}%) V={c.VerticallyScrollable}({c.VerticalViewSize:0}%) @{c.Left:0},{c.Top:0} {c.Width:0}x{c.Height:0}"))}]";
        TestContext.Out.WriteLine($"{label}: {state}");

        var paneRightEdge = containers
            .Where(c => c.AutomationId is "MenuItemsScrollViewer" or "FooterItemsScrollViewer")
            .Select(c => c.Left + c.Width)
            .DefaultIfEmpty(winRect.Left)
            .Max();

        var contentContainers = containers
            .Where(c => c.Left >= paneRightEdge - 4)
            .ToList();

        foreach (var c in contentContainers.Where(x => x.HorizontallyScrollable && x.HorizontalViewSize < 99.5))
        {
            Assert.Fail($"Unexpected horizontal overflow on '{label}' inside '{c.AutomationId}': {state}");
        }

        var contentVerticalBars = bars
            .Where(b => b.Orientation == OrientationType.Vertical && b.Left >= paneRightEdge - 4)
            .OrderBy(b => b.Left)
            .ToList();

        if (!isSplitLayout)
        {
            Assert.That(contentVerticalBars.Count, Is.LessThanOrEqualTo(1),
                $"Double vertical scrollbar detected in content area on '{label}': {state}");
        }
        else
        {
            // Split POS screen allows at most one scrollbar for CatalogPane and one for CartPane (distinct X edges).
            var duplicateEdge = contentVerticalBars
                .GroupBy(b => Math.Round(b.Left / 24.0))
                .Any(g => g.Count() > 1);
            Assert.That(duplicateEdge, Is.False,
                $"Overlapping vertical scrollbars detected on split layout '{label}': {state}");
        }

        var contentHorizontalBars = bars
            .Where(b => b.Orientation == OrientationType.Horizontal && b.Left >= paneRightEdge - 4)
            .ToList();
        Assert.That(contentHorizontalBars.Count, Is.EqualTo(0),
            $"Unexpected horizontal scrollbar on '{label}': {state}");

        if (verifyControlBounds)
        {
            var clipped = app.Ui.GetClippedVisibleControls();
            Assert.That(clipped, Is.Empty, $"Clipped controls on '{label}': {string.Join(" | ", clipped)}");
        }
    }
}
