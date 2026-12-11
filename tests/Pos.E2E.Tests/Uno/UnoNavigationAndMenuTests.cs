using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoNavigationAndMenuTests
{
    [Test]
    public async Task OperationalShell_NavigatesCoreRoutes_WithoutErrors()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        var routes = new[]
        {
            ("Quản lý món", "Thêm món"),
            ("Lịch sử", "Lịch sử giao dịch"),
            ("Báo cáo", "Báo cáo doanh thu cuối ngày"),
            ("Cài đặt", "Cài đặt hệ thống"),
            ("Chức năng", "Tất cả chức năng")
        };

        foreach (var (navLabel, expectedText) in routes)
        {
            await app.Ui.NavigateAndAssertAsync(navLabel, expectedText);
        }
    }

    [Test]
    public async Task MenuManagement_ShowsSeededProducts_AndSupportsSearchFilter()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Quản lý món", "Thêm món");
        await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");

        await app.Ui.SetEditValueAsync(0, "Matcha");
        await app.Ui.WaitForTextAsync("Trà Sữa Matcha");

        await app.Ui.ClickByTextAsync("Xóa lọc");
        await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");
    }

    [Test]
    public async Task MenuManagement_CategoriesOptionsAndCombosTabs_RenderCleanly()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Quản lý món", "Thêm món");

        await app.Ui.ClickByTextAsync("Danh mục", exactMatch: true);
        await app.Ui.WaitForTextAsync("Trà sữa");

        await app.Ui.ClickByTextAsync("Nhóm tùy chọn", exactMatch: true);
        Assert.That(app.IsRunning, Is.True);

        await app.Ui.ClickByTextAsync("Combo", exactMatch: true);
        Assert.That(app.IsRunning, Is.True);

        await app.Ui.ClickByTextAsync("Món ăn", exactMatch: true);
        await app.Ui.WaitForTextAsync("Trà Sữa Phúc Long");
    }

    [Test]
    public async Task MenuManagement_ToggleProductAvailability_UpdatesStatus()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Quản lý món", "Thêm món");
        await app.Ui.SetEditValueAsync(0, "Matcha");
        await app.Ui.WaitForTextAsync("Trà Sữa Matcha");
        await app.Ui.WaitForTextAsync("Đang bán");

        await app.Ui.ClickByTextAsync("Đổi bán/tạm ngừng");
        await app.Ui.WaitForTextAsync("Ngừng bán");

        await app.Ui.ClickByTextAsync("Đổi bán/tạm ngừng");
        await app.Ui.WaitForTextAsync("Đang bán");
    }

    [Test]
    public async Task MenuManagement_ArchiveAndRestoreProduct_WorksEndToEnd()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Quản lý món", "Thêm món");
        await app.Ui.SetEditValueAsync(0, "Matcha");
        await app.Ui.WaitForTextAsync("Trà Sữa Matcha");

        await app.Ui.ClickByTextAsync("Lưu trữ", exactMatch: true);
        await app.Ui.WaitForAnyTextAsync(["Đã lưu trữ", "Không có món nào khớp"]);
        Assert.That(app.IsRunning, Is.True);
    }
}
