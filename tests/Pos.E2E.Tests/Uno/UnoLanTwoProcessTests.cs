using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

/// <summary>
/// Real two-process LAN: one Server build and one Client build, each a separate OS process with its own
/// database. The Client enrols through the one-tap flow that needs an operator approval on the Server, then
/// sells against the Server's data; the Server database is the evidence.
/// </summary>
[TestFixture]
[Category("Uno")]
[Category("Functional")]
[Category("Lan")]
[NonParallelizable]
public sealed class UnoLanTwoProcessTests
{
    [Test]
    public async Task ClientEnrolsThroughServerApproval_ThenSellsAndServerPersistsTheOrder()
    {
        const int port = 55977;
        var serverDll = UnoDesktopApp.ResolveRoleDll("LanServer");
        var clientDll = UnoDesktopApp.ResolveRoleDll("LanClient");

        await using var server = await UnoDesktopApp.StartAsync(
            dllPath: serverDll,
            childArguments: [$"--lan-listen=127.0.0.1", $"--lan-port={port}"]);
        await server.Ui.SetupLoginAndOpenShiftAsync();

        // The Server advertises the endpoint an operator must give the Client.
        await server.Ui.NavigateAndAssertAsync("Cài đặt", "Chính sách thuế VAT toàn cửa hàng");
        await server.Ui.ClickByTextAsync("Tính năng tùy chọn", exactMatch: true);
        await server.Ui.WaitForTextAsync("Ghép máy Client");
        await server.Ui.WaitForTextAsync($"https://127.0.0.1:{port}");

        await using var client = await UnoDesktopApp.StartAsync(dllPath: clientDll);

        // An unenrolled Client can reach pairing straight from the login page.
        await client.Ui.WaitForTextAsync("Đăng nhập POS");
        await client.Ui.ClickByTextAsync("Kết nối máy chủ LAN", exactMatch: true);
        await client.Ui.WaitForTextAsync("Tìm & xin kết nối máy chủ");
        // Wait for the page's own discovery pass to finish; it holds the busy flag while running.
        await client.Ui.WaitForTextAsync("Chưa tìm thấy máy chủ", 30_000);
        await client.Ui.SetEditValueAsync(0, $"https://127.0.0.1:{port}/");
        await client.Ui.ClickByTextAsync("Xin kết nối máy chủ", exactMatch: true);

        // Surface the Client's own verdict before blaming the Server.
        var clientTexts = await client.Ui.WaitForAnyTextAsync(
            ["Đang chờ máy chủ xác nhận cho phép thiết bị kết nối", "Không thể xác nhận máy chủ", "Kết nối hết thời gian", "Máy chủ chưa bật cho phép thêm thiết bị", "Máy chủ đã từ chối thiết bị này", "Yêu cầu ghép máy đã hết hạn", "Chọn máy chủ tìm thấy trong mạng hoặc nhập địa chỉ HTTPS nội bộ hợp lệ."],
            20_000);
        Assert.That(
            clientTexts.Any(t => t.Contains("Đang chờ máy chủ xác nhận", StringComparison.Ordinal)),
            Is.True,
            "Client pairing failed: " + string.Join(" / ", client.Ui.GetAllTexts()));

        // The Server operator approves the device from Settings → Ghép máy Client.
        await server.Ui.WaitForTextAsync("Thiết bị đang xin ghép nối", 20_000);
        await server.Ui.ClickByTextAsync("Cho phép ghép", exactMatch: true);
        await server.Ui.WaitForTextAsync("Đã cho phép thiết bị ghép nối máy chủ.", 20_000);

        // The Client receives the enrolment and returns to login; the pairing entry is gone.
        await client.Ui.WaitForTextAsync("Đăng nhập POS", 30_000);
        Assert.That(client.Ui.HasText("Kết nối máy chủ LAN", exactMatch: true), Is.False,
            "An enrolled Client must not offer the pairing entry on the login page.");

        await client.Ui.LoginAsync("admin", "123456");
        await client.Ui.OpenShiftIfPromptedAsync();

        // The Client sells against the Server's catalogue and posts the settlement to the Server.
        await client.Ui.WaitForTextAsync("Trà Sữa Phúc Long", 20_000);
        await client.Ui.AddSeededProductToCartAsync();
        await client.Ui.CompleteCashCheckoutExactAsync();

        var orders = await new SqliteOrderStore(server.DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
        Assert.That(orders, Is.Not.Empty, "The Server must persist the order the Client settled.");
        Assert.That(orders.Any(o => o.Total > 0), Is.True);
        Assert.That(orders.Any(o => o.Items.Count > 0), Is.True);
    }

    [Test]
    public async Task ClientCannotReachOperationalRoutesBeforeEnrolment()
    {
        var clientDll = UnoDesktopApp.ResolveRoleDll("LanClient");
        await using var client = await UnoDesktopApp.StartAsync(dllPath: clientDll);

        await client.Ui.WaitForTextAsync("Đăng nhập POS");
        await client.Ui.LoginAsync("admin", "123456", expectSuccess: false);

        // No local database, no product tiles, and no admin navigation before the device is enrolled.
        Assert.That(client.Ui.HasText("Quản lý món", exactMatch: true), Is.False);
        Assert.That(client.Ui.HasText("Trà Sữa Phúc Long", exactMatch: true), Is.False);
    }
}
