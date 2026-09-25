using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewEInvoiceTests : WebViewFeatureFixture
{
    [Test]
    public async Task Xinvoice_is_only_production_choice_and_cannot_enable_without_series_and_credentials()
    {
        await Start("open-shift", "/settings");
        await Page.Locator("#invoice-mode").SelectOptionAsync("Optional");
        await Page.Locator("#einvoice-provider").SelectOptionAsync("Xinvoice");
        await Page.Locator("#seller-tax").FillAsync("0101234567");
        await Expect(Page.Locator("#einvoice-provider").Locator("option[value='SePay']")).ToHaveCountAsync(0);
        await Expect(Page.GetByText("Bản Debug chỉ tạo nháp Xinvoice, KHÔNG gọi API phát hành.", new() { Exact = false })).ToBeVisibleAsync();
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Ký hiệu hóa đơn Xinvoice phải gồm", new() { Exact = false })).ToBeVisibleAsync();
        await Button("Kiểm tra HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Ký hiệu hóa đơn Xinvoice phải gồm", new() { Exact = false })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Sandbox_contract_is_labeled_non_legal_and_reconciliation_persists_issued_record()
    {
        await Start("open-shift", "/settings");
        await Page.Locator("#invoice-mode").SelectOptionAsync("Optional");
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Chế độ thử nghiệm không phát hành hóa đơn hợp pháp." })).ToBeVisibleAsync();
        await Button("Kiểm tra HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Sandbox kiểm thử sẵn sàng; record này không phải hóa đơn hợp pháp.")).ToBeVisibleAsync();

        await Navigate("/menu-management");
        await CreateProduct("HĐĐT E2E", "50000");
        await Navigate("/");
        await AddToCart(product: "HĐĐT E2E");
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("100.000 ₫").ClickAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await Navigate("/einvoices");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đối soát hóa đơn điện tử" })).ToBeVisibleAsync();
        var row = Page.GetByRole(AriaRole.Table, new() { Name = "Đối soát hóa đơn điện tử" }).GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync("Chưa yêu cầu");
        await row.GetByRole(AriaRole.Button, new() { Name = "Phát hành" }).ClickAsync();
        await Expect(row).ToContainTextAsync("Đã phát hành");

        await Navigate("/financial-corrections");
        await Page.Locator("button[data-target='financial-correction-editor']").ClickAsync();
        var correctionDialog = Dialog("financial-correction-editor");
        await correctionDialog.Locator("#correction-order-code").FillAsync(code);
        await Button(correctionDialog, "Kiểm tra đơn").ClickAsync();
        await Button(correctionDialog, "Hoàn một phần").ClickAsync();
        await correctionDialog.Locator("#refund-line-0").ClickAsync();
        await correctionDialog.Locator("#correction-reason").FillAsync("Khách trả món, cần điều chỉnh HĐĐT");
        await Button(correctionDialog, "Xác nhận hủy / hoàn tiền").ClickAsync();
        await Expect(correctionDialog).ToBeHiddenAsync();
        await Expect(Page.GetByText($"Đã ghi Hoàn một phần cho {code}", new() { Exact = false })).ToBeVisibleAsync();

        await Navigate("/einvoices");
        var correctionRow = Page.GetByRole(AriaRole.Table, new() { Name = "Hàng chờ hóa đơn sai sót" }).GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(correctionRow).ToContainTextAsync("Chờ chọn nghiệp vụ");
        await correctionRow.GetByRole(AriaRole.Button, new() { Name = "Điều chỉnh" }).ClickAsync();
        var confirmation = Dialog("einvoice-correction-confirm");
        await Expect(confirmation).ToContainTextAsync("Provider có thể phát hành chứng từ pháp lý mới");
        await Button(confirmation, "Gửi điều chỉnh").ClickAsync();
        await Expect(confirmation).ToBeHiddenAsync();
        await Expect(correctionRow).ToContainTextAsync("Hoàn tất");

        await App.RestartAsync();
        await Login();
        await Navigate("/einvoices");
        row = Page.GetByRole(AriaRole.Table, new() { Name = "Đối soát hóa đơn điện tử" }).GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync("Đã phát hành");
    }
}
