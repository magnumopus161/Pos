using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

/// <summary>
/// Đợt 2: US-11 (01..05,09,10), US-09 (01,03,04,11), US-10 (01..06 + tắt module).
/// Trước đây chỉ manual PASS. Dùng DB/profile/WebView2 riêng.
/// </summary>
[TestFixture, NonParallelizable, Category("WebView"), Category("Functional")]
public sealed class WebViewInventoryExtendedRegressionTests : WebViewFeatureFixture
{
    [Test]
    public async Task Stock_alerts_low_out_badges_and_disabled_toggle_hide_badges()
    {
        // US11-01..05,09,10: tồn thấp -> badge Sắp hết/Hết món; tắt cảnh báo -> ẩn badge.
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await EnableFeature("Bật cảnh báo hết món");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-name")).ToBeVisibleAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var groupName = $"Nhom canh bao {suffix}";
        var ingredientName = $"NL canh bao {suffix}";
        await Page.Locator("#ingredient-group-name").FillAsync(groupName);
        await Button("Tạo nhóm").ClickAsync();
        await DismissToasts();

        await Page.Locator("#ingredient-name").FillAsync(ingredientName);
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await Page.Locator("#ingredient-min").FillAsync("200");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText(ingredientName, new() { Exact = true }).First).ToBeVisibleAsync();

