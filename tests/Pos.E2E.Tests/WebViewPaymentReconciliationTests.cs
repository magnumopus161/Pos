using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewPaymentReconciliationTests : WebViewFeatureFixture
{
    [Test]
    public async Task Verified_sepay_payment_settles_once_and_reconciliation_reports_match()
    {
        await ArrangeSePay("matched");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await Button("Tạo QR").ClickAsync();
        await Expect(Page.GetByText("E2E-QR|REF=", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();

        await Button("Kiểm tra lại").ClickAsync();
        await Expect(Page.GetByText("SePay đã xác minh giao dịch tự động.")).ToBeVisibleAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await Navigate("/payment-reconciliation");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đối soát thanh toán" })).ToBeVisibleAsync();
        await Button("Lấy dữ liệu provider").ClickAsync();
        await Expect(Page.GetByText("Khớp", new() { Exact = true }).Last).ToBeVisibleAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync("Khớp");
        await Expect(row).ToContainTextAsync("54.000 ₫");
    }

    [Test]
    public async Task Missing_provider_transaction_can_be_reasoned_and_resolution_survives_restart()
    {
        await ArrangeSePay("missing");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await Button("Tạo QR").ClickAsync();
        await Navigate("/payment-reconciliation");
        await Button("Lấy dữ liệu provider").ClickAsync();

        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync("Thiếu provider");
        await row.GetByRole(AriaRole.Button, new() { Name = "Xử lý" }).ClickAsync();
        var dialog = Dialog("reconciliation-resolution");
        await Expect(dialog).ToBeVisibleAsync();
        await Page.Locator("#reconciliation-resolution-kind").SelectOptionAsync("Investigated");
        await Page.Locator("#reconciliation-reason").FillAsync("Đã kiểm tra sao kê ca và chưa nhận tiền");
        await Button(dialog, "Lưu audit").ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(row).ToContainTextAsync("Đã điều tra");

        await App.RestartAsync();
        await Login();
        await Navigate("/payment-reconciliation");
        row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync("Đã điều tra");
        await Expect(row).ToContainTextAsync("Đã kiểm tra sao kê ca và chưa nhận tiền");
    }

    private async Task ArrangeSePay(string scenario)
    {
        await StartWithEnvironment("/menu-management", new Dictionary<string, string> { ["POS_E2E_SEPAY"] = scenario });
        await Navigate("/menu-management");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món" })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await CreateProduct();
        await Navigate("/settings");
        await Page.Locator("#qr-provider").SelectOptionAsync("SePay");
        await Page.Locator("#sepay-token-ref").FillAsync("E2E_TOKEN_REF");
        await Page.Locator("#sepay-bank-account-id").FillAsync("e2e-account");
        await Page.Locator("#sepay-account-ref").FillAsync("E2E_ACCOUNT_REF");
        await Page.Locator("#sepay-bank-code").FillAsync("VCB");
        await Page.Locator("#sepay-webhook-ref").FillAsync("E2E_WEBHOOK_REF");
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình thanh toán.")).ToBeVisibleAsync();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
    }
}
