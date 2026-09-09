using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewUserTests : WebViewFeatureFixture
{
    private ILocator UserEditor => Dialog("user-editor-dialog");
    private ILocator RoleEditor => Dialog("role-editor-dialog");
    private ILocator UserRow(string username) => Page.Locator("[data-slot='item']").Filter(new() { HasText = "@" + username + " ·" });
    private async Task FillUser(string display, string username, string password, string confirmation)
    {
        var inputs = UserEditor.Locator("input:not([type='hidden'])");
        await inputs.Nth(0).FillAsync(display);
        await inputs.Nth(1).FillAsync(username);
        await inputs.Nth(2).FillAsync(password);
        await inputs.Nth(3).FillAsync(confirmation);
    }
    private async Task CreateUser()
    {
        await Button("Thêm tài khoản").ClickAsync();
        await FillUser("Thu ngân E2E", "cashier-e2e", Password, Password);
        await UserEditor.Locator("[data-slot='combobox-trigger']").ClickAsync();
        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = "Thu ngân" }).ClickAsync();
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        await Expect(UserEditor).ToBeHiddenAsync();
        await Expect(UserRow("cashier-e2e")).ToBeVisibleAsync();
    }

    [TestCase("", "cashier-e2e", Password, Password)]
    [TestCase("Thu ngân", "a", Password, Password)]
    [TestCase("Thu ngân", "cashier-e2e", "short", "short")]
    [TestCase("Thu ngân", "cashier-e2e", Password, "mismatch")]
    public async Task Invalid_user_credentials_do_not_create_account(string display, string username, string password, string confirmation)
    {
        await Start("open-shift", "/users");
        await Button("Thêm tài khoản").ClickAsync();
        await FillUser(display, username, password, confirmation);
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        await Expect(UserEditor.Locator("[data-slot='field-error'], [role='alert']").First).ToBeVisibleAsync();
        await Expect(UserEditor).ToBeVisibleAsync();
        await Button(UserEditor, "Hủy").ClickAsync();
        await Expect(UserRow(username)).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Duplicate_username_is_rejected_and_current_admin_cannot_disable_self()
    {
        await Start("open-shift", "/users");
        await Button("Thêm tài khoản").ClickAsync();
        await FillUser("Trùng tên", "ADMIN-E2E", Password, Password);
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        await Expect(UserEditor.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Button(UserEditor, "Hủy").ClickAsync();
        await Button(UserRow("admin-e2e"), "Sửa").ClickAsync();
        await Expect(UserEditor.GetByRole(AriaRole.Switch)).ToBeDisabledAsync();
    }

    [Test]
    public async Task User_edit_keeps_password_and_disabled_account_cannot_login()
    {
        await Start("open-shift", "/users");
        await CreateUser();
        await Button(UserRow("cashier-e2e"), "Sửa").ClickAsync();
        await FillUser("Đã sửa E2E", "cashier-e2e", "", "");
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        await Expect(UserEditor).ToBeHiddenAsync();
        await Navigate("/logout");
        await Login("cashier-e2e");
        await Expect(Page.Locator("#opening-cash")).ToBeVisibleAsync();
        await Button("Đăng xuất").ClickAsync();
        await Login();
        await OpenShift();
        await Navigate("/users");
        await Button(UserRow("cashier-e2e"), "Sửa").ClickAsync();
        await UserEditor.GetByRole(AriaRole.Switch).UncheckAsync();
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        await Expect(UserEditor).ToBeHiddenAsync();
        await Expect(UserRow("cashier-e2e")).ToContainTextAsync("Không hoạt động");
        await Navigate("/logout");
        await Login("cashier-e2e");
        await Expect(Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("Tên đăng nhập hoặc mật khẩu không đúng.");
    }

    [TestCase("/orders", "Đơn hàng")]
    [TestCase("/reservations", "Đặt bàn")]
    [TestCase("/self-orders", "QR tự gọi món")]
    [TestCase("/online-orders", "Đơn online")]
    [TestCase("/history", "Lịch sử")]
    [TestCase("/reports/daily", "Báo cáo")]
    [TestCase("/menu-management", "Quản lý món")]
    [TestCase("/settings", "Cài đặt")]
    [TestCase("/users", "Tài khoản")]
    public async Task Cashier_has_no_privileged_navigation_and_direct_route_is_denied(string route, string navigation)
    {
        await Start("open-shift", "/users");
        await CreateUser(); // Explicitly select cashier: the form defaults to its first active role.
        await Navigate("/logout");
        await Login("cashier-e2e");
        await OpenShift();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = navigation, Exact = true })).ToHaveCountAsync(0);
        await Navigate(route);
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Button("Về trang được phép").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Role_create_search_edit_and_cancel_preserves_saved_name()
    {
        await Start("open-shift", "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        await RoleEditor.Locator("input[type='text']").FillAsync("Kiểm toán E2E");
        await RoleEditor.Locator("textarea").FillAsync("Chỉ kiểm tra cấu hình vai trò");
        await Button(RoleEditor, "Lưu vai trò").ClickAsync();
        await Expect(RoleEditor).ToBeHiddenAsync();
        await Page.GetByPlaceholder("Tìm vai trò...").FillAsync("Kiểm toán E2E");
        await Page.GetByPlaceholder("Tìm vai trò...").BlurAsync();
        var card = Page.Locator("[data-slot='card']").Filter(new() { HasText = "Kiểm toán E2E" });
        await Expect(card).ToHaveCountAsync(1);
        await Button(card, "Sửa").ClickAsync();
        await RoleEditor.Locator("input[type='text']").FillAsync("Không được lưu");
        await Button(RoleEditor, "Hủy").ClickAsync();
        await Expect(card).ToHaveCountAsync(1);
        await Button(card, "Sửa").ClickAsync();
        await Expect(RoleEditor.Locator("input[type='text']")).ToHaveValueAsync("Kiểm toán E2E");
    }
}
