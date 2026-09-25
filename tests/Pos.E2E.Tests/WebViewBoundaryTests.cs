using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, Category("EdgeCase")]
public sealed class WebViewBoundaryTests : WebViewFeatureFixture
{
    [TestCase("", "admin-test", Password, Password)]
    [TestCase("Quản trị", "ab", Password, Password)]
    [TestCase("Quản trị", "admin-test", Password, "different-password")]
    public async Task Setup_rejects_invalid_credentials_without_creating_admin(string display, string username, string password, string confirm)
    {
        await Start(null);
        await Page.Locator("#display-name").FillAsync(display);
        await Page.Locator("#username").FillAsync(username);
        await Page.Locator("#password").FillAsync(password);
        await Page.Locator("#confirm-password").FillAsync(confirm);
        await Button("Tạo tài khoản quản trị").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Expect(Page.Locator("#password")).ToHaveValueAsync("");
        await Expect(Page.Locator("#confirm-password")).ToHaveValueAsync("");
        await App.RestartAsync();
        await Expect(Page.Locator("#display-name")).ToBeVisibleAsync();
    }

    [TestCase("", "")]
    [TestCase("missing-user", Password)]
    [TestCase("admin-e2e", "bad-password")]
    public async Task Login_errors_do_not_authenticate(string username, string password)
    {
        await Start("anonymous", "/login");
        await Login(username, password);
        await Expect(Page.GetByRole(AriaRole.Alert).First).ToBeVisibleAsync();
        await Navigate("/users");
        await Expect(Page.Locator("#password")).ToBeVisibleAsync();
        await Expect(Button("Thêm tài khoản")).ToHaveCountAsync(0);
    }

    [TestCase("/orders")][TestCase("/history")][TestCase("/reports/daily")]
    [TestCase("/menu-management")][TestCase("/settings")][TestCase("/users")]
    [TestCase("/close-shift")][TestCase("/checkout")]
    public async Task Anonymous_direct_routes_require_login(string route)
    {
        await Start("anonymous", route);
        await Expect(Page.Locator("#username")).ToBeVisibleAsync();
        await Expect(Page.Locator("#password")).ToBeVisibleAsync();
        await Expect(Page.Locator("dialog:visible")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Opening_shift_auto_selects_exactly_one_configured_shift_and_marks_source()
    {
        await Start("authenticated", "/open-shift");

        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("Đã tự chọn .* theo giờ hiện tại"))).ToBeVisibleAsync();
        await Expect(Page.Locator("[role='radio'][aria-checked='true']")).ToHaveCountAsync(1);
        await Expect(Page.Locator("[role='radiogroup']")).ToHaveAttributeAsync("data-selection-source", "Automatic");
        await Page.GetByLabel("Làm mới đề xuất ca", new() { Exact = true }).ClickAsync();
        await Expect(Page.Locator("[role='radio'][aria-checked='true']")).ToHaveCountAsync(1);
    }

    [TestCase("")][TestCase("abc")]
    public async Task Opening_cash_empty_or_non_numeric_input_cannot_open_shift(string cash)
    {
        await Start("authenticated", "/open-shift");
        await Page.GetByRole(AriaRole.Radio).Filter(new() { HasText = "Ca sáng" }).ClickAsync();
        await Page.Locator("#opening-cash").FillAsync(cash);
        await Button("Bắt đầu ca").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Expect(Page.Locator("#opening-cash")).ToBeVisibleAsync();
        await App.RestartAsync();
        await Login();
        await Expect(Page.Locator("#opening-cash")).ToBeVisibleAsync();
    }

    [TestCase("-1", "1")][TestCase("12.5", "125")]
    public async Task Opening_cash_filters_non_digit_characters(string cash, string expected)
    {
        await Start("authenticated", "/open-shift");
        await Page.Locator("#opening-cash").FillAsync(cash);
        await Expect(Page.Locator("#opening-cash")).ToHaveValueAsync(expected);
    }

