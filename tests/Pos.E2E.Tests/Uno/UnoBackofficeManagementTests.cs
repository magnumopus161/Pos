using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoBackofficeManagementTests
{
    [Test]
    public async Task BackofficeRoutes_AllRenderCleanly_ForAdmin()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        var routes = new[]
        {
            ("Khách hàng", "Khách hàng"),
            ("Khuyến mãi", "Khuyến mãi"),
            ("Bảng giá", "Bảng giá"),
            ("Tài khoản", "Tài khoản, vai trò"),
            ("Bàn", "Bàn"),
            ("Bar / bếp", "Bar / bếp"),
            ("Đặt bàn", "Đặt bàn"),
            ("Đơn online", "Đơn online"),
            ("Nhân sự", "Chấm công"),
            ("Báo cáo chi nhánh", "Báo cáo chi nhánh"),
            ("Hủy / hoàn tiền", "Hủy / hoàn tiền"),
            ("Đối soát thanh toán", "Đối soát thanh toán"),
            ("Hóa đơn điện tử", "Đối soát hóa đơn điện tử")
        };

        foreach (var (navLabel, expectedText) in routes)
        {
            await app.Ui.ClickByTextAsync(navLabel);
            await app.Ui.WaitForTextAsync(expectedText);
            Assert.That(app.IsRunning, Is.True, $"Pos.Uno should remain responsive after navigating to '{navLabel}'.");
        }
    }

    [Test]
    public async Task Settings_And_DataProtection_RenderCleanly()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        foreach (var (navLabel, expectedText) in new[]
        {
            ("Cài đặt", "Cài đặt hệ thống"),
            ("Sao lưu dữ liệu", "Sao lưu & khôi phục"),
            ("Nhập dữ liệu", "Khởi tạo & nhập dữ liệu"),
            ("Kiểm tra thiết bị", "Kiểm tra phần cứng"),
            ("Hỗ trợ", "Hỗ trợ & chẩn đoán")
        })
        {
            await app.Ui.ClickByTextAsync(navLabel);
            await app.Ui.WaitForTextAsync(expectedText);
            Assert.That(app.IsRunning, Is.True, $"Pos.Uno should remain running on '{navLabel}'.");
        }
    }
}
