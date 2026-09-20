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
    public async Task Category_eligible_combo_edit_disable_archive_restore_and_delete_persist_across_restart()
    {
        await Start();
        await CreateProduct();
        await NewCombo();
        await Editor.Locator("[data-slot='combobox-trigger']").First.ClickAsync();
        await Page.Locator("[id^='combo-category-list-'] [data-slot='combobox-item']").Filter(new() { HasText = "Trà E2E" }).ClickAsync();
        await Page.Locator("#combo-name").ClickAsync();
        await Button(Editor, "Slot").ClickAsync();
        var slotLabels = Editor.Locator("input[id^='combo-slot-label-']");
        await Expect(slotLabels).ToHaveCountAsync(2);
        await slotLabels.Nth(1).FillAsync("Ăn kèm E2E");
        await Editor.Locator("[data-slot='combobox-trigger']").Nth(2).ClickAsync();
        await Page.Locator("[id^='combo-category-list-'] [data-slot='combobox-item']").Filter(new() { HasText = "Trà E2E" }).Last.ClickAsync();
        await Page.Locator("#combo-name").ClickAsync();
        var secondSlot = slotLabels.Nth(1).Locator("xpath=ancestor::*[@data-slot='card'][1]");
        await Button(secondSlot, "Đưa slot lên").ClickAsync();
        await Expect(slotLabels.Nth(0)).ToHaveValueAsync("Ăn kèm E2E");
        await Expect(slotLabels.Nth(1)).ToHaveValueAsync("Đồ uống E2E");
        await Button(Editor, "Lưu combo").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();

        var comboItem = Page.Locator("[data-slot='item']").Filter(new() { HasText = "Combo E2E" }).First;
        await Button(comboItem, "Sửa").ClickAsync();
        await Page.Locator("#combo-name").FillAsync("Combo sửa E2E");
        await Page.Locator("#combo-price").FillAsync("42000");
        await Editor.GetByRole(AriaRole.Switch, new() { Name = "Đang bán", Exact = true }).SetCheckedAsync(false);
        await Button(Editor, "Lưu combo").ClickAsync();
        await Expect(Editor).ToBeHiddenAsync();

        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.Locator("button[data-target='combo-configurator']").Filter(new() { HasText = "Combo sửa E2E" })).ToHaveCountAsync(0);

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/menu-management");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món", Exact = true })).ToBeVisibleAsync();
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Combo sản phẩm" }).ClickAsync();
        comboItem = Page.Locator("[data-slot='item']").Filter(new() { HasText = "Combo sửa E2E" }).First;
        await Expect(comboItem).ToContainTextAsync("42.000 ₫");
        await Expect(comboItem).ToContainTextAsync("Tạm tắt");
        await Button(comboItem, "Sửa").ClickAsync();
        slotLabels = Editor.Locator("input[id^='combo-slot-label-']");
        await Expect(slotLabels.Nth(0)).ToHaveValueAsync("Ăn kèm E2E");
        await Expect(slotLabels.Nth(1)).ToHaveValueAsync("Đồ uống E2E");
        await Editor.GetByRole(AriaRole.Switch, new() { Name = "Đang bán", Exact = true }).SetCheckedAsync(true);
        await Button(Editor, "Lưu combo").ClickAsync();
        await Button(comboItem, "Lưu trữ").ClickAsync();
        await Expect(comboItem).ToContainTextAsync("Đã lưu trữ");

        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.Locator("button[data-target='combo-configurator']").Filter(new() { HasText = "Combo sửa E2E" })).ToHaveCountAsync(0);
        await Navigate("/menu-management");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món", Exact = true })).ToBeVisibleAsync();
        var restore = Button("Khôi phục combo Combo sửa E2E");
        if (!await restore.IsVisibleAsync())
            await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Combo sản phẩm" }).ClickAsync();
        await Expect(restore).ToBeVisibleAsync();
        await restore.ClickAsync();

        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.Locator("button[data-target='combo-configurator']").Filter(new() { HasText = "Combo sửa E2E" })).ToBeVisibleAsync();
        await Navigate("/menu-management");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món", Exact = true })).ToBeVisibleAsync();
        await Button("Sửa món " + Product).ClickAsync();
        var productEditor = Dialog("menu-product-editor");
        await productEditor.GetByRole(AriaRole.Switch, new() { Name = "Trạng thái đang bán", Exact = true }).SetCheckedAsync(false);
        await Button(productEditor, "Lưu món").ClickAsync();
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Page.Locator("button[data-target='combo-configurator']").Filter(new() { HasText = "Combo sửa E2E" }).ClickAsync();
        var comboConfigurator = Dialog("combo-configurator");
        await Expect(comboConfigurator.Locator("button[data-combo-slot]")).ToHaveCountAsync(0);
        await Expect(Button(comboConfigurator, "Thêm combo")).ToBeDisabledAsync();
        await comboConfigurator.Locator("[data-slot='dialog-close']").First.ClickAsync();

        await Navigate("/menu-management");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món", Exact = true })).ToBeVisibleAsync();
        if (!await Button(comboItem, "Lưu trữ").IsVisibleAsync())
            await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Combo sản phẩm" }).ClickAsync();
        comboItem = Page.Locator("[data-slot='item']").Filter(new() { HasText = "Combo sửa E2E" }).First;
        await Button(comboItem, "Lưu trữ").ClickAsync();
        await Button("Xóa combo Combo sửa E2E").ClickAsync();
        var confirmation = Page.Locator("[data-slot='alert-dialog']").Filter(new() { HasText = "Xóa combo?" });
        await Button(confirmation, "Xóa combo").ClickAsync();
        await Expect(confirmation).ToBeHiddenAsync();
        await Expect(comboItem).ToHaveCountAsync(0);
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
