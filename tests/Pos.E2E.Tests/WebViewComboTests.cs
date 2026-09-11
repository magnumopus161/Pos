using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewComboTests : WebViewFeatureFixture
{
    private ILocator Editor => Dialog("menu-combo-editor");
    private async Task NewCombo()
    {
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Combo" }).ClickAsync();
        await Page.Locator("button[data-target='menu-combo-editor']").First.ClickAsync();
        await Page.Locator("#combo-name").FillAsync("Combo E2E");
        await Page.Locator("#combo-price").FillAsync("40000");
        await Editor.Locator("input[id^='combo-slot-label-']").FillAsync("Đồ uống E2E");
    }

    [TestCase("-1", "1", "0")]
    [TestCase("", "1", "0")]
    [TestCase("40000", "0", "0")]
    [TestCase("40000", "1.5", "0")]
    [TestCase("40000", "1", "-1")]
    public async Task Invalid_price_quantity_or_surcharge_is_rejected(string price, string quantity, string surcharge)
    {
        await Start();
        await NewCombo();
        await Page.Locator("#combo-price").FillAsync(price);
        await Editor.Locator("input[id^='combo-slot-quantity-']").FillAsync(quantity);
        var quantityInput = Editor.Locator("input[id^='combo-slot-quantity-']");
        var surchargeInput = Editor.Locator("input[id^='combo-slot-surcharge-']");
        await surchargeInput.FillAsync(surcharge);
        await Button(Editor, "Lưu combo").ClickAsync();

        var invalidInput = price is "" or "-1"
            ? Page.Locator("#combo-price")
            : quantity is "0" or "1.5"
                ? quantityInput
                : surchargeInput;
        await Expect(invalidInput).ToHaveAttributeAsync("aria-invalid", "true");
        await Expect(invalidInput.Locator("..").GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Expect(Editor).ToBeVisibleAsync();
    }

    [TestCase(1)][TestCase(2)]
    public async Task Combo_allowed_product_and_required_quantity_persist_and_use_combo_base_price(int quantity)
    {
        await Start();
        await CreateProduct();
        await NewCombo();
        await Editor.Locator("input[id^='combo-slot-quantity-']").FillAsync(quantity.ToString());
        await Editor.Locator("[data-slot='combobox-trigger']").Nth(1).ClickAsync();
        await Page.Locator("[id^='combo-product-list-'] [data-slot='combobox-item']").Filter(new() { HasText = Product }).ClickAsync();
        await Page.Locator("#combo-name").ClickAsync();
        await Expect(Editor).ToBeVisibleAsync();
        await Button(Editor, "Lưu combo").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Page.Locator("button[data-target='combo-configurator']").Filter(new() { HasText = "Combo E2E" }).ClickAsync();
        var config = Dialog("combo-configurator");
        await Expect(config.Locator("button[data-combo-slot]")).ToHaveCountAsync(quantity);
        // Each slot must be filled, and only the explicitly allowed product may appear.
        for (var index = 0; index < quantity; index++)
        {
            await Expect(Button(config, "Thêm combo")).ToBeDisabledAsync();
            await Expect(config.Locator("button[data-combo-slot]").Nth(index)).ToHaveTextAsync(Product);
            await config.Locator("button[data-combo-slot]").Nth(index).ClickAsync();
        }
        await Button(config, "Thêm combo").ClickAsync();
        await Expect(config).ToBeHiddenAsync();
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" });
        await Expect(cart).ToContainTextAsync("Combo E2E");
        await Expect(cart.GetByText("43.200 ₫", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var code = await PayCash();
        await Navigate("/history");
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("Combo E2E");
        await Expect(row).ToContainTextAsync("43.200 ₫");
    }

    [Test]
    public async Task Combo_without_slots_is_rejected_and_cancel_does_not_save()
    {
        await Start();
        await NewCombo();
        await Button(Editor, "Gỡ slot").ClickAsync();
        await Button(Editor, "Lưu combo").ClickAsync();
        await Expect(Editor.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
        await Button(Editor, "Hủy").ClickAsync();
        await Navigate("/");
        await Expect(Page.Locator("button[data-target='combo-configurator']").Filter(new() { HasText = "Combo E2E" })).ToHaveCountAsync(0);
    }
}
