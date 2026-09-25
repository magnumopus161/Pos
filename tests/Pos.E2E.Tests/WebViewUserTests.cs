using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewUserTests : WebViewFeatureFixture
{
    private sealed class FocusGeometry
    {
        public string Border { get; set; } = "";
        public string[] ShadowPixels { get; set; } = [];
    }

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
    [TestCase("Thu ngân", "cashier-e2e", Password, "mismatch")]
    public async Task Invalid_user_credentials_do_not_create_account(string display, string username, string password, string confirmation)
    {
        await Start("open-shift", "/users");
        await Button("Thêm tài khoản").ClickAsync();
        await FillUser(display, username, password, confirmation);
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        var expectedControl = string.IsNullOrWhiteSpace(display) ? "#user-display-name"
            : username.Length < 3 ? "#user-username"
            : "#user-password-confirmation";
        var expectedError = expectedControl + "-error";
        await Expect(UserEditor.Locator(expectedControl)).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(UserEditor.Locator(expectedControl)).ToHaveAttributeAsync("aria-describedby", expectedError[1..]);
        await Expect(UserEditor.Locator(expectedError)).ToBeVisibleAsync();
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
        await Expect(UserEditor.Locator("#user-username")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(UserEditor.Locator("#user-username-error")).ToHaveTextAsync("Tên đăng nhập đã tồn tại.");
        await Button(UserEditor, "Hủy").ClickAsync();
        await Button(UserRow("admin-e2e"), "Sửa").ClickAsync();
        await Expect(UserEditor.GetByRole(AriaRole.Switch)).ToBeDisabledAsync();
    }

    [Test]
    public async Task Editing_current_account_updates_sidebar_without_relogin()
    {
        await Start("open-shift", "/users");
        await Button(UserRow("admin-e2e"), "Sửa").ClickAsync();
        await UserEditor.Locator("#user-display-name").FillAsync("Admin sidebar mới");
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();

        await Expect(UserEditor).ToBeHiddenAsync();
        await Expect(Page.Locator("[data-slot='sidebar-footer']")).ToContainTextAsync("Admin sidebar mới");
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
        await Expect(Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("Tài khoản đã bị vô hiệu hóa. Vui lòng liên hệ quản trị viên.");
    }

    [TestCase("/orders", "Đơn hàng")]
    [TestCase("/reservations", "Đặt bàn")]
    [TestCase("/self-orders", "QR tự gọi món")]
    [TestCase("/waiter-devices", "Thiết bị phục vụ LAN")]
    [TestCase("/online-orders", "Đơn online")]
    [TestCase("/history", "Lịch sử")]
    [TestCase("/reports/daily", "Báo cáo")]
    [TestCase("/branch-reports", "Báo cáo chi nhánh")]
    [TestCase("/menu-management", "Quản lý món")]
    [TestCase("/promotions", "Khuyến mãi")]
    [TestCase("/pricing", "Bảng giá")]
    [TestCase("/customers", "Khách hàng")]
    [TestCase("/settings", "Cài đặt")]
    [TestCase("/inventory", "Kho")]
    [TestCase("/hardware-support", "Kiểm tra thiết bị")]
    [TestCase("/data-protection", "Sao lưu dữ liệu")]
    [TestCase("/data-onboarding", "Nhập dữ liệu")]
    [TestCase("/support", "Hỗ trợ")]
    [TestCase("/payment-reconciliation", "Đối soát thanh toán")]
    [TestCase("/einvoices", "Hóa đơn điện tử")]
    [TestCase("/financial-corrections", "Hủy / hoàn tiền")]
    [TestCase("/cash-ledger", "Sổ quỹ")]
    [TestCase("/workforce", "Nhân sự")]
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
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Button("Về trang được phép").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }

    [Test]
    public async Task Disabled_optional_module_is_hidden_and_direct_route_is_denied()
    {
        await Start("open-shift", "/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật khuyến mãi / coupon", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Khuyến mãi", Exact = true })).ToHaveCountAsync(0);

        await Navigate("/promotions");
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
    }

    [Test]
    public async Task Disabled_self_order_module_is_hidden_and_direct_route_is_denied()
    {
        await Start("open-shift", "/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật QR tự gọi món", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "QR tự gọi món", Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Thiết bị phục vụ LAN", Exact = true })).ToBeVisibleAsync();
        await Navigate("/waiter-devices");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thiết bị phục vụ LAN", Exact = true })).ToBeVisibleAsync();

        await Navigate("/self-orders");
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Disabled_workforce_module_is_hidden_and_direct_route_is_denied()
    {
        await Start("open-shift", "/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật nhân sự", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Nhân sự", Exact = true })).ToHaveCountAsync(0);

        await Navigate("/workforce");
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Disabled_cash_ledger_module_is_hidden_and_direct_route_is_denied()
    {
        await Start("open-shift", "/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật sổ quỹ", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Sổ quỹ", Exact = true })).ToHaveCountAsync(0);

        await Navigate("/cash-ledger");
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }

    [Test]
    public async Task Disabled_financial_corrections_module_is_hidden_and_direct_route_is_denied()
    {
        await Start("open-shift", "/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật hủy / hoàn tiền giao dịch", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Hủy / hoàn tiền", Exact = true })).ToHaveCountAsync(0);

        await Navigate("/financial-corrections");
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Settings_manager_without_sales_access_cannot_open_sales_or_create_an_order()
    {
        await Start("open-shift", "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        await RoleEditor.Locator("#role-name").FillAsync("Chỉ quản lý cài đặt E2E");
        var settingsPermission = RoleEditor.GetByText("Quản lý cài đặt", new() { Exact = true })
            .Locator("xpath=ancestor::*[@data-slot='field'][1]");
        await settingsPermission.GetByRole(AriaRole.Switch).CheckAsync();
        await Button(RoleEditor, "Lưu vai trò").ClickAsync();
        await Expect(RoleEditor).ToBeHiddenAsync();

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Tài khoản" }).ClickAsync();
        await Button("Thêm tài khoản").ClickAsync();
        await FillUser("Quản lý không bán E2E", "settings-only-e2e", Password, Password);
        await UserEditor.Locator("[data-slot='combobox-trigger']").ClickAsync();
        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = "Chỉ quản lý cài đặt E2E" }).ClickAsync();
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        await Expect(UserEditor).ToBeHiddenAsync();

        await Navigate("/logout");
        await Login("settings-only-e2e");
        await Page.Locator("#opening-cash").FillAsync("0");
        await Button("Bắt đầu ca").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Bán hàng", Exact = true })).ToHaveCountAsync(0);
        await Navigate("/");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/settings$"));
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Bar / bếp", Exact = true })).ToHaveCountAsync(0);
        await Navigate("/kitchen");
        await Page.ReloadAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Bắt đầu làm", Exact = true })).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Assigned_role_cannot_be_deleted_deactivation_blocks_login_and_password_reset_recovers()
    {
        const string roleName = "Vai trò vòng đời E2E";
        const string username = "role-lifecycle-e2e";
        const string newPassword = "E2e-reset-456!";

        await Start("open-shift", "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        await RoleEditor.Locator("#role-name").FillAsync(roleName);
        var salesAccess = RoleEditor.GetByText("Truy cập bán hàng", new() { Exact = true })
            .Locator("xpath=ancestor::*[@data-slot='field'][1]");
        await salesAccess.GetByRole(AriaRole.Switch).CheckAsync();
        await Button(RoleEditor, "Lưu vai trò").ClickAsync();
        await Expect(RoleEditor).ToBeHiddenAsync();

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Tài khoản" }).ClickAsync();
        await Button("Thêm tài khoản").ClickAsync();
        await FillUser("Nhân viên vòng đời E2E", username, Password, Password);
        await UserEditor.Locator("[data-slot='combobox-trigger']").ClickAsync();
        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = roleName }).ClickAsync();
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        await Expect(UserEditor).ToBeHiddenAsync();

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        var roleCard = Page.GetByText(roleName, new() { Exact = true }).Locator("xpath=ancestor::*[@data-slot='card'][1]");
        await Button(roleCard, "Xóa").ClickAsync();
        var confirmation = Page.Locator("#delete-role-dialog");
        await confirmation.GetByRole(AriaRole.Button, new() { Name = "Xóa vai trò" }).ClickAsync();
        await Expect(confirmation).ToBeVisibleAsync();
        await Expect(confirmation).ToContainTextAsync("Không thể xóa vai trò đang được tài khoản sử dụng.");
        await Expect(roleCard).ToHaveCountAsync(1);
        await confirmation.GetByRole(AriaRole.Button, new() { Name = "Hủy" }).ClickAsync();

        await Button(roleCard, "Sửa").ClickAsync();
        await RoleEditor.GetByRole(AriaRole.Switch).Last.UncheckAsync();
        await Button(RoleEditor, "Lưu vai trò").ClickAsync();
        await Expect(RoleEditor.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Vui lòng xác nhận" })).ToContainTextAsync("Thay đổi ảnh hưởng 1 tài khoản");
        await Button(RoleEditor, "Xác nhận và lưu").ClickAsync();
        await Expect(RoleEditor).ToBeHiddenAsync();

        await Navigate("/logout");
        await Login(username);
        await Expect(Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("Tài khoản đã bị vô hiệu hóa. Vui lòng liên hệ quản trị viên.");

        await Page.Locator("#username").FillAsync("admin-e2e");
        await Page.Locator("#password").FillAsync(Password);
        await Button("Đăng nhập").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Navigate("/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        roleCard = Page.GetByText("Đã tắt", new() { Exact = true }).Locator("xpath=ancestor::*[@data-slot='card'][1]");
        await Expect(roleCard).ToContainTextAsync(roleName);
        await Button(roleCard, "Sửa").ClickAsync();
        await RoleEditor.GetByRole(AriaRole.Switch).Last.CheckAsync();
        await Button(RoleEditor, "Lưu vai trò").ClickAsync();
        await Expect(RoleEditor).ToBeHiddenAsync();

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Tài khoản" }).ClickAsync();
        await Button(UserRow(username), "Sửa").ClickAsync();
        await FillUser("Nhân viên vòng đời E2E", username, newPassword, newPassword);
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        await Expect(UserEditor).ToBeHiddenAsync();
        await Navigate("/logout");
        await Login(username, Password);
        await Expect(Page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("Tên đăng nhập hoặc mật khẩu không đúng.");
        await Page.Locator("#password").FillAsync(newPassword);
        await Button("Đăng nhập").ClickAsync();
        await Expect(Page.Locator("#opening-cash")).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Cài đặt", Exact = true })).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Role_input_and_textarea_use_the_same_focus_indicator()
    {
        await Start("open-shift", "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        var name = RoleEditor.Locator("#role-name");
        var description = RoleEditor.Locator("#role-description");

        const string focusGeometry = "element => { const style = getComputedStyle(element); return { border: style.borderWidth, shadowPixels: [...style.boxShadow.matchAll(/-?\\d+(?:\\.\\d+)?px/g)].map(match => match[0]) }; }";
        await name.FocusAsync();
        var inputFocus = await name.EvaluateAsync<FocusGeometry>(focusGeometry);
        await description.FocusAsync();
        var textareaFocus = await description.EvaluateAsync<FocusGeometry>(focusGeometry);

        Assert.That(textareaFocus.Border, Is.EqualTo(inputFocus.Border));
        Assert.That(textareaFocus.ShadowPixels, Is.EqualTo(inputFocus.ShadowPixels));
    }

    [Test]
    public async Task Role_without_permissions_is_rejected_field_locally()
    {
        await Start("open-shift", "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        await RoleEditor.Locator("#role-name").FillAsync("Không có quyền E2E");
        await Button(RoleEditor, "Lưu vai trò").ClickAsync();

        await Expect(RoleEditor.Locator("#role-permissions")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(RoleEditor.Locator("#role-permissions-error")).ToHaveTextAsync("Vui lòng chọn ít nhất một quyền cho vai trò.");
        await Expect(RoleEditor).ToBeVisibleAsync();
    }

    [Test]
    public async Task Empty_role_name_is_field_local_and_marks_name_input_invalid()
    {
        await Start("open-shift", "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        await Button(RoleEditor, "Lưu vai trò").ClickAsync();

        var name = RoleEditor.Locator("#role-name");
        var description = RoleEditor.Locator("#role-description");
        await Expect(name).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(name).ToHaveAttributeAsync("aria-describedby", "role-name-error");
        await Expect(RoleEditor.Locator("#role-name-error")).ToHaveTextAsync("Vui lòng nhập tên vai trò.");
        await Expect(description).Not.ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(RoleEditor).ToBeVisibleAsync();
    }

    [Test]
    public async Task Confirming_permission_reduction_saves_the_assigned_role()
    {
        await Start("open-shift", "/users");
        await CreateUser();
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        var cashierRole = Page.Locator("[data-slot='card']").Filter(new() { HasText = "Thu ngân" });
        await Button(cashierRole, "Sửa").ClickAsync();
        // The role editor's permission list renders in one pass, but under load the switch
        // count can still be read before the dialog's content paints; wait for the full set.
        await Page.WaitForFunctionAsync("() => document.querySelectorAll('#role-editor-dialog input[role=\"switch\"]').length > 2");
        var selectedBefore = await RoleEditor.Locator("input[role='switch']:checked").CountAsync();
        Assert.That(selectedBefore, Is.GreaterThan(1));
        await RoleEditor.Locator("input[role='switch']:checked").First.UncheckAsync();
        await Button(RoleEditor, "Lưu vai trò").ClickAsync();

        await Expect(RoleEditor.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Vui lòng xác nhận" })).ToContainTextAsync("Thay đổi ảnh hưởng 1 tài khoản. Vui lòng xác nhận trước khi lưu.");
        await Button(RoleEditor, "Xác nhận và lưu").ClickAsync();
        await Expect(RoleEditor).ToBeHiddenAsync();

        await Button(cashierRole, "Sửa").ClickAsync();
        await Expect(RoleEditor.Locator("input[role='switch']:checked")).ToHaveCountAsync(selectedBefore - 1);
    }

    [Test]
    public async Task Dialog_stays_open_on_backdrop_click_and_escape_until_close_button()
    {
        await Start("open-shift", "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        await Expect(RoleEditor).ToBeVisibleAsync();

        // A click targeted at the dialog element (what a backdrop click produces) must not
        // dismiss it; only its buttons close it.
        var openAfterBackdrop = await RoleEditor.EvaluateAsync<bool>("(() => { const d = document.getElementById('role-editor-dialog'); d.dispatchEvent(new MouseEvent('click', { bubbles: true, cancelable: true })); return d.open; })()");
        Assert.That(openAfterBackdrop, Is.True, "Clicking the backdrop must not dismiss the dialog.");
        await Expect(RoleEditor).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");
        await Expect(RoleEditor).ToBeVisibleAsync();

        await RoleEditor.Locator("[data-slot='dialog-close']").First.ClickAsync();
        await Expect(RoleEditor).ToBeHiddenAsync();
    }

    [Test]
    public async Task Role_create_search_edit_and_cancel_preserves_saved_name()
    {
        await Start("open-shift", "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        await RoleEditor.Locator("input[type='text']").FillAsync("Kiểm toán E2E");
        await RoleEditor.Locator("textarea").FillAsync("Chỉ kiểm tra cấu hình vai trò");
        await RoleEditor.GetByRole(AriaRole.Switch).First.CheckAsync();
        await Button(RoleEditor, "Lưu vai trò").ClickAsync();
        await Expect(RoleEditor).ToBeHiddenAsync();
        await Page.GetByPlaceholder("Tìm vai trò...").FillAsync("Kiểm toán E2E");
        var card = Page.Locator("[data-slot='card']").Filter(new() { HasText = "Kiểm toán E2E" });
        await Expect(card).ToHaveCountAsync(1);
        await Button(card, "Sửa").ClickAsync();
        await RoleEditor.Locator("input[type='text']").FillAsync("Không được lưu");
        await Button(RoleEditor, "Hủy").ClickAsync();
        await Expect(card).ToHaveCountAsync(1);
        await Button(card, "Sửa").ClickAsync();
        await Expect(RoleEditor.Locator("input[type='text']")).ToHaveValueAsync("Kiểm toán E2E");
        await Button(RoleEditor, "Hủy").ClickAsync();

        await Button(card, "Xóa").ClickAsync();
        var confirmation = Page.Locator("#delete-role-dialog");
        await Expect(confirmation).ToBeVisibleAsync();
        await Expect(confirmation).ToContainTextAsync("Kiểm toán E2E");
        await confirmation.GetByRole(AriaRole.Button, new() { Name = "Hủy" }).ClickAsync();
        await Expect(confirmation).ToBeHiddenAsync();
        await Expect(card).ToHaveCountAsync(1);

        await Button(card, "Xóa").ClickAsync();
        await confirmation.GetByRole(AriaRole.Button, new() { Name = "Xóa vai trò" }).ClickAsync();
        await Expect(confirmation).ToBeHiddenAsync();
        await Expect(card).ToHaveCountAsync(0);
    }
}
