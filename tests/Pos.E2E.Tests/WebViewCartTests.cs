using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewCartTests : WebViewFeatureFixture
{
    private ILocator Cart => Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" });
    private ILocator Lines => Cart.Locator("[data-slot='item']");
    private async Task ArrangeCart()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart();
    }

    [Test]
    public async Task Identical_lines_merge_quantity_changes_and_zero_removes_line()
    {
        await ArrangeCart();
        await AddToCart();
        await Expect(Lines).ToHaveCountAsync(1);
        await Expect(Lines).ToContainTextAsync("100.000 ₫");
        await Button("Tăng số lượng").ClickAsync();
        await Expect(Lines).ToContainTextAsync("150.000 ₫");
        for (var i = 0; i < 3; i++) await Button("Giảm số lượng").ClickAsync();
        await Expect(Lines).ToHaveCountAsync(0);
        await Expect(Button("Hoàn tất")).ToBeDisabledAsync();
    }

    [Test]
    public async Task Different_notes_keep_lines_separate_and_editing_note_merges_them()
    {
        await ArrangeCart();
        await AddToCart("Không đá, ít đường");
        await Expect(Lines).ToHaveCountAsync(2);
        await Button(Lines.Nth(0), "Sửa ghi chú " + Product).ClickAsync();
        await Page.Locator("#line-note").FillAsync("Không đá, ít đường");
        await Button(Dialog("line-note-editor"), "Lưu ghi chú").ClickAsync();
        await Expect(Dialog("line-note-editor")).ToBeHiddenAsync();
        await Expect(Lines).ToHaveCountAsync(1);
        await Expect(Lines).ToContainTextAsync("Không đá, ít đường");
        await Expect(Lines).ToContainTextAsync("100.000 ₫");
        await Button("Xóa toàn bộ giỏ hàng").ClickAsync();
        await Expect(Lines).ToHaveCountAsync(0);
        await Expect(Button("Hoàn tất")).ToBeDisabledAsync();
    }

    [TestCase("Giảm 10%", "48.600 ₫")][TestCase("Giảm 20%", "43.200 ₫")]
    public async Task Preset_discount_recalculates_vat_and_clear_restores_total(string preset, string total)
    {
        await ArrangeCart();
        await Page.Locator("button[data-target='discounts-promotions']").ClickAsync();
        await Button(Dialog("discounts-promotions"), preset).ClickAsync();
        await Expect(Dialog("discounts-promotions").GetByRole(AriaRole.Alert)).ToContainTextAsync("Vui lòng nhập lý do giảm giá.");
        await Page.Locator("#discount-reason").FillAsync("Ưu đãi E2E");
        await Page.Locator("#discount-reason").BlurAsync();
        await Button(Dialog("discounts-promotions"), preset).ClickAsync();
        await Button(Dialog("discounts-promotions"), "Đóng").ClickAsync();
        await Expect(Cart.GetByText(total, new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("button[data-target='discounts-promotions']").ClickAsync();
        await Button(Dialog("discounts-promotions"), "Xóa giảm").ClickAsync();
        await Button(Dialog("discounts-promotions"), "Đóng").ClickAsync();
        await Expect(Cart.GetByText("54.000 ₫", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Search_miss_then_category_filter_restores_product_and_cancel_does_not_add()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        var search = Page.GetByPlaceholder("Tìm kiếm sản phẩm...");
        var product = Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product });
        await search.FillAsync("__NO_SUCH_PRODUCT__");
        await Expect(product).ToHaveCountAsync(0);
        await search.FillAsync("");
        await ChooseCombobox("sales-category-filter", "Trà E2E");
        await Expect(product).ToBeVisibleAsync();
        await product.ClickAsync();
        await Button(Dialog("product-configurator"), "Hủy").ClickAsync();
        await Expect(Lines).ToHaveCountAsync(0);
        await Expect(Button("Hoàn tất")).ToBeDisabledAsync();
    }
}
