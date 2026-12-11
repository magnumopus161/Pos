using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoUsersWorkforceAndPermissionsTests
{
    [Test]
    public async Task UserManagement_ShowsSeededAdminAndRoles()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Tài khoản", "Danh sách tài khoản");
        await app.Ui.WaitForTextAsync("Quản trị viên");
    }

    [Test]
    public async Task Workforce_RendersAttendanceAndSchedule()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Nhân sự", "Chấm công của tôi");
        await app.Ui.WaitForTextAsync("Lịch làm");
        await app.Ui.WaitForTextAsync("Chấm công");
        await app.Ui.WaitForTextAsync("Áp dụng retention");

        // The schedule editor is permission/feature gated; when it is offered, it must open a real editor.
        if (await app.Ui.ClickByTextIfPresentAsync("Xếp lịch", exactMatch: true))
        {
            await app.Ui.WaitForAnyTextAsync(["Lưu lịch", "Ca làm", "Chọn nhân sự"]);
        }
    }

    [Test]
    public async Task OpenShift_CashPresetsAndReset_WorkCleanly()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupAdminAsync("Quản trị viên", "admin", "123456");
        await app.Ui.LoginAsync("admin", "123456", expectSuccess: true);

        await app.Ui.WaitForTextAsync("Mở ca làm việc");
        await app.Ui.ClickByTextAsync("+500.000 đ");
        await app.Ui.ClickByTextAsync("Đặt lại 0");
        await app.Ui.OpenShiftIfPromptedAsync();
        await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");
    }

    [Test]
    public async Task FunctionsHub_RendersGroupedOperationalShortcuts()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync();

        await app.Ui.NavigateAndAssertAsync("Chức năng", "Tất cả chức năng");
        await app.Ui.WaitForTextAsync("Quản trị viên");
    }
}
