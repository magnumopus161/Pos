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
        // "Kết nối máy chủ LAN" only exists on a Client build now, so the real role binary is used and the route is
        // reached the way an operator reaches it: the button on the login screen.
        await using var app = await UnoDesktopApp.StartAsync(dllPath: UnoDesktopApp.EnsureRoleDll("LanClient"));
        await app.Ui.WaitForTextAsync("Thiết bị chưa ghép máy chủ");
        await app.Ui.ClickByTextAsync("Kết nối máy chủ LAN", exactMatch: true);

        await app.Ui.WaitForTextAsync("Tìm & xin kết nối máy chủ");
        await app.Ui.WaitForTextAsync("Tìm máy chủ trong mạng");
    }

    [Test]
    public async Task Local_machine_does_not_offer_the_client_join()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        // The Local build hosts the shop data, so it behaves as a server: the Client-only join entry is not listed
        // and the waiter page says which machine it belongs to. The direct-route guard is covered by
        // UnoLanNavigationRoleTests.
        Assert.That(app.Ui.GetAllTexts(), Does.Not.Contain("Kết nối máy chủ LAN"));

        await app.Ui.NavigateAndAssertAsync("Thiết bị phục vụ", "Thiết bị đã ghép nối");
        Assert.That(app.Ui.HasText("Dùng trên máy chủ"), Is.True);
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
