using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable, Category("WebView")]
public sealed class WebViewInteractionTests
{
    [Test, Category("Accessibility")]
    public async Task Product_dialog_traps_keyboard_focus_ignores_implicit_dismissal_and_restores_trigger()
    {
        await using var app = await WebViewApp.StartAsync("open-shift", "/menu-management");
        var page = app.Page;
        try
        {
            var trigger = page.Locator("button[data-target='menu-product-editor']").First;
            await trigger.FocusAsync();
            await page.Keyboard.PressAsync("Enter");
            var dialog = page.Locator("dialog#menu-product-editor");
            await Expect(dialog).ToBeVisibleAsync();
            await Expect(dialog).ToHaveAttributeAsync("data-dismissable", "false");
            Assert.That(await dialog.EvaluateAsync<bool>("e => e.matches(':modal') || e.getAttribute('aria-modal') === 'true'"), Is.True);

            await page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeVisibleAsync();
            var contentBox = await dialog.Locator("[data-slot='dialog-content']").BoundingBoxAsync();
            Assert.That(contentBox, Is.Not.Null);
            await page.Mouse.ClickAsync(Math.Max(2, contentBox!.X - 12), contentBox.Y + contentBox.Height / 2);
            await Expect(dialog).ToBeVisibleAsync();

            for (var i = 0; i < 30; i++)
            {
                await page.Keyboard.PressAsync(i < 15 ? "Tab" : "Shift+Tab");
                Assert.That(await dialog.EvaluateAsync<bool>("e => e.contains(document.activeElement)"), Is.True,
                    $"Focus escaped product editor at keyboard step {i}.");
            }
            await page.Locator("dialog#menu-product-editor [data-slot='dialog-close']").First.ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(trigger).ToBeFocusedAsync();
        }
        finally { await app.CaptureAsync("dialog-keyboard"); }
    }

    [Test, Category("Functional")]
    public async Task Menu_combined_filters_clear_to_defaults_and_restore_first_page()
    {
        await using var app = await WebViewApp.StartAsync("open-shift", "/menu-management");
        var page = app.Page;
        try
        {
            await page.GetByRole(AriaRole.Combobox, new() { Name = "Lọc theo trạng thái", Exact = true }).SelectOptionAsync("archived");
            await page.GetByRole(AriaRole.Textbox, new() { Name = "Tìm món", Exact = true }).FillAsync("không tồn tại");
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Xóa bộ lọc", Exact = true })).ToBeVisibleAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Xóa bộ lọc", Exact = true }).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Textbox, new() { Name = "Tìm món", Exact = true })).ToHaveValueAsync("");
            await Expect(page.GetByRole(AriaRole.Combobox, new() { Name = "Lọc theo trạng thái", Exact = true })).ToHaveValueAsync("all");
            await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Trước", Exact = true })).ToBeDisabledAsync();
            await Expect(page.Locator("button[aria-label^='Sửa món']").First).ToBeVisibleAsync();
        }
        finally { await app.CaptureAsync("menu-filter-clear"); }
    }

    [Test, Category("Functional")]
    public async Task Wrong_password_stays_on_login_and_can_be_corrected()
    {
        await using var app = await WebViewApp.StartAsync("anonymous", "/login");
        var page = app.Page;
        try
        {
            await page.Locator("#username").FillAsync("admin-e2e");
            await page.Locator("#password").FillAsync("incorrect-password");
            await page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập", Exact = true }).ClickAsync();
            await Expect(page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync();
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login$"));
            await page.Locator("#password").FillAsync("E2e-secure-123!");
            await page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập", Exact = true }).ClickAsync();
            await Expect(page.Locator("#opening-cash")).ToBeVisibleAsync();
        }
        finally { await app.CaptureAsync("login-recovery"); }
    }
}
