using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewPricingTests : WebViewFeatureFixture
{
    [Test]
    public async Task Published_price_book_and_service_charge_apply_and_survive_restart()
    {
        await Start();
        await CreateProduct(price: "50000");
        await Navigate("/pricing");

        await Button("Bảng giá").ClickAsync();
        var book = Dialog("price-book-editor");
        await Page.Locator("#pricing-book-code").FillAsync("TAKEAWAY-E2E");
        await Page.Locator("#pricing-book-name").FillAsync("Giá mang đi E2E");
        await ChooseCombobox("pricing-book-product", Product);
        await Page.Locator("#pricing-book-price").FillAsync("40000");
        await Button(book, "Thêm/cập nhật món").ClickAsync();
        await Expect(book).ToContainTextAsync(Product);
        await Expect(book).ToContainTextAsync("40.000 ₫");
        await Page.Locator("#pricing-book-reason").FillAsync("Kiểm thử US-24");
        await Button(book, "Xem xung đột").ClickAsync();
        await Button(book, "Phát hành").ClickAsync();
        await Expect(book).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Giá mang đi E2E" })).ToContainTextAsync("Đã phát hành");

        await Button("Phụ thu").ClickAsync();
        var charge = Dialog("service-charge-editor");
        await Page.Locator("#charge-code").FillAsync("SERVICE-E2E");
        await Page.Locator("#charge-name").FillAsync("Phí phục vụ E2E");
        await Page.Locator("#charge-value").FillAsync("10");
        await Page.Locator("#charge-reason").FillAsync("Kiểm thử US-24");
        await Button(charge, "Xem xung đột").ClickAsync();
        await Button(charge, "Phát hành").ClickAsync();
        await Expect(charge).ToBeHiddenAsync();

        var chargeRow = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Phí phục vụ E2E" });
        await chargeRow.GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true }).ClickAsync();
        await Expect(Page.Locator("#charge-value")).ToHaveValueAsync("10");
        await Button(charge, "Hủy").ClickAsync();
        await Button("Phụ thu").ClickAsync();
        await Expect(Page.Locator("#charge-value")).ToHaveValueAsync("5");
        await Expect(Page.Locator("#charge-branch")).ToHaveValueAsync("*");
        await Expect(Page.Locator("#charge-priority")).ToHaveValueAsync("0");
        await Button(charge, "Hủy").ClickAsync();

        await Navigate("/");
        await AddToCart();
        await Expect(Page.GetByText("Phụ thu · Phí phục vụ E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("aside")).ToContainTextAsync("40.000 ₫");
        await Expect(Page.Locator("aside")).ToContainTextAsync("4.000 ₫");

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/pricing");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Giá mang đi E2E" })).ToContainTextAsync("Đã phát hành");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Phí phục vụ E2E" })).ToContainTextAsync("Đã phát hành");
    }

    [Test]
    public async Task Permissioned_price_override_requires_reason_and_is_audited_after_payment()
    {
        await Start();
        await CreateProduct(price: "50000");
        await Navigate("/");
        await AddToCart();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Đổi giá " + Product, Exact = true }).ClickAsync();
        var editor = Dialog("price-override-editor");
        await Page.Locator("#override-unit-price").FillAsync("30000");
        await Button(editor, "Xác nhận đổi giá").ClickAsync();
        await Expect(editor.GetByRole(AriaRole.Alert)).ToContainTextAsync("Lý do");
        await Page.Locator("#override-reason").FillAsync("Khách hợp đồng E2E");
        await Button(editor, "Xác nhận đổi giá").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(Page.Locator("aside")).ToContainTextAsync("30.000 ₫");
        await Button("Hoàn tất").ClickAsync();
        var code = await PayCash();
        await Navigate("/pricing");
        await Expect(Page.GetByText("PriceOverride", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText(code, new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Khách hợp đồng E2E", new() { Exact = false })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Publish_requires_reason_and_fresh_conflict_preview()
    {
        await Start(route: "/pricing");
        await Button("Bảng giá").ClickAsync();
        var editor = Dialog("price-book-editor");
        await Page.Locator("#pricing-book-code").FillAsync("INVALID-E2E");
        await Page.Locator("#pricing-book-name").FillAsync("Thiếu preview");
        await Button(editor, "Phát hành").ClickAsync();
        await Expect(editor.GetByRole(AriaRole.Alert)).ToContainTextAsync("ít nhất một món");
        await Button(editor, "Hủy").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
    }
}
