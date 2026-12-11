using NUnit.Framework;

namespace Pos.E2E.Tests.Uno;

[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoStartupAndAuthTests
{
    [Test]
    public async Task FirstRun_SetupValidation_RejectsEmptyOrMismatchedFields()
    {
        await using var app = await UnoDesktopApp.StartAsync();

        await app.Ui.WaitForTextAsync("Thiết lập quản trị viên");
        await app.Ui.SetEditValueAsync(0, "Quản trị viên");
        await app.Ui.SetEditValueAsync(1, "ab");
        await app.Ui.SetEditValueAsync(2, "123456");
        await app.Ui.SetEditValueAsync(3, "different");
        await app.Ui.ClickByTextAsync("Tạo tài khoản quản trị");

        var texts = await app.Ui.WaitForTextAsync("Tên đăng nhập phải có ít nhất 3 ký tự");
        Assert.That(texts.Any(t => t.Contains("Mật khẩu nhập lại không khớp", StringComparison.Ordinal)), Is.True);
        Assert.That(texts.Any(t => t.Contains("Thiết lập quản trị viên", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public async Task FirstRun_SetupAdmin_CreatesDbAndNavigatesToLogin()
    {
        await using var app = await UnoDesktopApp.StartAsync();

        await app.Ui.SetupAdminAsync("Quản trị viên", "admin", "123456");

        Assert.That(File.Exists(app.DatabasePath), Is.True, "pos.db3 should exist after admin creation.");
        var texts = app.Ui.GetAllTexts();
        Assert.That(texts.Any(t => t.Contains("Đăng nhập POS", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public async Task Login_EmptyFields_ShowsFieldValidationErrors()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupAdminAsync("Quản trị viên", "admin", "123456");

        await app.Ui.WaitForTextAsync("Đăng nhập POS");
        await app.Ui.ClickByTextAsync("Đăng nhập", exactMatch: true);

        var texts = await app.Ui.WaitForTextAsync("Vui lòng nhập tên đăng nhập");
        Assert.That(texts.Any(t => t.Contains("Vui lòng nhập mật khẩu", StringComparison.Ordinal)), Is.True);
        Assert.That(texts.Any(t => t.Contains("Đăng nhập POS", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public async Task Login_InvalidPassword_ShowsErrorAndStaysOnLogin()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupAdminAsync("Quản trị viên", "admin", "123456");

        await app.Ui.LoginAsync("admin", "wrong-pass-999", expectSuccess: false);

        var texts = await app.Ui.WaitForAnyTextAsync(["không đúng", "sai", "thất bại"]);
        Assert.That(texts.Any(t => t.Contains("Đăng nhập POS", StringComparison.Ordinal)), Is.True);
    }

    [Test]
    public async Task Login_ValidAdmin_PersistsAcrossRestart()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync("admin", "123456");

        await using var restarted = await app.RestartAsync();
        var texts = await restarted.Ui.WaitForAnyTextAsync(["Đăng nhập POS", "Đơn hàng hiện tại"]);
        Assert.That(texts.Any(t => t.Contains("Thiết lập quản trị viên", StringComparison.Ordinal)), Is.False);
    }

    [Test]
    public async Task Session_Logout_ReturnsToLoginAndReloginResumesShift()
    {
        await using var app = await UnoDesktopApp.StartAsync();
        await app.Ui.SetupLoginAndOpenShiftAsync("admin", "123456");

        await app.Ui.ClickByTextAsync("Đăng xuất");
        await app.Ui.WaitForTextAsync("Đăng nhập POS");

        await app.Ui.LoginAsync("admin", "123456", expectSuccess: true);
        await app.Ui.OpenShiftIfPromptedAsync();
        await app.Ui.WaitForTextAsync("Đơn hàng hiện tại");
        Assert.That(app.IsRunning, Is.True);
    }
}
