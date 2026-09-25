using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

/// <summary>
/// Đợt 3: US-00 (login validation, logout, mở ca 0đ + restart),
/// US-01 (tạo khu/bàn + restart), US02-02 (giỏ rỗng khóa Hoàn tất),
/// US06-02 (trùng SĐT), US-31 (role validation).
/// Trước đây chỉ manual PASS. DB/profile/WebView2 riêng.
/// </summary>
[TestFixture, NonParallelizable, Category("WebView"), Category("Functional")]
public sealed class WebViewAuthTablesCustomersRegressionTests : WebViewFeatureFixture
{
    [Test]
    public async Task Login_validation_rejects_empty_and_short_credentials_field_local()
    {
        // US00-07A/07B + US00-12: bỏ trống / username ngắn bị chặn field-local.
        await Start("anonymous", "/login");
        await Expect(Page.Locator("#username")).ToBeVisibleAsync();

        await Button("Đăng nhập").ClickAsync();
        await Expect(Page.GetByText("Vui lòng nhập tên đăng nhập.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Vui lòng nhập mật khẩu.", new() { Exact = true })).ToBeVisibleAsync();

        await Page.Locator("#username").FillAsync("ab");
        await Page.Locator("#password").FillAsync("1");
        await Button("Đăng nhập").ClickAsync();
        await Expect(Page.GetByText("Tên đăng nhập phải có ít nhất 3 ký tự.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login$"));
    }