    [Test]
    public async Task Opening_cash_keeps_typed_and_pasted_digits_after_blur_and_submit()
    {
        await Start("authenticated", "/open-shift");
        var cash = Page.Locator("#opening-cash");
        await cash.FillAsync("");
        foreach (var digit in "1000") await cash.PressAsync(digit.ToString());
        await Expect(cash).ToHaveValueAsync("1.000");
        await cash.FillAsync("");
        await cash.FocusAsync();
        await Page.Keyboard.InsertTextAsync("abc1000000");
        await Expect(cash).ToHaveValueAsync("1.000.000");
        await cash.BlurAsync();
        await Expect(cash).ToHaveValueAsync("1.000.000");
        await Page.GetByRole(AriaRole.Radio).Filter(new() { HasText = "Ca sáng" }).ClickAsync();
        await Button("Bắt đầu ca").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/close-shift");
        await Expect(Page.Locator("#actual-cash")).ToHaveValueAsync("1000000", new() { Timeout = 15_000 });
    }

    [TestCase("0")][TestCase("999999999999")]
    public async Task Opening_cash_boundary_is_accepted_and_restart_recovers_authenticated_shift(string amount)
    {
        await Start("authenticated", "/open-shift");
        await Page.GetByRole(AriaRole.Radio).Filter(new() { HasText = "Ca sáng" }).ClickAsync();
        await Page.Locator("#opening-cash").FillAsync(amount);
        await Button("Bắt đầu ca").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Navigate("/close-shift");
        await Expect(Page.Locator("#actual-cash")).ToHaveValueAsync(amount, new() { Timeout = 15_000 });
        await App.RestartAsync();
        await Login();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Navigate("/close-shift");
        await Expect(Page.Locator("#actual-cash")).ToHaveValueAsync(amount, new() { Timeout = 15_000 });
    }

    [Test]
    public async Task Opening_cash_presets_add_clamp_and_reset()
    {
        await Start("authenticated", "/open-shift");
        await Button("+500.000đ").ClickAsync();
        await Button("+1.000.000đ").ClickAsync();
        await Expect(Page.Locator("#opening-cash")).ToHaveValueAsync("1.500.000");
        await Page.Locator("#opening-cash").FillAsync("999999999998");
        await Button("+2.000.000đ").ClickAsync();
        await Expect(Page.Locator("#opening-cash")).ToHaveValueAsync("999.999.999.999");
        await Button("Đặt lại 0").ClickAsync();
        await Expect(Page.Locator("#opening-cash")).ToHaveValueAsync("0");
    }

    [TestCase("-1")][TestCase("")][TestCase("1.5")][TestCase("1000000000000")]
    public async Task Closing_cash_invalid_boundaries_disable_commit(string cash)
    {
        await Start("open-shift", "/close-shift");
        await Page.Locator("#actual-cash").FillAsync(cash);
        await Page.Locator("#actual-cash").BlurAsync();
        await Expect(Page.Locator("#actual-cash")).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(Page.Locator("#actual-cash-error")).ToHaveTextAsync("Tiền mặt thực tế phải là số nguyên VND từ 0 đến 999.999.999.999.");
        await Expect(Button("Kết ca")).ToBeDisabledAsync();
    }

    [TestCase("950000", "Thiếu")][TestCase("1050000", "Thừa")][TestCase("1000000", "Khớp tiền")]
    public async Task Close_shift_reconciliation_requires_reason_and_commits_once(string cash, string difference)
    {
        await Start("open-shift", "/close-shift");
        await Page.Locator("#actual-cash").FillAsync(cash);
        await Page.Locator("#actual-cash").BlurAsync();
        await Expect(Page.GetByText(difference, new() { Exact = true })).ToBeVisibleAsync();
        if (cash != "1000000")
        {
            await Expect(Button("Kết ca")).ToBeDisabledAsync();
            await Expect(Page.Locator("#close-shift-note")).ToHaveAttributeAsync("aria-invalid", "true");
            await Expect(Page.Locator("#close-shift-note-error")).ToHaveTextAsync("Vui lòng nhập lý do chênh lệch tiền mặt.");
            await Page.Locator("#close-shift-note").FillAsync("   ");
            await Page.Locator("#close-shift-note").BlurAsync();
            await Expect(Button("Kết ca")).ToBeDisabledAsync();
            await Expect(Page.Locator("#close-shift-note-error")).ToBeVisibleAsync();
            await Page.Locator("#close-shift-note").FillAsync("Đối soát E2E: kiểm đếm thực tế");
            await Page.GetByRole(AriaRole.Textbox).BlurAsync();
        }
        await Button("Kết ca").ClickAsync();
        await Expect(Page.Locator("#opening-cash")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await App.RestartAsync();
        await Login();
        await Expect(Page.Locator("#opening-cash")).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }
}
