using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewCheckoutEdgeTests : WebViewFeatureFixture
{
    [Test]
    public async Task Changed_cart_uses_new_payment_snapshot_and_updated_total()
    {
        await ArrangeCheckout();
        await Button("Quay lại bán hàng").ClickAsync();
        await Button("Tăng số lượng").ClickAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("aside")).ToContainTextAsync("108.000 ₫");
        await Expect(Page.GetByText("Đã khôi phục phiên thanh toán chưa hoàn tất của ca hiện tại.")).ToHaveCountAsync(0);
        // Use keypad: suggestions change with order total.
        await Button("1").ClickAsync();
        await Button("000").ClickAsync();
        await Button("000").ClickAsync();
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/history");
        await Expect(Page.Locator("tbody tr").Filter(new() { HasText = code })).ToContainTextAsync("108.000 ₫");
    }

    [TestCase("unavailable")][TestCase("archive")]
    public async Task Catalog_changed_after_cart_add_blocks_stale_checkout(string change)
    {
        await ArrangeCheckout();
        await Button("Quay lại bán hàng").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/menu-management");
        if (change == "unavailable")
        {
            await Button("Sửa món " + Product).ClickAsync();
            await Page.Locator("#product-availability").UncheckAsync();
            await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();
            await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
        }
        else
        {
            await Button("Lưu trữ món " + Product).ClickAsync();
            await Expect(Button("Lưu trữ món " + Product)).ToHaveCountAsync(0);
        }
        await Navigate("/checkout");
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "hiện không còn bán" })).ToBeVisibleAsync();
        await Button("1").ClickAsync();
        await Button("000").ClickAsync();
        await Button("000").ClickAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Button("Quay lại bán hàng").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/orders");
        await Expect(Page.GetByText("Chưa có đơn hàng", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Rapid_confirmation_creates_only_one_paid_order()
    {
        await ArrangeCheckout();
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("54.000 ₫").ClickAsync();
        // Dispatch both clicks before Blazor can render the disabled state.
        await Button("Xác nhận thanh toán").EvaluateAsync("e => { e.click(); e.click(); }");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/history");
        var rows = Page.Locator("tbody tr").Filter(new() { Has = Page.Locator("button[data-target^='history-']") });
        await Expect(rows).ToHaveCountAsync(1);
        await Expect(rows).ToContainTextAsync(code);
        await Expect(rows).ToContainTextAsync("54.000 ₫");
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/history");
        await Expect(Page.Locator("tbody tr").Filter(new() { Has = Page.Locator("button[data-target^='history-']") })).ToHaveCountAsync(1);
        await Expect(Page.Locator("tbody tr").Filter(new() { HasText = code })).ToContainTextAsync("54.000 ₫");
    }

    [TestCase("QR")][TestCase("Thẻ")][TestCase("Ví điện tử")]
    public async Task Changing_method_preserves_customer_note_but_clears_payment_authorization(string method)
    {
        await ArrangeCheckout();
        await Button("Quay lại bán hàng").ClickAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thành viên" }).ClickAsync();
        var suffix = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()[^5..];
        var customerName = $"Nguyễn Thị Hồng {suffix}";
        await Page.Locator("#new-order-customer-name").FillAsync(customerName);
        await Page.Locator("#new-order-customer-phone").FillAsync($"09123{suffix}");
        await Button(Dialog("customer-lookup"), "Tạo và gắn khách hàng").ClickAsync();
        await Expect(Page.GetByText("Đang gắn", new() { Exact = true })).ToBeVisibleAsync();
        await Button(Dialog("customer-lookup"), "Đóng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Button).Filter(new() { HasText = customerName })).ToBeVisibleAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("#customer")).ToHaveValueAsync(customerName);
        await Page.Locator("#note").FillAsync("Giao tầng 2 <không đá>");
        await Button(method).ClickAsync();
        await Page.Locator("#payment-reference").FillAsync("REF-PRIVATE");
        await Expect(Page.Locator("#payment-reference")).ToHaveValueAsync("REF-PRIVATE");
        await Page.Locator("#payment-reference-confirmed").CheckAsync(new() { Force = true });
        await Expect(Button("Xác nhận thanh toán")).ToBeEnabledAsync();
        await Button("Tiền mặt").ClickAsync();
        await Button(method).ClickAsync();
        await Expect(Page.Locator("#customer")).ToHaveValueAsync(customerName);
        await Expect(Page.Locator("#note")).ToHaveValueAsync("Giao tầng 2 <không đá>");
        await Expect(Page.Locator("#payment-reference")).ToHaveValueAsync("");
        await Expect(Page.GetByRole(AriaRole.Checkbox)).Not.ToBeCheckedAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
    }
}
