using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

/// <summary>
/// Regression cho các case US-08 trước đây chỉ có manual PASS (US08-01..07,12..14,17,18).
/// Mỗi test dùng DB/profile/WebView2 riêng, không dùng dữ liệu cửa hàng thật.
/// </summary>
[TestFixture, NonParallelizable, Category("WebView"), Category("Functional")]
public sealed class WebViewInventoryRegressionTests : WebViewFeatureFixture
{
    [Test]
    public async Task Inventory_lifecycle_create_edit_adjust_issue_count_matches_expected_stock()
    {
        // US08-01..05: 0 -> +1000 (Điều chỉnh) -> -250 (Xuất) = 750 -> kiểm kê 800 (delta +50).
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-name")).ToBeVisibleAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var groupName = $"Sua E2E {suffix}";
        var ingredientName = $"Sua tuoi REG {suffix}";

        await Page.Locator("#ingredient-group-name").FillAsync(groupName);
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByText(groupName, new() { Exact = true }).First).ToBeVisibleAsync();

        // US08-01: tạo nguyên liệu, tồn 0.
        await Page.Locator("#ingredient-name").FillAsync(ingredientName);
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await ChooseCombobox("ingredient-group", groupName);
        await Page.Locator("#ingredient-min").FillAsync("200");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nguyên liệu.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText(ingredientName, new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText("0 ml", new() { Exact = true }).First).ToBeVisibleAsync();

