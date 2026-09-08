using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

// Real catalog forms, not seeded option data. A representative milk-tea recipe:
// required size/ice/sugar plus optional multi-select toppings (maximum two).
[TestFixture]
public sealed class WebViewMilkTeaTests : WebViewFeatureFixture
{
    private ILocator Config => Dialog("product-configurator");
    private ILocator Cart => Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" });
    private static readonly string[] Groups = ["Size E2E", "Đá E2E", "Đường E2E", "Topping E2E"];

    private async Task ArrangeMilkTea()
    {
        await Start();
        await CreateProduct();
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Nhóm tùy chọn" }).ClickAsync();
        await Group(Groups[0], false, ("Size M", "0"), ("Size L", "10000"));
        await Group(Groups[1], false, ("100% đá", "0"), ("Không đá", "0"));
        await Group(Groups[2], false, ("100% đường", "0"), ("50% đường", "0"));
        await Group(Groups[3], true, ("Trân châu", "5000"), ("Pudding", "7000"), ("Thạch", "3000"));
        await Button("Sửa món " + Product).ClickAsync();
        foreach (var name in Groups)
        {
            await Page.GetByLabel("Chọn nhóm tùy chọn để gán", new() { Exact = true }).ClickAsync();
            await Page.Locator("#product-option-group-list [data-slot='combobox-item']").Filter(new() { HasText = name }).ClickAsync();
            await Button(Dialog("menu-product-editor"), "Gán nhóm").ClickAsync();
            await Page.GetByRole(AriaRole.Switch, new() { Name = "Bắt buộc " + name, Exact = true }).SetCheckedAsync(name != Groups[3]);
        }
        await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
    }

    private async Task Group(string name, bool multiple, params (string Label, string Price)[] values)
    {
        await Page.Locator("button[data-target='menu-option-group-editor']").First.ClickAsync();
        var editor = Dialog("menu-option-group-editor");
        await Page.Locator("#option-group-label").FillAsync(name);
        if (multiple)
        {
            await Page.Locator("#option-mode-multiple").CheckAsync();
            await Page.Locator("#option-group-min").FillAsync("0");
            await Page.Locator("#option-group-max").FillAsync("2");
        }
        for (var i = 0; i < values.Length; i++)
        {
            if (i > 0) await Button(editor, "Giá trị").ClickAsync();
            await editor.Locator("input[id^='option-value-label-']").Nth(i).FillAsync(values[i].Label);
            await editor.Locator("input[id^='option-value-price-']").Nth(i).FillAsync(values[i].Price);
        }
        // Fill the controlled name last: adding rows and changing selection mode rerender the
        // editor, and under a loaded WebView those transitions can otherwise race the input event.
        await Page.Locator("#option-group-label").FillAsync(name);
        await Expect(Page.Locator("#option-group-label")).ToHaveValueAsync(name);
        await Button(editor, "Lưu nhóm").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
    }

