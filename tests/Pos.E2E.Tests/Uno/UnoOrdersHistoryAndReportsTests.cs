using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoOrdersHistoryAndReportsTests
{
    [Test]
    public async Task CheckoutCash_AppearsInOrdersAndHistory_AndDailyRevenueReport()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.WaitForAnyTextAsync(["60.000", "60,000"]);
        await app.Ui.CompleteCashCheckoutExactAsync();
        await app.Ui.ReturnToSalesFromCheckoutAsync();

        await app.Ui.NavigateAndAssertAsync("Đơn hàng", "64");
        await app.Ui.NavigateAndAssertAsync("Lịch sử", "Lịch sử giao dịch");
        await app.Ui.NavigateAndAssertAsync("Báo cáo", "Báo cáo doanh thu cuối ngày");
    }

    [Test]
    public async Task OpenBills_SaveAndReopen_PreservesCartLines()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.WaitForAnyTextAsync(["60.000", "60,000"]);

        await app.Ui.ClickByTextAsync("Lưu bill");
        await app.Ui.WaitForTextAsync("Đã lưu bill");

        await app.Ui.NavigateAndAssertAsync("Bill đang mở", "Bill đang mở");
        await app.Ui.WaitForAnyTextAsync(["60.000", "60,000"]);
    }

    [Test]
    public async Task OpenBills_PersistsAcrossRestart()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.ClickByTextAsync("Lưu bill");
        await app.Ui.WaitForTextAsync("Đã lưu bill");

        await using var restarted = await app.RestartAsync();
        await restarted.Ui.LoginAsync("admin", "123456", expectSuccess: true);
        await restarted.Ui.OpenShiftIfPromptedAsync();

        await restarted.Ui.NavigateAndAssertAsync("Bill đang mở", "Bill đang mở");
        await restarted.Ui.WaitForAnyTextAsync(["60.000", "60,000"]);
    }

    [Test]
    public async Task CashLedger_And_CloseShift_ReflectOpeningCashAndSales()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.AddSeededProductToCartAsync("Trà Sữa Phúc Long");
        await app.Ui.CompleteCashCheckoutExactAsync();
        await app.Ui.ReturnToSalesFromCheckoutAsync();

        await app.Ui.NavigateAndAssertAsync("Sổ quỹ", "Lịch sử movement");
        await app.Ui.NavigateAndAssertAsync("Kết ca", "Đối soát tiền mặt");
        await app.Ui.WaitForTextAsync("Giao dịch trong ca");
    }

    [Test]
    public async Task BranchReports_RendersCleanly()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Báo cáo chi nhánh", "Xuất báo cáo chi nhánh");
        await app.Ui.WaitForTextAsync("Tổng hợp file chi nhánh");
        await app.Ui.WaitForTextAsync("Xuất báo cáo kỳ");
    }
}
