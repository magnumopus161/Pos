using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewOptionTests : WebViewFeatureFixture
{
    private ILocator Editor => Dialog("menu-option-group-editor");
    private async Task NewGroup()
    {
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Nhóm tùy chọn" }).ClickAsync();
        await Page.Locator("button[data-target='menu-option-group-editor']").First.ClickAsync();
        await Page.Locator("#option-group-label").FillAsync("Topping E2E");
        await Editor.Locator("input[id^='option-value-label-']").First.FillAsync("Trân châu");
        await Editor.Locator("input[id^='option-value-price-']").First.FillAsync("5000");
    }

    [TestCase("", "1", "1")]
    [TestCase("Topping E2E", "-1", "1")]
    [TestCase("Topping E2E", "2", "1")]
    [TestCase("Topping E2E", "1", "0")]
    [TestCase("Topping E2E", "1.5", "2")]
    public async Task Invalid_group_name_or_selection_bounds_do_not_save(string name, string min, string max)
    {
        await Start();
        await NewGroup();
        await Page.Locator("#option-group-label").FillAsync(name);
        await Page.Locator("#option-mode-multiple").CheckAsync();
        await Page.Locator("#option-group-min").FillAsync(min);
        await Page.Locator("#option-group-max").FillAsync(max);
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Expect(Editor).ToBeVisibleAsync();
        await Button(Editor, "Hủy").ClickAsync();
        await Expect(Page.Locator("[data-slot='item-title']").Filter(new() { HasText = "Topping E2E" })).ToHaveCountAsync(0);
    }

    [TestCase("")][TestCase("Trân châu")]
    public async Task Blank_or_duplicate_option_value_is_rejected(string secondLabel)
    {
        await Start();
        await NewGroup();
        await Button(Editor, "Giá trị").ClickAsync();
        await Editor.Locator("input[id^='option-value-label-']").Nth(1).FillAsync(secondLabel);
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Expect(Editor).ToBeVisibleAsync();
    }

    [TestCase(true)][TestCase(false)]
    public async Task Assignment_persists_and_required_selection_and_surcharge_affect_cart(bool required)
    {
        await Start();
        await CreateProduct();
        await NewGroup();
        await Button(Editor, "Lưu nhóm").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();
        await Button("Sửa món " + Product).ClickAsync();
        await Page.GetByLabel("Chọn nhóm tùy chọn để gán", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-option-group-list [data-slot='combobox-item']").Filter(new() { HasText = "Topping E2E" }).ClickAsync();
        await Button(Dialog("menu-product-editor"), "Gán nhóm").ClickAsync();
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bắt buộc Topping E2E", Exact = true }).SetCheckedAsync(required);
        await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product }).ClickAsync();
        var config = Dialog("product-configurator");
        var add = Button(config, "Thêm vào giỏ");
        if (required) await Expect(add).ToBeDisabledAsync();
        else await Expect(add).ToBeEnabledAsync();
        await config.GetByRole(AriaRole.Button).Filter(new() { HasText = "Trân châu" }).ClickAsync();
        await Expect(add).ToBeEnabledAsync();
        await add.ClickAsync();
        await Expect(config).ToBeHiddenAsync();
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" });
        await Expect(cart).ToContainTextAsync("Trân châu");
        await Expect(cart.GetByText("59.400 ₫", new() { Exact = true })).ToBeVisibleAsync();
    }
}