    private async Task OpenProduct() => await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product }).ClickAsync();
    private static ILocator Choice(ILocator scope, string value) => scope.GetByRole(AriaRole.Button).Filter(new() { HasText = value });
    private async Task SelectRecipe(string size, string ice, string sugar, bool toppings)
    {
        foreach (var choice in new[] { size, ice, sugar }) await Choice(Config, choice).ClickAsync();
        if (toppings)
        {
            await Choice(Config, "Trân châu").ClickAsync();
            await Choice(Config, "Pudding").ClickAsync();
        }
    }

    [TestCase("Size M", "100% đá", "100% đường", false, "54.000 ₫")]
    [TestCase("Size L", "Không đá", "50% đường", true, "77.760 ₫")]
    [TestCase("Size L", "100% đá", "50% đường", false, "64.800 ₫")]
    [TestCase("Size M", "Không đá", "100% đường", true, "66.960 ₫")]
    public async Task Recipe_options_persist_charge_correctly_and_appear_on_paid_receipt(string size, string ice, string sugar, bool toppings, string total)
    {
        await ArrangeMilkTea();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await OpenProduct();
        await Expect(Button(Config, "Thêm vào giỏ")).ToBeDisabledAsync();
        await SelectRecipe(size, ice, sugar, toppings);
        await Button(Config, "Thêm vào giỏ").ClickAsync();
        await Expect(Config).ToBeHiddenAsync();
        await Expect(Cart.GetByText(total, new() { Exact = true })).ToBeVisibleAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var code = await PayCash();
        await Navigate("/history");
        await Page.Locator($"button[data-target='history-{code}']").ClickAsync();
        var receipt = Dialog("history-" + code);
        foreach (var choice in new[] { size, ice, sugar }) await Expect(receipt).ToContainTextAsync(choice);
        if (toppings) { await Expect(receipt).ToContainTextAsync("Trân châu"); await Expect(receipt).ToContainTextAsync("Pudding"); }
        await Expect(receipt).ToContainTextAsync(total);
    }

    [Test]
    public async Task Option_selection_order_merges_but_different_sugar_keeps_lines_separate()
    {
        await ArrangeMilkTea();
        await Navigate("/");
        await OpenProduct();
        await SelectRecipe("Size L", "Không đá", "50% đường", true);
        await Button(Config, "Thêm vào giỏ").ClickAsync();
        await Expect(Config).ToBeHiddenAsync();
        await OpenProduct();
        foreach (var value in new[] { "Pudding", "50% đường", "Trân châu", "Không đá", "Size L" }) await Choice(Config, value).ClickAsync();
        await Button(Config, "Thêm vào giỏ").ClickAsync();
        await Expect(Config).ToBeHiddenAsync();
        await Expect(Cart.Locator("[data-slot='item']")).ToHaveCountAsync(1);
        await Expect(Cart).ToContainTextAsync("144.000 ₫");
        await OpenProduct();
        await SelectRecipe("Size L", "Không đá", "100% đường", true);
        await Button(Config, "Thêm vào giỏ").ClickAsync();
        await Expect(Config).ToBeHiddenAsync();
        await Expect(Cart.Locator("[data-slot='item']")).ToHaveCountAsync(2);
        await Expect(Cart).ToContainTextAsync("233.280 ₫");
    }

    [Test]
    public async Task Single_choice_replaces_previous_and_toppings_cap_at_two_then_deselect()
    {
        await ArrangeMilkTea();
        await Navigate("/");
        await OpenProduct();
        await SelectRecipe("Size M", "100% đá", "100% đường", true);
        await Choice(Config, "Size L").ClickAsync();
        await Expect(Choice(Config, "Size M")).ToHaveAttributeAsync("aria-pressed", "false");
        await Expect(Choice(Config, "Size L")).ToHaveAttributeAsync("aria-pressed", "true");
        await Choice(Config, "Thạch").ClickAsync();
        var toppingCard = Config.Locator("[data-slot='card']").Filter(new() { HasText = "Topping E2E" });
        await Expect(toppingCard.Locator("button[aria-pressed='true']")).ToHaveCountAsync(2);
        await Expect(Choice(Config, "Thạch")).ToHaveAttributeAsync("aria-pressed", "true");
        foreach (var topping in new[] { "Trân châu", "Pudding", "Thạch" })
        {
            var choice = Choice(Config, topping);
            if (await choice.GetAttributeAsync("aria-pressed") == "true")
                await choice.ClickAsync();
        }
        await Expect(toppingCard.Locator("button[aria-pressed='true']")).ToHaveCountAsync(0);
        await Expect(Button(Config, "Thêm vào giỏ")).ToBeEnabledAsync();
        await Button(Config, "Hủy").ClickAsync();
        await Expect(Cart.Locator("[data-slot='item']")).ToHaveCountAsync(0);
    }

    [TestCase(true, true, "59.400 ₫")][TestCase(true, false, "54.000 ₫")]
    [TestCase(false, true, "48.600 ₫")][TestCase(false, false, "43.200 ₫")]
    public async Task Combo_slots_keep_independent_options_and_respect_surcharge_flags(bool optionCharges, bool productCharges, string total)
    {
        await ArrangeMilkTea();
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Combo" }).ClickAsync();
        await Page.Locator("button[data-target='menu-combo-editor']").First.ClickAsync();
        var editor = Dialog("menu-combo-editor");
        await Page.Locator("#combo-name").FillAsync("Combo trà sữa đôi E2E");
        await Page.Locator("#combo-price").FillAsync("40000");
        await editor.Locator("input[id^='combo-slot-label-']").FillAsync("Trà sữa");
        await editor.Locator("input[id^='combo-slot-quantity-']").FillAsync("2");
        await editor.Locator("input[id^='combo-slot-surcharge-']").FillAsync("2500");
        foreach (var (label, enabled) in new[] { ("Option", true), ("Phụ thu món", productCharges), ("Phụ thu option", optionCharges) })
            await editor.Locator("[data-purpose='switch-field']").Filter(new() { Has = Page.GetByText(label, new() { Exact = true }) }).GetByRole(AriaRole.Switch).SetCheckedAsync(enabled);
        await editor.Locator("[data-slot='combobox-trigger']").Nth(1).ClickAsync();
        await Page.Locator("[id^='combo-product-list-'] [data-slot='combobox-item']").Filter(new() { HasText = Product }).ClickAsync();
        await Page.Locator("#combo-name").ClickAsync();
        await Button(editor, "Lưu combo").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Navigate("/");
        await Page.Locator("button[data-target='combo-configurator']").Filter(new() { HasText = "Combo trà sữa đôi E2E" }).ClickAsync();
        var config = Dialog("combo-configurator");
        var products = config.Locator("button[data-product-id]");
        await Expect(products).ToHaveCountAsync(2);
        var keys = await products.EvaluateAllAsync<string[]>("es => es.map(e => e.dataset.comboSlot)");
        for (var i = 0; i < 2; i++)
        {
            await products.Nth(i).ClickAsync();
            await Expect(Button(config, "Thêm combo")).ToBeDisabledAsync();
            var options = config.Locator($"button[data-option-value-id][data-combo-slot='{keys[i]}']");
            foreach (var value in new[] { i == 0 ? "Size L" : "Size M", i == 0 ? "Không đá" : "100% đá", i == 0 ? "50% đường" : "100% đường" })
                await options.Filter(new() { HasText = value }).ClickAsync();
        }
        // Base 40000 + optional 2*2500 product fee + optional 10000 size upgrade.
        await Button(config, "Thêm combo").ClickAsync();
        await Expect(config).ToBeHiddenAsync();
        await Expect(Cart).ToContainTextAsync(total);
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var code = await PayCash();
        await Navigate("/history");
        await Page.Locator($"button[data-target='history-{code}']").ClickAsync();
        foreach (var value in new[] { "Size L", "Size M", "Không đá", "100% đá", "50% đường", "100% đường", total })
            await Expect(Dialog("history-" + code)).ToContainTextAsync(value);
    }
}
