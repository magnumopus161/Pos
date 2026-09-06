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
    protected Task Start(string? mode = "open-shift", string route = "/menu-management") => StartOwned(mode, route);
    private async Task StartOwned(string? mode, string route) => App = await WebViewApp.StartAsync(mode, route);
    protected ILocator Button(string name) => Page.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
    protected ILocator Dialog(string id) => Page.Locator("dialog#" + id);
    protected static ILocator Button(ILocator scope, string name) => scope.GetByRole(AriaRole.Button, new() { Name = name, Exact = true });
    protected async Task Navigate(string route) => await Page.EvaluateAsync("route => Blazor.navigateTo(route)", route);
    protected async Task Login(string username = "admin-e2e", string password = Password)
    {
        await Page.Locator("#username").FillAsync(username);
        await Page.Locator("#password").FillAsync(password);
        await Button("Đăng nhập").ClickAsync();
        await Page.WaitForFunctionAsync("""
            () => !document.querySelector('#password') || !!document.querySelector('[role="alert"]')
            """, null, new() { Timeout = 5_000 });
    }
    protected async Task OpenShift()
    {
        await Page.GetByRole(AriaRole.Radio).Filter(new() { HasText = "Ca sáng" }).ClickAsync();
        await Page.Locator("#opening-cash").FillAsync("0");
        await Button("Bắt đầu ca").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }
    protected async Task CreateProduct(string name = Product, string price = "50000")
    {
        await Page.GetByText("Danh mục món", new() { Exact = true }).ClickAsync();
        await Button("Danh mục").ClickAsync();
        await Page.Locator("#category-name").FillAsync("Trà E2E");
        await Button("Lưu danh mục").ClickAsync();
        await Expect(Page.Locator("#category-name")).ToBeHiddenAsync();
        await Page.Locator("button[data-target='menu-product-editor']").First.ClickAsync();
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
    }
    protected async Task ArrangeCheckout()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
    }
    protected async Task<string> PayCash()
    {
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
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
                try { await App.CaptureAsync("result"); }
                catch (Exception ex) { TestContext.Progress.WriteLine("Capture unavailable: " + ex.Message); }
            }
        }
        finally { await App.DisposeAsync(); App = null!; }
    }
}
