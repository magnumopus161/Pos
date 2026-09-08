using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewPromotionTests : WebViewFeatureFixture
{
    [Test]
    public async Task Promotion_create_edit_cancel_toggle_and_restart_preserve_one_rule()
    {
        await Start(route: "/promotions");
        await Button("Thêm promotion").ClickAsync();
        var editor = Dialog("promotion-editor");
        await Page.Locator("#promotion-label").FillAsync("Happy hour E2E");
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Happy hour E2E" });
        await Expect(row).ToHaveCountAsync(1);
        await Button(row, "Sửa").ClickAsync();
        await Page.Locator("#promotion-label").FillAsync("Cancelled change");
        await Button(editor, "Hủy").ClickAsync();
        await Expect(row).ToHaveCountAsync(1);
        await Button(row, "Sửa").ClickAsync();
        await Expect(Page.Locator("#promotion-label")).ToHaveValueAsync("Happy hour E2E");
        await Page.Locator("#promotion-value").FillAsync("15");
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(row).ToContainTextAsync("15%");
        await Button(row, "Tắt").ClickAsync();
        await Expect(row).ToContainTextAsync("Tạm tắt");
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/promotions");
        row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Happy hour E2E" });
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("15%");
        await Expect(row).ToContainTextAsync("Tạm tắt");
        await Button(row, "Bật").ClickAsync();
        await Expect(row).ToContainTextAsync("Đang bật");
    }

    [Test]
    public async Task Live_cart_applies_promotion_and_coupon_reserves_releases_then_consumes_once()
    {
        await Start();
        await CreateProduct();
        await Navigate("/promotions");
        await Button("Thêm promotion").ClickAsync();
        await Page.Locator("#promotion-label").FillAsync("Tự động tại quầy");
        await Button(Dialog("promotion-editor"), "Lưu promotion").ClickAsync();
        await Expect(Dialog("promotion-editor")).ToBeHiddenAsync();

        await Button("Thêm coupon").ClickAsync();
        var couponEditor = Dialog("coupon-editor");
        await Page.Locator("#coupon-admin-code").FillAsync("LIVE10");
        await Page.Locator("#coupon-admin-label").FillAsync("Coupon live");
        await couponEditor.Locator("[data-slot='field']").Filter(new() { HasText = "Cho cộng dồn" }).GetByRole(AriaRole.Switch).ClickAsync();
        await Button(couponEditor, "Lưu coupon").ClickAsync();
        await Expect(couponEditor).ToBeHiddenAsync();

        await Navigate("/");
        await AddToCart();
        var discounts = Dialog("discounts-promotions");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Giảm giá & khuyến mãi" }).ClickAsync();
        await Expect(discounts.GetByText("Tự động tại quầy", new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#coupon-code").FillAsync("INVALID");
        await discounts.GetByRole(AriaRole.Button, new() { Name = "Áp dụng", Exact = true }).First.ClickAsync();
        await Expect(discounts.GetByRole(AriaRole.Alert)).ToContainTextAsync("không tồn tại");
        await Page.Locator("#coupon-code").FillAsync("live-10");
        await discounts.GetByRole(AriaRole.Button, new() { Name = "Áp dụng", Exact = true }).First.ClickAsync();
        await Expect(discounts.GetByText("Coupon LI***10 hợp lệ", new() { Exact = false })).ToBeVisibleAsync();
        await Button(discounts, "Đóng").ClickAsync();

        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Button("Quay lại bán hàng").ClickAsync();
        await Button("Hoàn tất").ClickAsync();
        await PayCash();

        await Navigate("/promotions");
        var couponRow = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "LIVE10" });
        await Expect(couponRow).ToContainTextAsync("1 / ∞");
    }

    [Test]
    public async Task Promotion_invalid_values_stay_open_and_cancel_does_not_create_rule()
    {
        await Start(route: "/promotions");
        await Button("Thêm promotion").ClickAsync();
        var editor = Dialog("promotion-editor");
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor.GetByRole(AriaRole.Alert)).ToContainTextAsync("Tên promotion là bắt buộc");
        await Page.Locator("#promotion-label").FillAsync("Invalid E2E");
        await Page.Locator("#promotion-value").FillAsync("101");
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor.GetByRole(AriaRole.Alert)).ToContainTextAsync("100%");
        await Page.Locator("#promotion-value").FillAsync("10");
        await PickDate("promotion-start", DateOnly.FromDateTime(DateTime.Today.AddDays(8)));
        await Button(editor, "Lưu promotion").ClickAsync();
        await Expect(editor.GetByRole(AriaRole.Alert)).ToContainTextAsync("Thời gian");
        await Button(editor, "Hủy").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Invalid E2E" })).ToHaveCountAsync(0);
    }
}