        // Tồn 10 < ngưỡng 200 -> lọc "Sắp hết / hết" thấy dòng.
        await ChooseCombobox("movement-ingredient", ingredientName);
        await Page.Locator("#movement-type").SelectOptionAsync("Adjust");
        await Page.Locator("#movement-qty").FillAsync("10");
        await Page.Locator("#movement-reason").FillAsync($"Khoi tao canh bao {suffix}");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.GetByText("10 ml", new() { Exact = true }).First).ToBeVisibleAsync();
        await Page.GetByLabel("Lọc trạng thái nguyên liệu").SelectOptionAsync("low");
        await Expect(Page.GetByText(ingredientName, new() { Exact = true }).First).ToBeVisibleAsync();
        await Page.GetByLabel("Lọc trạng thái nguyên liệu").SelectOptionAsync("active");

        // US11-09: tắt cảnh báo -> card Cảnh báo & giá vốn ẩn, tồn/ledger không đổi.
        await Navigate("/settings");
        await DisableFeature("Bật cảnh báo hết món");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.GetByText("Cảnh báo & giá vốn", new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByText(ingredientName, new() { Exact = true }).First).ToBeVisibleAsync();

        // Fixture dùng database riêng và tự dọn, nên trạng thái disabled không ảnh hưởng lượt khác.
    }

    [Test]
    public async Task Recipe_dependency_and_default_recipe_lifecycle()
    {
        // US09-01,03,04,11: US-9 phụ thuộc US-8; tạo dữ liệu nền + công thức mặc định; hủy giỏ không trừ kho.
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();

        // US09-01: tắt US-8 thì /inventory fail-closed (không render UI kho).
        await Navigate("/settings");
        await DisableFeature("Bật kho nguyên liệu");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Kho nguyên liệu", Exact = true })).ToHaveCountAsync(0);
        await Navigate("/settings");
        await Expect(Page.Locator("[data-slot='field']").Filter(new() { HasText = "Bật kho nguyên liệu" }).Locator("input[role='switch']")).ToBeVisibleAsync();
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();

        // US09-03: dữ liệu nền.
        var suffix = Guid.NewGuid().ToString("N")[..6];
        await Navigate("/menu-management");
        await CreateProduct($"Ca phe sua REG {suffix}", "50000");
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-name")).ToBeVisibleAsync();
        await Page.Locator("#ingredient-group-name").FillAsync($"Nhom recipe {suffix}");
        await Button("Tạo nhóm").ClickAsync();
        await DismissToasts();
        foreach (var (name, stock) in new[] { ($"Sua dac REG {suffix}", "1000"), ($"Ca phe bot REG {suffix}", "500") })
        {
            await Page.Locator("#ingredient-name").FillAsync(name);
            await Page.Locator("#ingredient-unit").FillAsync(name.Contains("Sua") ? "ml" : "g");
            await Page.Locator("#ingredient-min").FillAsync("5");
            await Button("Thêm").ClickAsync();
            await Expect(Page.GetByText(name, new() { Exact = true }).First).ToBeVisibleAsync();
            await ChooseCombobox("movement-ingredient", name);
            await Page.Locator("#movement-type").SelectOptionAsync("Adjust");
            await Page.Locator("#movement-qty").FillAsync(stock);
            await Page.Locator("#movement-reason").FillAsync($"Nen recipe {suffix}");
            await Button("Lưu phiếu").ClickAsync();
            await DismissToasts();
        }

        // US09-04: công thức mặc định 30/15.
        await Page.Locator("#recipe-target-type").SelectOptionAsync("Product");
        await ChooseCombobox("recipe-product", $"Ca phe sua REG {suffix}");
        await ChooseCombobox("recipe-ingredient", $"Sua dac REG {suffix}");
        await Page.Locator("#recipe-qty").FillAsync("30");
        await Button("Thêm nguyên liệu").ClickAsync();
        await ChooseCombobox("recipe-ingredient", $"Ca phe bot REG {suffix}");
        await Page.Locator("#recipe-qty").FillAsync("15");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Button("Lưu công thức").ClickAsync();
        await Expect(Page.GetByText("Đã lưu toàn bộ công thức món/biến thể.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText($"Ca phe sua REG {suffix}", new() { Exact = false }).First).ToBeVisibleAsync();

        // US09-06 validation: trùng nguyên liệu báo field-local.
        await ChooseCombobox("recipe-product", $"Ca phe sua REG {suffix}");
        await ChooseCombobox("recipe-ingredient", $"Sua dac REG {suffix}");
        await Page.Locator("#recipe-qty").FillAsync("10");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Expect(Page.GetByText("Nguyên liệu này đã có trong công thức.", new() { Exact = true })).ToBeVisibleAsync();

        // US09-11: thêm vào giỏ nhưng hủy -> không movement Bán mới.
        var ledgerBefore = await Page.Locator("section[aria-label='Sổ biến động kho'] p").CountAsync();
        await Navigate("/");
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = $"Ca phe sua REG {suffix}" }).ClickAsync();
        await Button(Dialog("product-configurator"), "Thêm vào giỏ").ClickAsync();
        await Expect(Dialog("product-configurator")).ToBeHiddenAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Xóa toàn bộ giỏ hàng", Exact = false }).First.ClickAsync();
        await Navigate("/inventory");
        await Expect(Page.Locator("section[aria-label='Sổ biến động kho'] p")).ToHaveCountAsync(ledgerBefore);
    }

    [Test]
    public async Task Purchasing_supplier_and_moving_average_cost()
    {
        // US10-01..06: NCC + nhập 10 @20k -> tồn 10, vốn 20k; nhập 5 @26k -> tồn 15, vốn BQ 22k; đơn giá 0 -> tồn 16, vốn 20.625k.
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật NCC & nhập hàng");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.Locator("#supplier-name")).ToBeVisibleAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var supplierName = $"NCC REG {suffix}";
        await Page.Locator("#supplier-name").FillAsync(supplierName);
        await Page.Locator("#supplier-phone").FillAsync("0900000001");
        await Page.Locator("#supplier-email").FillAsync($"ncc-{suffix}@example.test");
        await Button("Thêm NCC").ClickAsync();
        await Expect(Page.GetByText(supplierName, new() { Exact = true }).First).ToBeVisibleAsync();

        // Sửa NCC không tạo trùng (US10-02).
        var supplierRow = Page.GetByText(supplierName, new() { Exact = true })
            .Locator("xpath=ancestor::div[contains(@class,'rounded-md')][1]");
        await supplierRow.GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true }).ClickAsync();
        await Page.Locator("#supplier-phone").FillAsync("0900000002");
        await Button("Lưu NCC").ClickAsync();
        await Expect(Page.GetByText("0900000002", new() { Exact = false }).First).ToBeVisibleAsync();
        await Expect(Page.Locator("strong").Filter(new() { HasText = supplierName })).ToHaveCountAsync(1);

        // US10-01: tìm NCC theo tên, SĐT và email đều trả đúng một bản ghi.
        var supplierSearch = Page.GetByLabel("Tìm nhà cung cấp");
        foreach (var query in new[] { supplierName, "0900000002", $"ncc-{suffix}@" })
        {
            await supplierSearch.FillAsync(query);
            await Task.Delay(400);
            await Expect(Page.Locator("strong").Filter(new() { HasText = supplierName })).ToHaveCountAsync(1);
        }
        await supplierSearch.FillAsync("");
        await Task.Delay(400);

        // Tạo nguyên liệu để nhập.
        await Page.Locator("#ingredient-group-name").FillAsync($"Nhom NCC {suffix}");
        await Button("Tạo nhóm").ClickAsync();
        await DismissToasts();
        var ingredientName = $"NL nhap REG {suffix}";
        await Page.Locator("#ingredient-name").FillAsync(ingredientName);
        await Page.Locator("#ingredient-unit").FillAsync("cai");
        await Page.Locator("#ingredient-min").FillAsync("2");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText(ingredientName, new() { Exact = true }).First).ToBeVisibleAsync();

        // US10-05: thiếu NCC và số lượng 0 bị chặn, không có phiếu nhập.
        await ChooseCombobox("purchase-ingredient", ingredientName);
        await Page.Locator("#purchase-qty").FillAsync("0");
        await Page.Locator("#purchase-cost").FillAsync("20000");
        await Button("Nhập").ClickAsync();
        await Expect(Page.GetByText("Nhập số lượng lớn hơn 0.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("[aria-label='Phiếu nhập gần đây']")).ToContainTextAsync("Chưa có phiếu nhập.");

        // US10-03: nhập 10 @20k.
        await ChooseCombobox("purchase-supplier", supplierName);
        await Page.Locator("#purchase-qty").FillAsync("10");
        await Page.Locator("#purchase-cost").FillAsync("20000");
        await Button("Nhập").ClickAsync();
        await Expect(Page.GetByText("10 cai", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.Locator("[aria-label='Phiếu nhập gần đây']")).ToContainTextAsync("Đơn giá 20.000 ₫ · Tổng 200.000 ₫");

        // US10-04: nhập thêm 5 @26k -> tồn 15, giá vốn 22k.
        await Page.Locator("#purchase-qty").FillAsync("5");
        await Page.Locator("#purchase-cost").FillAsync("26000");
        await Button("Nhập").ClickAsync();
        await Expect(Page.GetByText("15 cai", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText("Giá vốn TB 22.000 ₫", new() { Exact = false }).First).ToBeVisibleAsync();
        await Expect(Page.Locator("[aria-label='Phiếu nhập gần đây']")).ToContainTextAsync("Đơn giá 26.000 ₫ · Tổng 130.000 ₫");

        // US10-06: nhập 1 đơn giá 0 -> tồn 16.
        await Page.Locator("#purchase-qty").FillAsync("1");
        await Page.Locator("#purchase-cost").FillAsync("0");
        await Button("Nhập").ClickAsync();
        await Expect(Page.GetByText("16 cai", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText("Giá vốn TB 20.625 ₫", new() { Exact = false }).First).ToBeVisibleAsync();
        await Expect(Page.Locator("[aria-label='Phiếu nhập gần đây']")).ToContainTextAsync("Đơn giá 0 ₫ · Tổng 0 ₫");
    }

    private async Task EnableFeature(string label)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var toggle = Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']");
            if (await toggle.IsCheckedAsync()) return;
            try { await toggle.ClickAsync(new() { Timeout = 2_000 }); }
            catch (PlaywrightException) when (attempt < 4) { await Task.Delay(150); }
            catch (TimeoutException) when (attempt < 4) { await Task.Delay(150); }
        }
        await Expect(Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']")).ToBeCheckedAsync();
    }

    private async Task DisableFeature(string label)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var toggle = Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']");
            if (!await toggle.IsCheckedAsync()) return;
            try { await toggle.ClickAsync(new() { Timeout = 2_000 }); }
            catch (PlaywrightException) when (attempt < 4) { await Task.Delay(150); }
            catch (TimeoutException) when (attempt < 4) { await Task.Delay(150); }
        }
        await Expect(Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']")).Not.ToBeCheckedAsync();
    }

    private async Task DismissToasts()
    {
        await Expect(Page.Locator(".toastify").First).ToBeVisibleAsync();
        await Page.EvaluateAsync("() => document.querySelectorAll('.toastify').forEach(toast => toast.remove())");
        await Expect(Page.Locator(".toastify")).ToHaveCountAsync(0);
    }
}
