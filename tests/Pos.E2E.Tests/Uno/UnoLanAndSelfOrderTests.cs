using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoLanAndSelfOrderTests
{
    [Test]
    public async Task SelfOrders_RendersQrSelfOrderControls()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("QR tự gọi món", "Danh sách QR cửa hàng");
        await app.Ui.WaitForTextAsync("Danh sách QR cửa hàng");
        await app.Ui.WaitForTextAsync("Yêu cầu gọi món từ khách");
    }

    [Test]
    public async Task WaiterDevices_RendersPairingAndDeviceManagement()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Thiết bị phục vụ", "Thiết bị đã ghép nối");
        await app.Ui.WaitForTextAsync("Nhật ký thiết bị gần đây");
    }

    [Test]
    public async Task ConnectServer_RendersLanDiscoveryAndConnectionForm()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Kết nối máy chủ LAN", "Tìm & xin kết nối máy chủ");
        await app.Ui.WaitForTextAsync("Tìm máy chủ trong mạng");
    }

    [Test]
    public async Task LanAndSelfOrderRoutes_SurviveRestart()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("QR tự gọi món", "Danh sách QR cửa hàng");
        await using var restarted = await app.RestartAsync();
        await restarted.Ui.LoginAsync("admin", "123456", expectSuccess: true);
        await restarted.Ui.OpenShiftIfPromptedAsync();

        await restarted.Ui.NavigateAndAssertAsync("Thiết bị phục vụ", "Thiết bị đã ghép nối");
    }
}