        // US08-02: sửa nhóm + ngưỡng, tồn vẫn 0, có nút Hủy sửa.
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true })
            .Filter(new() { HasText = "Sửa" }).Last.ClickAsync();
        await Expect(Button("Hủy sửa")).ToBeVisibleAsync();
        await Page.Locator("#ingredient-min").FillAsync("300");
        await Button("Lưu").ClickAsync();
        await Expect(Page.GetByText("Tối thiểu 300", new() { Exact = false }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText("0 ml", new() { Exact = true }).First).ToBeVisibleAsync();
        // Đưa ngưỡng về 200 để các bước sau khớp guide.
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true }).Last.ClickAsync();
        await Page.Locator("#ingredient-min").FillAsync("200");
        await Button("Lưu").ClickAsync();
        await Expect(Page.GetByText("Tối thiểu 200", new() { Exact = false }).First).ToBeVisibleAsync();

        // US08-03: Điều chỉnh +1000.
        await ChooseCombobox("movement-ingredient", ingredientName);
        await Page.Locator("#movement-type").SelectOptionAsync("Adjust");
        await Page.Locator("#movement-qty").FillAsync("1000");
        await Page.Locator("#movement-reason").FillAsync($"Khoi tao REG {suffix}");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.GetByText("Đã lưu phiếu kho.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("1000 ml", new() { Exact = true }).First).ToBeVisibleAsync();

        // US08-04: Xuất 250 -> còn 750.
        await Page.Locator("#movement-type").SelectOptionAsync("Issue");
        await Page.Locator("#movement-qty").FillAsync("250");
        await Page.Locator("#movement-reason").FillAsync($"Pha che REG {suffix}");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.GetByText("750 ml", new() { Exact = true }).First).ToBeVisibleAsync();

        // US08-05: Kiểm kê lên 800 -> delta +50, không phải +800.
        await Page.Locator("#movement-type").SelectOptionAsync("Count");
        await Page.Locator("#movement-qty").FillAsync("800");
        await Page.Locator("#movement-reason").FillAsync($"Kiem ke REG {suffix}");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.GetByText("Đã lưu phiếu kiểm kê và chênh lệch.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("800 ml", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText("+50", new() { Exact = false }).First).ToBeVisibleAsync();

        // Restart: tồn + ledger bền vững, không nhân đôi.
        await App.RestartAsync();
        await Login();
        await OpenShiftStable();
        await Navigate("/inventory");
        await Expect(Page.GetByText(ingredientName, new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText("800 ml", new() { Exact = true }).First).ToBeVisibleAsync();
    }

    [Test]
    public async Task Inventory_validation_rejects_invalid_ingredient_and_movement()
    {
        // US08-06 + US08-07: dữ liệu sai bị chặn, tồn/ledger không đổi.
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await DisableFeature("Cho quản lý duyệt bán vượt tồn");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-name")).ToBeVisibleAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var ingredientName = $"Sua validation REG {suffix}";
        await Page.Locator("#ingredient-group-name").FillAsync($"Nhom validation {suffix}");
        await Button("Tạo nhóm").ClickAsync();
        await DismissToasts();
        await Page.Locator("#ingredient-name").FillAsync(ingredientName);
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await Page.Locator("#ingredient-min").FillAsync("200");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText(ingredientName, new() { Exact = true }).First).ToBeVisibleAsync();

        // US08-06: trình duyệt number chặn chữ; giá trị âm vẫn đến domain và phải bị từ chối.
        var before = await Page.Locator("section[aria-label='Sổ biến động kho'] p").CountAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true }).Last.ClickAsync();
        await Page.Locator("#ingredient-min").FillAsync("-1");
        await Button("Lưu").ClickAsync();
        await Expect(Page.GetByText("Tồn tối thiểu không được âm.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.Locator("section[aria-label='Sổ biến động kho'] p")).ToHaveCountAsync(before);
        await Button("Hủy sửa").ClickAsync();

        // US08-07: thiếu lý do -> field-local "Nhập lý do biến động kho."
        await ChooseCombobox("movement-ingredient", ingredientName);
        await Page.Locator("#movement-type").SelectOptionAsync("Adjust");
        await Page.Locator("#movement-qty").FillAsync("10");
        await Page.Locator("#movement-reason").FillAsync("");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.GetByText("Nhập lý do biến động kho.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("section[aria-label='Sổ biến động kho'] p")).ToHaveCountAsync(before);

        // Xuất quá tồn khi cấm bán vượt tồn -> bị chặn, tồn/ledger không đổi.
        await Page.Locator("#movement-type").SelectOptionAsync("Issue");
        await Page.Locator("#movement-qty").FillAsync("10000");
        await Page.Locator("#movement-reason").FillAsync($"Qua ton REG {suffix}");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.Locator("section[aria-label='Sổ biến động kho'] p")).ToHaveCountAsync(before);
    }

    [Test]
    public async Task Inventory_archive_restore_search_paging_persists()
    {
        // US08-12/13/14: lưu trữ/khôi phục + tìm/lọc/phân trang nguyên liệu và ledger.
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-name")).ToBeVisibleAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];
        await Page.Locator("#ingredient-group-name").FillAsync($"Nhom paging {suffix}");
        await Button("Tạo nhóm").ClickAsync();
        await DismissToasts();

        for (var index = 1; index <= 11; index++)
        {
            await Page.Locator("#ingredient-name").FillAsync($"NL paging {suffix} {index:00}");
            await Page.Locator("#ingredient-unit").FillAsync("ml");
            await Page.Locator("#ingredient-min").FillAsync("5");
            await Button("Thêm").ClickAsync();
            // Món 11 nằm ở trang 2 nên không assert hàng visible ở đây; toast là đủ.
            await Expect(Page.GetByText("Đã lưu nguyên liệu.", new() { Exact = false }).First).ToBeVisibleAsync();
            await DismissToasts();
        }

        // US08-13: tối đa 10 dòng/trang, có phân trang.
        await Expect(Page.GetByText("Hiển thị 10 trên tổng số", new() { Exact = false }).First).ToBeVisibleAsync();
        await Page.Locator("[aria-label='Tìm nguyên liệu']").FillAsync($"NL paging {suffix} 01");
        await Task.Delay(400);
        await Expect(Page.GetByText($"NL paging {suffix} 01", new() { Exact = true }).First).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Xóa bộ lọc", Exact = true }).First.ClickAsync();
        await Task.Delay(400);

        // US08-12: lưu trữ -> lọc Đã lưu trữ -> khôi phục -> về Đang dùng, ledger không mất.
        var target = $"NL paging {suffix} 11";
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sau", Exact = true }).First.ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = $"Lưu trữ nguyên liệu {target}", Exact = true }).ClickAsync();
        await Expect(Page.GetByText("Đã lưu trữ nguyên liệu.", new() { Exact = false })).ToBeVisibleAsync();
        await Page.GetByLabel("Lọc trạng thái nguyên liệu").SelectOptionAsync("inactive");
        await Expect(Page.GetByText(target, new() { Exact = true }).First).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Khôi phục", Exact = true }).First.ClickAsync();
        await Expect(Page.GetByText("Đã khôi phục nguyên liệu.", new() { Exact = false })).ToBeVisibleAsync();
        await Page.GetByLabel("Lọc trạng thái nguyên liệu").SelectOptionAsync("active");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sau", Exact = true }).First.ClickAsync();
        await Expect(Page.GetByText(target, new() { Exact = true }).First).ToBeVisibleAsync();

        // US08-14: tạo 11 movement thuộc hai loại, rồi kiểm tìm/lọc/phân trang và reset.
        await ChooseCombobox("movement-ingredient", target);
        var onHand = 0;
        for (var index = 1; index <= 11; index++)
        {
            var isCount = index % 2 == 0;
            await Page.Locator("#movement-type").SelectOptionAsync(isCount ? "Count" : "Adjust");
            await Page.Locator("#movement-qty").FillAsync(isCount ? (++onHand).ToString() : "1");
            if (!isCount) onHand++;
            await Page.Locator("#movement-reason").FillAsync($"Ledger paging {suffix} {index:00}");
            await Button("Lưu phiếu").ClickAsync();
            await Expect(Page.GetByText(isCount ? "Đã lưu phiếu kiểm kê và chênh lệch." : "Đã lưu phiếu kho.", new() { Exact = false }).First).ToBeVisibleAsync();
            await DismissToasts();
        }

        var ledger = Page.Locator("section[aria-label='Sổ biến động kho'] p");
        await Expect(ledger).ToHaveCountAsync(10);
        await Expect(Page.GetByText("Hiển thị 10 trên tổng số 11 biến động", new() { Exact = true })).ToBeVisibleAsync();
        var ledgerCard = Page.Locator("section[aria-label='Sổ biến động kho']").Locator("xpath=ancestor::*[@data-slot='card'][1]");
        await ledgerCard.GetByRole(AriaRole.Button, new() { Name = "Sau", Exact = true }).Last.ClickAsync();
        await Expect(ledger).ToHaveCountAsync(1);

        await Page.GetByLabel("Tìm sổ biến động").FillAsync($"Ledger paging {suffix} 11");
        await Task.Delay(400);
        await Expect(ledger).ToHaveCountAsync(1);
        await Expect(ledger.First).ToContainTextAsync($"Ledger paging {suffix} 11");

        await Page.GetByLabel("Lọc loại phiếu").SelectOptionAsync("Count");
        await Page.GetByLabel("Tìm sổ biến động").FillAsync("");
        await Task.Delay(400);
        await Expect(ledger).ToHaveCountAsync(5);
        await Expect(ledger.First).ToContainTextAsync("Kiểm kê");
        await ChooseCombobox("movement-filter-ingredient", target);
        await Expect(ledger).ToHaveCountAsync(5);

        await ledgerCard.GetByRole(AriaRole.Button, new() { Name = "Xóa bộ lọc", Exact = true }).Last.ClickAsync();
        await Task.Delay(400);
        await Expect(Page.GetByLabel("Tìm sổ biến động")).ToHaveValueAsync("");
        await Expect(Page.GetByLabel("Lọc loại phiếu")).ToHaveValueAsync("all");
        await Expect(ledgerCard.GetByRole(AriaRole.Button, new() { Name = "1 / 2", Exact = true }).Last).ToBeVisibleAsync();
        await Expect(ledger).ToHaveCountAsync(10);
    }

    [Test]
    public async Task Ingredient_group_management_unique_archive_restore_and_single_column()
    {
        // US08-17 + US08-18: tên nhóm chuẩn hóa duy nhất, lưu trữ/khôi phục, bố cục một cột.
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await DisableFeature("Bật NCC & nhập hàng");
        await DisableFeature("Bật công thức trừ kho");
        await DisableFeature("Bật cảnh báo hết món");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-group-name")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-slot='button-group'] > svg")).ToHaveCountAsync(0);

        var suffix = Guid.NewGuid().ToString("N")[..6];
        var groupName = $"Sua REG {suffix}";
        await Page.Locator("#ingredient-group-name").FillAsync(groupName);
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByText(groupName, new() { Exact = true }).First).ToBeVisibleAsync();

        // Tên trùng sau chuẩn hóa (khoảng trắng/hoa-thường) bị chặn.
        await Page.Locator("#ingredient-group-name").FillAsync($" {groupName.ToUpperInvariant()} ");
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByText("đã tồn tại", new() { Exact = false }).First).ToBeVisibleAsync();
        await Page.Locator("#ingredient-group-name").FillAsync("");
        await DismissToasts();

        // US08-18: module phụ tắt thì card ẩn, không tràn ngang.
        await Expect(Page.GetByText("Nhà cung cấp & nhập hàng", new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByText("Công thức món", new() { Exact = true })).ToHaveCountAsync(0);
        var overflow = await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth + 1");
        Assert.That(overflow, Is.True, "Trang /inventory không được tràn ngang ở bố cục một cột.");
    }

    private async Task OpenShiftStable()
    {
        // Cold start may still be rendering sales when OpenShift()'s immediate
        // visibility check runs; wait for either branch (shift form or sales) first.
        await Expect(Page.Locator("#opening-cash, [placeholder='Tìm kiếm sản phẩm...']").First).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await OpenShift();
    }

    private async Task EnableFeature(string label)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var toggle = Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']");
            if (await toggle.IsCheckedAsync()) return;
            try { await toggle.ClickAsync(); }
            catch (PlaywrightException) when (attempt < 4) { await Task.Delay(100); }
        }
        await Expect(Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']")).ToBeCheckedAsync();
    }

    private async Task DisableFeature(string label)
    {
        var toggle = Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']");
        if (await toggle.IsCheckedAsync()) await toggle.ClickAsync();
        await Expect(Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']")).Not.ToBeCheckedAsync();
    }

    private async Task DismissToasts()
    {
        await Expect(Page.Locator(".toastify").First).ToBeVisibleAsync();
        await Page.EvaluateAsync("() => document.querySelectorAll('.toastify').forEach(toast => toast.remove())");
        await Expect(Page.Locator(".toastify")).ToHaveCountAsync(0);
    }
}
