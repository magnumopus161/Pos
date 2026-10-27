using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

// Acceptance tests for the compact cart footer. Intentionally fail on the old full-width
// stack and unconditional label/table actions. Uses only the designated native-app harness.
[TestFixture]
public sealed class WebViewCartActionVisibilityTests : WebViewFeatureFixture
{
    private ILocator Cart => Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true });
    private ILocator Footer => Cart.Locator("[data-slot='card-footer']");
    private ILocator Member => Footer.Locator("button[data-target='customer-lookup']");
    private ILocator Discount => Footer.Locator("button[data-target='discounts-promotions']");
    private ILocator Transfer => Footer.Locator("button[data-target='transfer-table']");
    private ILocator Labels => Footer.GetByRole(AriaRole.Button).Filter(new() { HasText = "In tem ly" });
    private ILocator Kitchen => Footer.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" });

    [TestCase(1280, true)]
    [TestCase(390, true)]
    [TestCase(320, true)]
    [TestCase(1280, false)]
    [TestCase(390, false)]
    [TestCase(320, false)]
    public async Task Optional_actions_are_absent_when_off_and_compact_for_empty_populated_and_cleared_cart(int width, bool enabled)
    {
        await Start();
        await CreateProduct();
        await ConfigureActions(enabled);
        await Navigate("/");
        await AwaitSalesAsync();
        await Page.SetViewportSizeAsync(width, 900);

        await AssertActions(enabled, empty: true);
        await AddToCart();
        await AssertActions(enabled, empty: false);
        await AssertCompactGrid();
        await App.CaptureAsync($"cart-footer-{width}-{enabled}-populated");
        Directory.CreateDirectory(App.ArtifactDirectory);
        var footerImage = Path.Combine(App.ArtifactDirectory, $"cart-footer-{width}-{enabled}-detail.png");
        await Footer.ScreenshotAsync(new() { Path = footerImage });
        TestContext.AddTestAttachment(footerImage);

        // Hidden means absent from the DOM, not an inaccessible or disabled placeholder.
        await Expect(Cart.GetByRole(AriaRole.Button, new() { Name = "In tem " + Product, Exact = true })).ToHaveCountAsync(enabled ? 1 : 0);
        await Expect(Cart.GetByRole(AriaRole.Button, new() { Name = "In lại tem " + Product, Exact = true })).ToHaveCountAsync(enabled ? 1 : 0);
        await Button("Xóa toàn bộ giỏ hàng").ClickAsync();
        await AssertActions(enabled, empty: true);
        await AssertCompactGrid();
        await App.CaptureAsync($"cart-footer-{width}-{enabled}-empty");
    }

    [Test]
    public async Task Disabled_actions_survive_restart_and_can_be_reenabled_without_losing_core_sales_actions()
    {
        await Start();
        await CreateProduct();
        await ConfigureActions(false);
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/");
        await AwaitSalesAsync();
        await AssertActions(false, empty: true);

        await ConfigureActions(true);
        await Navigate("/");
        await AwaitSalesAsync();
        await AssertActions(true, empty: true);
        await AddToCart();
        await AssertActions(true, empty: false);
        // Verify the compact trigger still opens the existing real dialog.
        await Discount.ClickAsync();
        await Expect(Dialog("discounts-promotions")).ToBeVisibleAsync();
        await Button(Dialog("discounts-promotions"), "Đóng").ClickAsync();
        await Expect(Dialog("discounts-promotions")).ToBeHiddenAsync();
    }

    private async Task ConfigureActions(bool enabled)
    {
        await Navigate("/settings");
        await SetSwitch("Bật khách hàng", enabled);
        await SetSwitch("Bật quản lý bàn", enabled);
        await Button("Lưu tính năng").EvaluateAsync("button => button.click()");
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.").Last).ToBeVisibleAsync();
        await SetSwitch("Bật in tem ly", enabled);
        await Page.Locator("#label-transport").SelectOptionAsync("FilePreview");
        await Button("Lưu máy in & HĐĐT").EvaluateAsync("button => button.click()");
        await Expect(Page.GetByText("Đã lưu cấu hình in tem ly.").Last).ToBeVisibleAsync();
    }

    private async Task SetSwitch(string name, bool enabled)
    {
        var toggle = Page.GetByRole(AriaRole.Switch, new() { Name = name, Exact = true });
        await Expect(toggle).ToBeAttachedAsync(new() { Timeout = 30_000 });
        // Match existing WebViewSettingsTests: deeply nested native WebView scroll regions
        // can prevent pointer stabilization; this dispatches the real switch binding.
        if (await toggle.IsCheckedAsync() != enabled)
            await toggle.EvaluateAsync("input => input.click()");
        if (enabled) await Expect(toggle).ToBeCheckedAsync();
        else await Expect(toggle).Not.ToBeCheckedAsync();
    }

    private async Task AssertActions(bool enabled, bool empty)
    {
        await Expect(Footer).ToBeVisibleAsync();
        await Expect(Member).ToHaveCountAsync(enabled ? 1 : 0);
        await Expect(Transfer).ToHaveCountAsync(0); // This setup never attaches a table; avoid a placeholder.
        await Expect(Labels).ToHaveCountAsync(enabled ? 1 : 0);
        // Kitchen has a licence gate, not a FeatureToggleSettings switch. The standard
        // administrator bootstrap has this module; disabling dining must not hide kitchen.
        await Expect(Kitchen).ToBeVisibleAsync();
        await Expect(Discount).ToBeVisibleAsync();
        await Expect(Footer.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" })).ToBeEnabledAsync();
        await Expect(Button("Hoàn tất")).ToBeVisibleAsync();
        if (empty)
        {
            await Expect(Discount).ToBeDisabledAsync();
            await Expect(Kitchen).ToBeDisabledAsync();
            await Expect(Button("Hoàn tất")).ToBeDisabledAsync();
            if (enabled) await Expect(Labels).ToBeDisabledAsync();
        }
        else
        {
            await Expect(Discount).ToBeEnabledAsync();
            await Expect(Kitchen).ToBeEnabledAsync();
            await Expect(Button("Hoàn tất")).ToBeEnabledAsync();
            if (enabled) await Expect(Labels).ToBeEnabledAsync();
        }
        if (enabled)
        {
            await Expect(Member).ToBeEnabledAsync();
        }
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }

    private async Task AssertCompactGrid()
    {
        // Read computed geometry in the real app, not Tailwind class strings. No new
        // production test hooks required. Disabled (empty-cart) controls still occupy cells.
        var failures = await Footer.EvaluateAsync<string[]>("""
            footer => {
                const errors = [];
                const buttons = [...footer.querySelectorAll('button')]
                    .filter(b => b.getBoundingClientRect().width > 0);
                const discount = footer.querySelector('button[data-target="discounts-promotions"]');
                let grid = discount?.parentElement;
                while (grid && grid !== footer && getComputedStyle(grid).display !== 'grid') grid = grid.parentElement;
                if (!grid || grid === footer) return ['Cart secondary actions must share a compact CSS grid.'];
                const cells = buttons.filter(b => grid.contains(b));
                if (cells.length < 2) errors.push('Expected at least two secondary actions in the grid.');
                const rects = cells.map(b => b.getBoundingClientRect());
                if (!rects.some((r, i) => rects.some((s, j) => i !== j && Math.abs(r.top - s.top) <= 2 && Math.abs(r.left - s.left) > 2)))
                    errors.push('Secondary actions remain a single full-width stack.');
                const bounds = footer.getBoundingClientRect();
                for (const b of cells) {
                    const r = b.getBoundingClientRect();
                    if (r.height > 48) errors.push(`Oversized action: ${b.textContent.trim()} (${r.height}px)`);
                    if (r.left < bounds.left - 1 || r.right > bounds.right + 1)
                        errors.push(`Action escapes footer: ${b.textContent.trim()}`);
                    if (b.scrollWidth > b.clientWidth + 1) errors.push(`Action content clips: ${b.textContent.trim()}`);
                }
                if (document.scrollingElement.scrollWidth > innerWidth + 1) errors.push('Document overflows horizontally.');
                return errors;
            }
            """);
        Assert.That(failures, Is.Empty, string.Join(Environment.NewLine, failures));
    }
}
