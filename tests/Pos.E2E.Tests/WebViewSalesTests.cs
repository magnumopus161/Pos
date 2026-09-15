using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable, Category("WebView"), Category("Functional")]
public sealed class WebViewSalesTests
{
    private const string ProductName = "Trà sữa ô long E2E";

    private static async Task CreateProductAsync(IPage page)
    {
        var categoryButton = page.GetByRole(AriaRole.Button, new() { Name = "Danh mục", Exact = true });
        if (!await categoryButton.IsVisibleAsync())
        {
            await page.Locator("[data-purpose='catalog-collapsible-card']")
                .Filter(new() { HasText = "Danh mục món" })
                .Locator("[data-slot='collapsible-trigger']")
                .ClickAsync();
        }
        await categoryButton.ClickAsync();
        await page.Locator("#category-name").FillAsync("Trà E2E");
        await page.GetByRole(AriaRole.Button, new() { Name = "Lưu danh mục", Exact = true }).ClickAsync();
        await page.Keyboard.PressAsync("Escape");
        await page.Locator("button[data-target='menu-product-editor']").First.ClickAsync();
        await page.Locator("#product-name").FillAsync(ProductName);
        await page.Locator("#product-price").FillAsync("50000");
        await page.GetByLabel("Chọn danh mục món", new() { Exact = true }).ClickAsync();
        await page.Locator("#product-category-list [data-slot='combobox-item']").Filter(new() { HasText = "Trà E2E" }).ClickAsync();
        await page.Locator("dialog#menu-product-editor").GetByRole(AriaRole.Button, new() { Name = "Thêm món", Exact = true }).ClickAsync();
        await Expect(page.Locator("dialog#menu-product-editor")).ToBeHiddenAsync();
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Sửa món " + ProductName, Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Catalog_create_edit_search_and_archive_product()
    {
        await using var app = await WebViewApp.StartAsync("open-shift", "/menu-management");
        var page = app.Page;
        try
        {
            await CreateProductAsync(page);
            await page.GetByRole(AriaRole.Button, new() { Name = "Sửa món " + ProductName, Exact = true }).ClickAsync();
            await page.Locator("#product-name").FillAsync(ProductName + " size L");
            await page.Locator("dialog#menu-product-editor").GetByRole(AriaRole.Button, new() { Name = "Lưu món", Exact = true }).ClickAsync();
            await Expect(page.Locator("dialog#menu-product-editor")).ToBeHiddenAsync();
            var search = page.GetByPlaceholder("Tìm tên món hoặc danh mục...");
            await search.FillAsync("không tồn tại e2e");
            await Expect(page.GetByText("Không tìm thấy món", new() { Exact = false })).ToBeVisibleAsync();
            await search.FillAsync("size L");
            var archive = page.GetByRole(AriaRole.Button, new() { Name = "Lưu trữ món " + ProductName + " size L", Exact = true });
            await Expect(archive).ToBeVisibleAsync();
            await archive.ClickAsync();
            await Expect(archive).ToBeHiddenAsync();
        }
        finally { await app.CaptureAsync("catalog-flow"); }
    }

    [Test]
    public async Task Cash_checkout_rejects_underpayment_and_records_order_in_history()
    {
        await using var app = await WebViewApp.StartAsync("open-shift", "/menu-management");
        var page = app.Page;
        try
        {
            await ObserveAsync("US33-01: tạo món UAT trong quản lý món");
            await CreateProductAsync(page);
            await ObserveAsync("Chuyển sang Bán hàng, tìm món và thêm vào giỏ");
            await page.GetByRole(AriaRole.Link, new() { Name = "Bán hàng", Exact = true }).ClickAsync();
            await page.GetByPlaceholder("Tìm kiếm sản phẩm...").FillAsync(ProductName);
            await page.GetByRole(AriaRole.Button).Filter(new() { HasText = ProductName }).ClickAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Thêm vào giỏ", Exact = false }).ClickAsync();
            await ObserveAsync("Giỏ có món, bấm Hoàn tất để vào checkout");
            await page.GetByRole(AriaRole.Button, new() { Name = "Hoàn tất", Exact = false }).ClickAsync();
            var confirm = page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = false });
            await Expect(confirm).ToBeDisabledAsync();
            await Expect(page.Locator("header p")).ToContainTextAsync("ORD-");
            var orderCode = (await page.Locator("header p").InnerTextAsync()).Trim();
            Assert.That(orderCode, Does.StartWith("ORD-"));
            await ObserveAsync("Checkout đã có mã đơn " + orderCode + "; chọn tiền khách đưa 100.000 ₫");
            await page.GetByRole(AriaRole.Button, new() { Name = "100.000 ₫", Exact = true }).ClickAsync();
            await Expect(confirm).ToBeEnabledAsync();
            await ObserveAsync("Xác nhận thanh toán tiền mặt");
            await confirm.ClickAsync();
            await Expect(page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
            await ObserveAsync("Mở Lịch sử để kiểm đơn paid đã lưu");
            await page.GetByRole(AriaRole.Link, new() { Name = "Lịch sử", Exact = true }).ClickAsync();
            var savedOrder = page.GetByRole(AriaRole.Row).Filter(new() { HasText = orderCode });
            await Expect(savedOrder).ToHaveCountAsync(1);
            await Expect(savedOrder).ToContainTextAsync("Đã thanh toán");
            await Expect(savedOrder).ToContainTextAsync(ProductName);
            await Expect(savedOrder).ToContainTextAsync("54.000 ₫"); // 50,000 + default 8% VAT.
            await Expect(page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
        }
        finally { await app.CaptureAsync("cash-checkout"); }
    }

    private static async Task ObserveAsync(string message)
    {
        TestContext.Progress.WriteLine("[observe] " + message);
        if (int.TryParse(Environment.GetEnvironmentVariable("POS_E2E_STEP_DELAY_MS"), out var delay) && delay > 0)
            await Task.Delay(delay);
    }
}
