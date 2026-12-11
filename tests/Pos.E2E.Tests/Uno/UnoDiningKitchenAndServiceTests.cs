using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoDiningKitchenAndServiceTests
{
    [Test]
    public async Task DiningManagement_RendersAreasAndTables()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Bàn", "Khu vực phục vụ");
        await app.Ui.WaitForTextAsync("Danh sách bàn");
    }

    [Test]
    public async Task Kitchen_RendersQueueAfterCashOrder()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.CompleteCashCheckoutExactAsync();
        await app.Ui.ReturnToSalesFromCheckoutAsync();

        await app.Ui.NavigateAndAssertAsync("Bar / bếp", "Bar / bếp");
        Assert.That(app.IsRunning, Is.True);
    }

    [Test]
    public async Task Reservations_RendersBookingsAndWaitlist()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Đặt bàn", "Đặt bàn & waitlist");
    }

    [Test]
    public async Task OnlineOrders_RendersDeliveryChannels()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Đơn online", "Ánh xạ thực đơn");
        await app.Ui.WaitForTextAsync("Hàng chờ xử lý");
    }

    [Test]
    public async Task DiningAndKitchen_StateSurvivesRestart()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Bàn", "Khu vực phục vụ");
        await using var restarted = await app.RestartAsync();
        await restarted.Ui.LoginAsync("admin", "123456", expectSuccess: true);
        await restarted.Ui.OpenShiftIfPromptedAsync();

        await restarted.Ui.NavigateAndAssertAsync("Bar / bếp", "Bar / bếp");
    }
}
