using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoSettingsHardwareAndBackupTests
{
    [Test]
    public async Task Settings_RendersAllConfigurationSections()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Cài đặt", "Định danh cửa hàng local");
        await app.Ui.WaitForTextAsync("Chính sách thuế VAT toàn cửa hàng");

        // Sections are tabs; assert the real headers rather than the legacy single-page layout.
        await app.Ui.ClickByTextAsync("Thanh toán & Két", exactMatch: true);
        await app.Ui.WaitForTextAsync("Phương thức thanh toán & PayOS");
        await app.Ui.ClickByTextAsync("Máy in & HĐĐT", exactMatch: true);
        await app.Ui.WaitForTextAsync("Đơn vị bán hàng & Máy in hóa đơn");
        await app.Ui.ClickByTextAsync("Tính năng tùy chọn", exactMatch: true);
        await app.Ui.WaitForTextAsync("Tính năng tùy chọn");
    }

    [Test]
    public async Task DataProtection_RendersBackupAndRestoreControls()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Sao lưu dữ liệu", "Sao lưu & xuất dữ liệu");
        await app.Ui.WaitForTextAsync("Đích lưu trữ & lịch tự động");
        await app.Ui.WaitForTextAsync("Khôi phục từ bản sao lưu");
    }

    [Test]
    public async Task DataOnboarding_RendersWizardImportChecklistAndHistory()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Nhập dữ liệu", "Nhập dữ liệu từ file CSV");

        await app.Ui.ClickByTextAsync("Hướng dẫn thiết lập");
        await app.Ui.ClickByTextAsync("Checklist Go-Live");
        await app.Ui.WaitForTextAsync("Trạng thái sẵn sàng Go-Live");

        await app.Ui.ClickByTextAsync("Lịch sử import");
        Assert.That(app.IsRunning, Is.True);
    }

    [Test]
    public async Task HardwareSupport_RendersDiagnosticsWithEscPosEmulatorAvailable()
    {
        await using var emulator = new EscPosTcpEmulator();
        Assert.That(emulator.Port, Is.GreaterThan(0));

        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Kiểm tra thiết bị", "Kiểm tra thiết bị ngoại vi");
        await app.Ui.WaitForTextAsync("Kiểm tra kết nối TCP / mạng");
        await app.Ui.WaitForTextAsync("Kết quả kiểm tra gần đây");
    }

    [Test]
    public async Task SupportDiagnostics_RendersSystemDiagnostics()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Hỗ trợ", "Kiểm tra nhanh thiết bị & kết nối");
        await app.Ui.WaitForTextAsync("Định danh cửa hàng & bản quyền");
        await app.Ui.WaitForTextAsync("Cập nhật ứng dụng & gói hỗ trợ");
    }
}
