using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewPaymentTests : WebViewFeatureFixture
{
    private async Task AssertPaid(string code)
    {
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/history");
        await Page.GetByPlaceholder("Tìm mã đơn, thu ngân, tên món...").FillAsync(code);
        var row = Page.Locator("tbody tr").Filter(new() { HasText = code });
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("Đã thanh toán");
        await Expect(row).ToContainTextAsync("54.000 ₫");
    }

    [TestCase("QR")][TestCase("Thẻ")][TestCase("Ví điện tử")]
    public async Task Manual_payment_requires_reference_and_confirmation_and_saves_once(string method)
    {
        await ArrangeCheckout();
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button(method).ClickAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Page.Locator("#payment-reference").FillAsync("REF-E2E-001");
        await Page.Locator("#payment-reference").BlurAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Page.GetByRole(AriaRole.Checkbox).CheckAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeEnabledAsync();
        await Page.Locator("#payment-reference").FillAsync("   ");
        await Page.Locator("#payment-reference").BlurAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Page.Locator("#payment-reference").FillAsync("REF-E2E-001");
        await Page.Locator("#payment-reference").BlurAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await AssertPaid(code);
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await AssertPaid(code);
    }

    [TestCase("0", "50000")][TestCase("-1", "50000")]
    [TestCase("54000", "54000")][TestCase("54001", "55000")]
    [TestCase("20000", "19999")][TestCase("", "50000")]
    public async Task Split_payment_rejects_invalid_allocation_or_underpayment(string cash, string tendered)
    {
        await ArrangeCheckout();
        await Button("Kết hợp").ClickAsync();
        await Page.Locator("#cash-allocation").FillAsync(cash);
        await Page.Locator("#split-tendered").FillAsync(tendered);
        await Page.Locator("#split-reference").FillAsync("SPLIT-E2E");
        await Page.GetByRole(AriaRole.Checkbox).CheckAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
    }

    [Test]
    public async Task Split_payment_completes_and_method_switch_resets_manual_confirmation()
    {
        await ArrangeCheckout();
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await Page.Locator("#payment-reference").FillAsync("OLD-REF");
        await Page.GetByRole(AriaRole.Checkbox).CheckAsync();
        await Button("Kết hợp").ClickAsync();
        await Expect(Page.Locator("#split-reference")).ToHaveValueAsync("");
        await Expect(Page.GetByRole(AriaRole.Checkbox)).Not.ToBeCheckedAsync();
        await Page.Locator("#cash-allocation").FillAsync("20000");
        await Page.Locator("#split-tendered").FillAsync("50000");
        await Page.Locator("#split-reference").FillAsync("SPLIT-E2E");
        await Page.GetByRole(AriaRole.Checkbox).CheckAsync();
        await Expect(Page.GetByText("34.000 ₫", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("30.000 ₫", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await AssertPaid(code);
    }

    [Test]
    public async Task Cash_keypad_caps_amount_backspaces_and_exact_payment_completes()
    {
        await ArrangeCheckout();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Button("1").ClickAsync();
        for (var i = 0; i < 4; i++) await Button("000").ClickAsync();
        await Expect(Page.GetByText("1.000.000.000 ₫", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Xóa một chữ số").ClickAsync();
        await Expect(Page.GetByText("100.000.000 ₫", new() { Exact = true })).ToBeVisibleAsync();
        for (var i = 0; i < 10; i++) await Button("Xóa một chữ số").ClickAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Button("54.000 ₫").ClickAsync();
        await Expect(Page.GetByText("Tiền thối", new() { Exact = true })).ToBeVisibleAsync();
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("Xác nhận thanh toán").ClickAsync();
        await AssertPaid(code);
    }

    [Test]
    public async Task Leaving_empty_payment_session_unlocks_bill_without_creating_order()
    {
        await ArrangeCheckout();
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("Quay lại bán hàng").ClickAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToHaveTextAsync(code);
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Expect(Page.GetByText("Đã khôi phục phiên thanh toán chưa hoàn tất của ca hiện tại.")).ToHaveCountAsync(0);
        await Button("Quay lại bán hàng").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/orders");
        await Expect(Page.GetByText("Chưa có đơn hàng", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Empty_cart_direct_checkout_returns_to_sales()
    {
        await Start("open-shift", "/checkout");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Button("Hoàn tất")).ToBeDisabledAsync();
        await Expect(Button("Xác nhận thanh toán")).ToHaveCountAsync(0);
    }
}
