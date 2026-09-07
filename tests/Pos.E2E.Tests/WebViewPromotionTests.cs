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
