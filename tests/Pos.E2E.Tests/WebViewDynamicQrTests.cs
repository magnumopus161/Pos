using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

// Exercises the application's local VietQR adapter, NOT a live banking settlement integration.
[TestFixture]
public sealed class WebViewDynamicQrTests : WebViewFeatureFixture
{
    private ILocator CreateQrButton => Page.Locator("button:visible").Filter(new() { HasText = "Tạo QR" }).First;
    private async Task ArrangeQr()
    {
        await Start();
        await CreateProduct();
        await Navigate("/settings");
        await Page.Locator("#qr-provider").SelectOptionAsync("VietQR");
        await Page.Locator("#qr-account").FillAsync("123456789");
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình thanh toán.")).ToBeVisibleAsync();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
    }

    [Test]
    public async Task Pending_qr_has_exact_amount_unknown_poll_blocks_leaving_and_manual_confirmation_settles_once()
    {
        await ArrangeQr();
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await CreateQrButton.ClickAsync();
        var payload = Page.Locator("p").Filter(new() { HasText = "VIETQR|ACC=" });
        await Expect(payload).ToContainTextAsync("ACC=123456789|AMT=54000|CCY=VND|REF=" + code);
        var originalPayload = await payload.InnerTextAsync();
        await Expect(CreateQrButton).ToBeDisabledAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Button("Kiểm tra lại").ClickAsync();
        await Expect(Page.GetByText("VietQR cục bộ chưa có kênh đối soát tự động; vui lòng kiểm tra ngân hàng trước khi xác nhận thủ công.")).ToBeVisibleAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Expect(payload).ToHaveTextAsync(originalPayload);

        await App.RestartAsync();
        await Login();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Đã khôi phục giao dịch có trạng thái chưa rõ", new() { Exact = false })).ToBeVisibleAsync();
        payload = Page.Locator("p").Filter(new() { HasText = "VIETQR|ACC=" });
        await Expect(CreateQrButton).ToBeDisabledAsync();
        await Button("Quay lại bán hàng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "payment attempt" })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("header p")).ToHaveTextAsync(code);
        await Expect(payload).ToHaveTextAsync(originalPayload);
        await Page.Locator("#payment-reference").FillAsync("BANK-CONFIRMED-E2E");
        await Page.GetByRole(AriaRole.Checkbox).CheckAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/history");
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("Đã thanh toán");
        await Expect(row).ToContainTextAsync("54.000 ₫");
    }

    [Test]
    public async Task Changing_split_amount_after_qr_creation_cannot_settle_stale_qr()
    {
        await ArrangeQr();
        await Button("Kết hợp").ClickAsync();
        await Page.Locator("#cash-allocation").FillAsync("20000");
        await Page.Locator("#split-tendered").FillAsync("50000");
        await CreateQrButton.ClickAsync();
        var payload = Page.Locator("p").Filter(new() { HasText = "VIETQR|ACC=" });
        await Expect(payload).ToContainTextAsync("|AMT=34000|");
        await Page.Locator("#cash-allocation").FillAsync("30000");
        await Page.Locator("#split-reference").FillAsync("STALE-QR-E2E");
        await Page.GetByRole(AriaRole.Checkbox).CheckAsync();
        await Expect(CreateQrButton).ToBeDisabledAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Số tiền QR hiện tại không khớp phần còn lại" })).ToBeVisibleAsync();
        await Expect(payload).ToContainTextAsync("|AMT=34000|");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/checkout$"));
        await Button("Quay lại bán hàng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "payment attempt" })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Navigate("/orders");
        await Expect(Page.GetByText("Chưa có đơn hàng", new() { Exact = true })).ToBeVisibleAsync();
    }
}