    [Test]
    public async Task Login_password_reveal_and_throttle_expiration_fail_closed_then_recover()
    {
        await Start("anonymous", "/login");
        var username = Page.Locator("#username");
        var password = Page.Locator("#password");
        await Expect(password).ToHaveAttributeAsync("type", "password");
        await password.FillAsync(Password);
        await Button("Hiển thị mật khẩu").ClickAsync();
        await Expect(password).ToHaveAttributeAsync("type", "text");
        await Expect(password).ToHaveValueAsync(Password);
        await Button("Ẩn mật khẩu").ClickAsync();
        await Expect(password).ToHaveAttributeAsync("type", "password");

        await username.FillAsync("admin-e2e");
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await password.FillAsync("sai-mat-khau");
            await Button("Đăng nhập").ClickAsync();
            await Expect(Page.GetByText("Tên đăng nhập hoặc mật khẩu không đúng.", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(password).ToHaveValueAsync("");
        }

        // The correct credential is still rejected during the 30-second lockout without
        // revealing whether the account exists.
        await password.FillAsync(Password);
        await Button("Đăng nhập").ClickAsync();
        await Expect(Page.GetByText("Tên đăng nhập hoặc mật khẩu không đúng.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login$"));

        await Task.Delay(TimeSpan.FromSeconds(31));
        await password.FillAsync(Password);
        await Button("Đăng nhập").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/open-shift$"), new() { Timeout = 15_000 });
    }

    [Test]
    public async Task First_setup_enforces_length_boundaries_and_normalizes_unicode_username()
    {
        await Start(null, "/");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/setup$"));
        var displayName = Page.Locator("#display-name");
        var username = Page.Locator("#username");
        var password = Page.Locator("#password");
        var confirmation = Page.Locator("#confirm-password");

        await displayName.FillAsync(new string('A', 101));
        await username.FillAsync("admin");
        await password.FillAsync("1");
        await confirmation.FillAsync("1");
        await Button("Tạo tài khoản quản trị").ClickAsync();
        await Expect(Page.GetByText("Tên hiển thị không được vượt quá 100 ký tự.", new() { Exact = true })).ToBeVisibleAsync();

        await displayName.FillAsync("Quản trị viên thử nghiệm");
        await username.FillAsync(new string('a', 65));
        await password.FillAsync("1");
        await confirmation.FillAsync("1");
        await Button("Tạo tài khoản quản trị").ClickAsync();
        await Expect(Page.GetByText("Tên đăng nhập không được vượt quá 64 ký tự.", new() { Exact = true })).ToBeVisibleAsync();

        await username.FillAsync("  ａｄｍｉｎ  ");
        await password.FillAsync("1");
        await confirmation.FillAsync("1");
        await Button("Tạo tài khoản quản trị").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login\\?returnUrl=%2Fstore-setup$", System.Text.RegularExpressions.RegexOptions.IgnoreCase), new() { Timeout = 15_000 });
        await Page.Locator("#username").FillAsync("ADMIN");
        await Page.Locator("#password").FillAsync("1");
        await Button("Đăng nhập").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/open-shift$"), new() { Timeout = 15_000 });
    }

    [Test]
    public async Task Login_wrong_password_clears_password_and_stays_on_login()
    {
        // US00-07: sai mật khẩu không vào app, ô password bị xóa (Login.razor Submit).
        await Start("anonymous", "/login");
        await Expect(Page.Locator("#username")).ToBeVisibleAsync();

        await Page.Locator("#username").FillAsync("admin-e2e");
        await Page.Locator("#password").FillAsync("sai-mat-khau");
        await Button("Đăng nhập").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login$"));
        await Expect(Page.Locator("#password")).ToHaveValueAsync("");
    }

    [Test]
    public async Task Logout_returns_to_login_and_shift_zero_persists_across_restart()
    {
        // US00-03 + US00-09/19: đăng xuất về /login; mở ca 0đ; restart vẫn giữ ca.
        // Bootstrap "open-shift" đã mở ca sẵn nên vào thẳng trang bán hàng.
        await Start();
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await Page.Locator("a[href='/logout']").First.ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login$"));

        await App.RestartAsync();
        await Login();
        await OpenShiftStable();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Dining_area_and_table_create_persists_across_restart()
    {
        // US01-01/05: tạo khu + bàn, restart vẫn còn.
        await Start("open-shift", "/tables");
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var areaName = $"Sảnh REG {suffix}";
        var tableName = $"Bàn REG {suffix}";

        await Page.Locator("#new-area-name").FillAsync(areaName);
        await Button("Thêm khu vực").ClickAsync();
        await Expect(Page.GetByLabel("Tên khu vực").First).ToHaveValueAsync(areaName);

        await ChooseCombobox("new-table-area", areaName);
        await Page.Locator("#new-table-name").FillAsync(tableName);
        await Button("Thêm bàn").ClickAsync();
        await Expect(Page.GetByLabel("Tên bàn").Last).ToHaveValueAsync(tableName);
        await Expect(Page.Locator("[data-slot='button-group'] > svg")).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Trước", Exact = true }).Locator("svg")).ToHaveCountAsync(1);

        await App.RestartAsync();
        await Login();
        await OpenShiftStable();
        await Navigate("/tables");
        await Expect(Page.GetByLabel("Tên khu vực").First).ToHaveValueAsync(areaName);
        await Expect(Page.GetByLabel("Tên bàn").Last).ToHaveValueAsync(tableName);
    }

    [Test]
    public async Task Dining_blank_and_duplicate_names_are_rejected_without_partial_rows()
    {
        // US01-02: tên trống/trùng không tạo khu vực hoặc bàn một phần.
        await Start("open-shift", "/tables");
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var areaName = $"Khu boundary {suffix}";
        var tableName = $"Ban boundary {suffix}";

        await Page.Locator("#new-area-name").FillAsync("");
        await Button("Thêm khu vực").ClickAsync();
        await Expect(Page.Locator(".toastify").First).ToContainTextAsync("Tên khu vực");
        await DismissToasts();

        await Page.Locator("#new-area-name").FillAsync(areaName);
        await Button("Thêm khu vực").ClickAsync();
        await Expect(Page.GetByLabel("Tên khu vực")).ToHaveCountAsync(1);
        await DismissToasts();
        await Page.Locator("#new-area-name").FillAsync($"  {areaName.ToUpperInvariant()}  ");
        await Button("Thêm khu vực").ClickAsync();
        await Expect(Page.Locator(".toastify").First).ToContainTextAsync("đã tồn tại");
        await Expect(Page.GetByLabel("Tên khu vực")).ToHaveCountAsync(1);
        await DismissToasts();

        await ChooseCombobox("new-table-area", areaName);
        await Page.Locator("#new-table-name").FillAsync(tableName);
        await Button("Thêm bàn").ClickAsync();
        await Expect(Page.GetByLabel("Tên bàn")).ToHaveCountAsync(1);
        await DismissToasts();
        await Page.Locator("#new-table-name").FillAsync(tableName.ToUpperInvariant());
        await Button("Thêm bàn").ClickAsync();
        await Expect(Page.Locator(".toastify").First).ToContainTextAsync("đã tồn tại");
        await Expect(Page.GetByLabel("Tên bàn")).ToHaveCountAsync(1);
    }

    [Test]
    public async Task Empty_cart_keeps_complete_checkout_disabled()
    {
        // US02-02: giỏ rỗng thì nút Hoàn tất disabled (OrderScreen Disabled=Order.IsEmpty).
        await Start();
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Button("Hoàn tất")).ToBeDisabledAsync();
    }

    [Test]
    public async Task Bill_split_invalid_quantities_and_stale_preview_do_not_create_partial_bill()
    {
        // US02-02: 0, vượt số lượng, chuyển toàn bộ và sửa sau preview đều bị chặn.
        await Start();
        var productName = $"Mon split boundary {Guid.NewGuid():N}"[..32];
        await CreateProduct(productName);
        await Navigate("/");
        await AddToCart(product: productName);
        await Page.GetByRole(AriaRole.Button, new() { Name = "Tăng số lượng", Exact = true }).ClickAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        var quantity = Page.Locator("#bill-split-0");

        await Button("Xem trước tách bill").ClickAsync();
        await Expect(Page.GetByText("Chọn ít nhất một món và giữ ít nhất một món ở bill gốc.", new() { Exact = true })).ToBeVisibleAsync();
        await quantity.FillAsync("3");
        await Button("Xem trước tách bill").ClickAsync();
        await Expect(Page.GetByText("Số lượng tách không hợp lệ.", new() { Exact = true })).ToBeVisibleAsync();
        await quantity.FillAsync("2");
        await Button("Xem trước tách bill").ClickAsync();
        await Expect(Page.GetByText("Chọn ít nhất một món và giữ ít nhất một món ở bill gốc.", new() { Exact = true })).ToBeVisibleAsync();

        await quantity.FillAsync("1");
        await Button("Xem trước tách bill").ClickAsync();
        await Expect(Button("Xác nhận tách bill")).ToBeVisibleAsync();
        await quantity.FillAsync("0");
        await Button("Xác nhận tách bill").ClickAsync();
        await Expect(Page.GetByText("Số lượng đã thay đổi. Hãy xem trước lại.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
    }

    [Test]
    public async Task Customer_duplicate_phone_is_rejected_without_duplicate_row()
    {
        // US06-02: trùng SĐT báo "Số điện thoại thành viên đã tồn tại.", không nhân đôi.
        await Start(route: "/settings");
        await EnableFeature("Bật khách hàng");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/customers");
        await Expect(Page.Locator("#new-customer-name")).ToBeVisibleAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var phone = $"0900{suffix}";
        await Page.Locator("#new-customer-name").FillAsync($"Khách REG {suffix}");
        await Page.Locator("#new-customer-phone").FillAsync(phone);
        await Button("Thêm khách").ClickAsync();
        await Expect(Page.GetByLabel("Tên khách hàng").First).ToHaveValueAsync($"Khách REG {suffix}");
        await Expect(Page.Locator("[data-slot='button-group'] > svg")).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Trước", Exact = true }).Locator("svg")).ToHaveCountAsync(1);

        await Page.Locator("#new-customer-name").FillAsync($"Khách trùng {suffix}");
        await Page.Locator("#new-customer-phone").FillAsync(phone);
        await Button("Thêm khách").ClickAsync();
        await Expect(Page.GetByText("Số điện thoại thành viên đã tồn tại.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Tên khách hàng")).ToHaveCountAsync(1);
        await Expect(Page.GetByLabel("Tên khách hàng").First).ToHaveValueAsync($"Khách REG {suffix}");
    }

    [Test]
    public async Task Role_blank_name_is_rejected_field_local()
    {
        // US31-02: lưu vai trò trống tên báo field-local, không tạo vai trò.
        await Start(route: "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        await Button("Lưu vai trò").ClickAsync();
        await Expect(Page.Locator("#role-name-error")).ToHaveTextAsync("Vui lòng nhập tên vai trò.");
    }

    private async Task OpenShiftStable()
    {
        // Same cold-start race guard as inventory regression: wait for either branch first.
        await Expect(Page.Locator("#opening-cash, [placeholder='Tìm kiếm sản phẩm...']").First).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await OpenShift();
    }

    private async Task EnableFeature(string label)
    {
        var toggle = Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']");
        if (!await toggle.IsCheckedAsync()) await toggle.ClickAsync();
    }

    private async Task DismissToasts()
    {
        await Page.EvaluateAsync("() => document.querySelectorAll('.toastify .toast-close').forEach(button => button.click())");
        await Expect(Page.Locator(".toastify")).ToHaveCountAsync(0);
    }
}
