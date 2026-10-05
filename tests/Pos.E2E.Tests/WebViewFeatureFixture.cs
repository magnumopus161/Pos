using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[NonParallelizable, Category("WebView"), Category("Functional")]
public abstract class WebViewFeatureFixture
{
    protected WebViewApp App = null!;
    protected IPage Page => App.Page;
    protected const string Product = "Trà ô long E2E";
    protected const string Password = "E2e-secure-123!";
    protected Task Start(string? mode = "open-shift", string route = "/menu-management") => StartOwned(mode, route, null);
    protected Task StartWithEnvironment(string route, IReadOnlyDictionary<string, string> environment, string? mode = "open-shift") => StartOwned(mode, route, environment);
    private async Task StartOwned(string? mode, string route, IReadOnlyDictionary<string, string>? environment) => App = await WebViewApp.StartAsync(mode, route, childEnvironment: environment);
    protected ILocator Button(string name) => Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
    protected ILocator Dialog(string id) => Page.Locator("dialog#" + id);
    protected static ILocator Button(ILocator scope, string name) => scope.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
    protected async Task Navigate(string route) => await Page.EvaluateAsync("route => Blazor.navigateTo(route)", route);
    protected async Task AwaitSalesAsync()
    {
        // Native diagnostics showed route admission/render finishing after the old 5s assertion.
        // Wait for the actual destination, not network idle or a fixed sleep, and never retry a payment.
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"^https://0\.0\.0\.1/$"), new() { Timeout = 30_000 });
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Bán hàng", Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }
    protected async Task AssertNoOrdersAsync()
    {
        // The list loads asynchronously; the empty state is still the assertion (an existing order never produces it).
        await Navigate("/orders");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đơn hàng", Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await Expect(Page.GetByText("Chưa có đơn hàng", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
    }
    protected async Task NavigateToHistoryAsync()
    {
        await Navigate("/history");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"/history$"), new() { Timeout = 30_000 });
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Lịch sử giao dịch", Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
    }
    protected async Task ChooseCombobox(string id, string label)
    {
        await Page.Locator("#" + id).ClickAsync();
        await Page.Locator($"#{id}-list [data-slot='combobox-item']").Filter(new() { HasText = label }).ClickAsync();
    }
    protected async Task ChooseCombobox(string id, int index)
    {
        await Page.Locator("#" + id).ClickAsync();
        await Page.Locator($"#{id}-list [data-slot='combobox-item']").Nth(index).ClickAsync();
    }
    protected async Task PickDate(string id, DateOnly date)
    {
        await Page.Locator("#" + id).ClickAsync();
        var panel = Page.Locator("#" + id + "-panel");
        var calendar = panel.Locator("[data-slot='calendar']");
        for (var guard = 0; guard < 120; guard++)
        {
            var shown = DateOnly.ParseExact((await calendar.GetAttributeAsync("data-month"))! + "-01", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            var target = new DateOnly(date.Year, date.Month, 1);
            if (shown == target) break;
            var next = shown.AddMonths(shown < target ? 1 : -1);
            await panel.GetByRole(AriaRole.Button, new() { Name = shown < target ? "Tháng sau" : "Tháng trước", Exact = true }).ClickAsync();
            await Expect(calendar).ToHaveAttributeAsync("data-month", next.ToString("yyyy-MM"));
        }
        // Calendar rerenders (and may close its popover) immediately after day selection.
        // Activating the radio avoids Playwright retrying a detached label; each caller
        // verifies the bound date or its downstream result after this helper returns.
        var day = panel.Locator($"input[value='{date:yyyy-MM-dd}']");
        if (await day.CountAsync() == 0)
        {
            var shown = await calendar.GetAttributeAsync("data-month");
            var values = await panel.Locator("[data-slot='calendar'] input[type='radio']")
                .EvaluateAllAsync<string[]>("nodes => nodes.map(node => node.value)");
            Assert.Fail($"Calendar {id}: requested {date:yyyy-MM-dd}, shown {shown}, days {string.Join(",", values.Take(5))}…{string.Join(",", values.TakeLast(5))}");
        }
        await day.EvaluateAsync("input => input.click()");
    }
    protected async Task Login(string username = "admin-e2e", string password = Password)
    {
        await Page.Locator("#username").FillAsync(username);
        await Page.Locator("#password").FillAsync(password);
        await Button("Đăng nhập").ClickAsync();
        await Page.WaitForFunctionAsync("""
            () => !!document.querySelector('[role="alert"]') ||
                  (!document.querySelector('#password') &&
                   (!!document.querySelector('#opening-cash') || !!document.querySelector('main h1') ||
                    !!document.querySelector('[placeholder="Tìm kiếm sản phẩm..."]')))
            """, null, new() { Timeout = 30_000 });
    }
    protected async Task OpenShift()
    {
        var sales = Page.GetByPlaceholder("Tìm kiếm sản phẩm...");
        if (await sales.IsVisibleAsync()) return; // US-18 resumes the persisted open shift after login.
        var morning = Page.GetByRole(AriaRole.Radio).Filter(new() { HasText = "Ca sáng" });
        await Expect(morning).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await morning.ClickAsync();
        await Page.Locator("#opening-cash").FillAsync("0");
        await Button("Bắt đầu ca").ClickAsync();
        await Expect(sales).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }
    protected async Task CreateProduct(string name = Product, string price = "50000")
    {
        var categoryButton = Button("Danh mục");
        if (!await categoryButton.IsVisibleAsync())
        {
            await Page.Locator("[data-purpose='catalog-collapsible-card']")
                .Filter(new() { HasText = "Danh mục món" })
                .Locator("[data-slot='collapsible-trigger']")
                .ClickAsync();
        }
        await categoryButton.ClickAsync();
        await Page.Locator("#category-name").FillAsync("Trà E2E");
        await Button("Lưu danh mục").ClickAsync();
        await Expect(Page.Locator("#category-name")).ToBeHiddenAsync();
        await Page.Locator("button[data-target='menu-product-editor']:visible").First.ClickAsync();
        await Page.Locator("#product-name").FillAsync(name);
        await Page.Locator("#product-price").FillAsync(price);
        await Page.GetByLabel("Chọn danh mục món", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-category-list [data-slot='combobox-item']").Filter(new() { HasText = "Trà E2E" }).ClickAsync();
        await Button(Dialog("menu-product-editor"), "Thêm món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
        await Expect(Button("Sửa món " + name)).ToBeVisibleAsync();
    }
    protected async Task AddToCart(string note = "", string product = Product)
    {
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = product }).ClickAsync();
        await Page.Locator("#config-note").FillAsync(note);
        await Button(Dialog("product-configurator"), "Thêm vào giỏ").ClickAsync();
        await Expect(Dialog("product-configurator")).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart", Exact = true }))
            .ToContainTextAsync(product);
    }
    protected async Task ArrangeCheckout()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-", new() { Timeout = 15_000 });
    }
    protected async Task<string> PayCash()
    {
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-", new() { Timeout = 15_000 });
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("100.000 ₫").ClickAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        return code;
    }
    [TearDown]
    public async Task Cleanup()
    {
        if (App is null) return;
        try
        {
            if (TestContext.CurrentContext.Result.Outcome.Status == NUnit.Framework.Interfaces.TestStatus.Passed)
            {
                await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
            }
            else
            {
                try
                {
                    TestContext.Out.WriteLine("Final URL: " + Page.Url);
                    TestContext.Out.WriteLine("Checkout stage: " + await Page.Locator("[data-checkout-stage]").EvaluateAllAsync<string>("els => els.map(e => e.dataset.checkoutStage).join(',')"));
                    TestContext.Out.WriteLine("Final main: " + await Page.Locator("main").First.AriaSnapshotAsync());
                    await App.CaptureAsync("result");
                }
                catch (Exception ex) { TestContext.Progress.WriteLine("Capture unavailable: " + ex.Message); }
            }
        }
        finally { await App.DisposeAsync(); App = null!; }
    }
}
