using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoCustomersPromotionsPricingTests
{
    [Test]
    public async Task CustomerManagement_RendersDirectoryAndLoyalty()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Khách hàng", "Thêm khách hàng thành viên");
        await app.Ui.WaitForTextAsync("Hạng thành viên");
        await app.Ui.WaitForTextAsync("Xóa lọc");
        Assert.That(app.Ui.HasText("Thêm hạng"), Is.True);
        Assert.That(app.Ui.HasText("Trước", exactMatch: true), Is.True);
    }

    [Test]
    public async Task PromotionManagement_RendersPromotionsAndCoupons()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Khuyến mãi", "Khuyến mãi tự động");
        await app.Ui.WaitForTextAsync("Mã coupon");
    }

    [Test]
    public async Task PricingManagement_RendersPriceListsAndSurcharges()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Bảng giá", "Price books");
        await app.Ui.WaitForTextAsync("Phụ thu dịch vụ");
    }

    [Test]
    public async Task CustomersPromotionsPricing_SurviveRestart()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Khách hàng", "Hạng thành viên");
        await app.Ui.NavigateAndAssertAsync("Khuyến mãi", "Mã coupon");

        await using var restarted = await app.RestartAsync();
        await restarted.Ui.LoginAsync("admin", "123456", expectSuccess: true);
        await restarted.Ui.OpenShiftIfPromptedAsync();

        await restarted.Ui.NavigateAndAssertAsync("Bảng giá", "Price books");
    }
}
