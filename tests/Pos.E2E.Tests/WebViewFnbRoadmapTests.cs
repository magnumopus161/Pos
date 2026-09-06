using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable]
public sealed class WebViewFnbRoadmapTests : WebViewFeatureFixture
{
    [Test]
    public async Task Dining_table_area_create_select_and_restart_persistence()
    {
        await Start("open-shift", "/settings");
        await CreateAreaAndTable("Sảnh E2E", "Bàn E2E 1");
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/");
        await Expect(Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bàn E2E 1" })).ToBeVisibleAsync();

        await CreateProductViaMenuThenReturnToSales();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bàn E2E 1" }).ClickAsync();
        await AddToCart();
        await Navigate("/settings");
        await Expect(Page.GetByLabel("Trạng thái bàn").First).ToHaveValueAsync("Occupied");
    }

    [Test]
    public async Task Transfer_table_moves_open_cart_to_available_target_table()
    {
        await Start("open-shift", "/settings");
        await CreateAreaAndTable("Tầng E2E", "Bàn A E2E");
        await CreateAreaAndTable("Tầng E2E", "Bàn B E2E", createArea: false);
        await CreateProductViaMenuThenReturnToSales();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bàn A E2E" }).ClickAsync();
        await AddToCart();

        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Chuyển bàn" }).First.ClickAsync();
        await Page.Locator("#transfer-target-table").SelectOptionAsync(new SelectOptionValue { Label = "Tầng E2E · Bàn B E2E" });
        await Button(Dialog("transfer-table"), "Chuyển bàn").ClickAsync();

        await Expect(Page.GetByText("Đã chuyển từ Bàn A E2E sang Bàn B E2E.")).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bàn B E2E", new() { Exact = false }).First).ToBeVisibleAsync();
    }

    [Test]
    public async Task Kitchen_ticket_send_marks_lines_sent_and_allows_additional_ticket_for_new_lines()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart("ít đá");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" }).ClickAsync();
        await Expect(Page.GetByText("Đã gửi 1 phiếu")).ToBeVisibleAsync();
        await Expect(Page.GetByText("Đã gửi", new() { Exact = true }).First).ToBeVisibleAsync();

        await AddToCart("thêm topping sau");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" }).ClickAsync();
        await Expect(Page.GetByText("Đã gửi 1 phiếu")).ToBeVisibleAsync();
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Customer_create_search_attach_checkout_and_history_snapshot_persist()
    {
        await Start();
        var suffix = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()[^5..];
        var customerName = $"Khách E2E {suffix}";
        var phone = $"09123{suffix}";
        await CreateProductViaMenuThenReturnToSales();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thành viên" }).ClickAsync();
        await Page.Locator("#new-order-customer-name").FillAsync(customerName);
        await Page.Locator("#new-order-customer-phone").FillAsync(phone);
        await Button(Dialog("customer-lookup"), "Tạo và gắn khách hàng").ClickAsync();
        await Expect(Page.GetByText(customerName, new() { Exact = false }).First).ToBeVisibleAsync();
        await Button(Dialog("customer-lookup"), "Đóng").ClickAsync();
        await Expect(Dialog("customer-lookup")).ToBeHiddenAsync();
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await PayCash();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/history");
        await Button("Xem").ClickAsync();
        await Expect(Page.Locator("dialog[open]").GetByText(customerName, new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Cup_label_printing_is_disabled_until_configured_then_prints_current_cart_labels()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart("50% đường");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "In tem ly" }).ClickAsync();
        await Expect(Page.GetByText("Tem đang tắt")).ToBeVisibleAsync();

        await Navigate("/settings");
        await Page.GetByText("Bật in tem ly").ClickAsync();
        await Page.Locator("#label-copies").FillAsync("1");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình in tem ly.")).ToBeVisibleAsync();
        await Navigate("/");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "In tem ly" }).ClickAsync();
        await Expect(Page.GetByText("Đã in 1 tem")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Optional_inventory_recipe_purchasing_and_stock_alerts_can_be_enabled_and_drive_out_of_stock_badge()
    {
        await Start(route: "/settings");
        await Page.GetByText("Bật kho nguyên liệu (US-8)").ClickAsync();
        await Page.GetByText("Bật công thức trừ kho (US-9)").ClickAsync();
        await Page.GetByText("Bật NCC & nhập hàng (US-10)").ClickAsync();
        await Page.GetByText("Bật cảnh báo hết món (US-11)").ClickAsync();
        await Page.GetByText("Chặn bán khi hết món").ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.")).ToBeVisibleAsync();

        await Navigate("/menu-management");
        await CreateProduct("Latte kho E2E", "50000");
        await Navigate("/inventory");
        await Page.Locator("#ingredient-name").FillAsync("Sữa kho E2E");
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await Page.Locator("#ingredient-min").FillAsync("100");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nguyên liệu.")).ToBeVisibleAsync();
        await Page.Locator("#supplier-name").FillAsync("NCC kho E2E");
        await Button("Thêm NCC").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nhà cung cấp.")).ToBeVisibleAsync();
        await Page.Locator("#purchase-qty").FillAsync("50");
        await Page.Locator("#purchase-cost").FillAsync("100");
        await Button("Nhập").ClickAsync();
        await Expect(Page.GetByText("Đã nhập hàng và tăng tồn kho.")).ToBeVisibleAsync();
        await Page.Locator("#recipe-product").SelectOptionAsync(new SelectOptionValue { Label = "Latte kho E2E" });
        await Page.Locator("#recipe-qty").FillAsync("60");
        await Button("Lưu CT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu công thức món.")).ToBeVisibleAsync();
        await Expect(Page.GetByText("Hết món").First).ToBeVisibleAsync();

        await Navigate("/");
        var blockedProduct = Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = "Latte kho E2E" });
        await Expect(blockedProduct).ToContainTextAsync("Hết món");
        await Expect(blockedProduct).ToBeDisabledAsync();

    [Test]
    public async Task Kitchen_board_tracks_progress_reprint_and_cancellation_without_resending_old_quantity()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart("ít đá");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" }).ClickAsync();
        await Expect(Page.GetByText("Đã gửi 1 phiếu", new() { Exact = true })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Tăng số lượng", Exact = true }).ClickAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" }).ClickAsync();
        await Navigate("/kitchen");
        await Expect(Page.GetByText("BỔ SUNG", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("1 × " + Product, new() { Exact = true })).ToHaveCountAsync(2);
        await Expect(Page.GetByText("2 × " + Product, new() { Exact = true })).ToHaveCountAsync(0);
        await Button("Bắt đầu làm").First.ClickAsync();
        await Button("Xong món").ClickAsync();
        await Button("Đã phục vụ").ClickAsync();
        await Expect(Page.GetByText("Đã phục vụ", new() { Exact = true })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi lại · IN LẠI" }).First.ClickAsync();
        await Expect(Page.GetByText("Đã gửi lại phiếu · IN LẠI.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Bắt đầu làm")).ToHaveCountAsync(1);
        await Navigate("/");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Xóa toàn bộ giỏ hàng", Exact = true }).ClickAsync();
        await Navigate("/kitchen");
        await Expect(Page.GetByText("HỦY MÓN", new() { Exact = true })).ToBeVisibleAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/kitchen");
        await Expect(Page.GetByText("HỦY MÓN", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Đã phục vụ", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Label_profile_persists_and_selected_line_reprint_does_not_duplicate_cart()
    {
        await Start(route: "/settings");
        await Page.GetByText("Bật in tem ly", new() { Exact = true }).ClickAsync();
        await Page.Locator("#label-device-name").FillAsync("Quầy tem riêng");
        await Page.Locator("#label-transport").SelectOptionAsync("TsplTcp");
        await Page.Locator("#label-host").FillAsync("127.0.0.1");
        await Page.Locator("#label-port").FillAsync("0");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Địa chỉ hoặc cổng máy in tem không hợp lệ.")).ToBeVisibleAsync();
        await Page.Locator("#label-port").FillAsync("9100");
        await Page.Locator("#label-height-mm").FillAsync("100");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình in tem ly.")).ToBeVisibleAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/settings");
        await Expect(Page.Locator("#label-device-name")).ToHaveValueAsync("Quầy tem riêng");
        await Expect(Page.Locator("#label-transport")).ToHaveValueAsync("TsplTcp");
        await Expect(Page.Locator("#label-height-mm")).ToHaveValueAsync("100");
        await Page.Locator("#label-transport").SelectOptionAsync("FilePreview");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình in tem ly.")).ToBeVisibleAsync();
        await CreateProductViaMenuThenReturnToSales();
        await AddToCart("ít đá");
        await AddToCart("nhiều đá");
        var cart = Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" });
        await Page.GetByRole(AriaRole.Button, new() { Name = "In tem " + Product, Exact = true }).First.ClickAsync();
        await Expect(Page.GetByText("Đã in 1 tem · File preview", new() { Exact = true })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "In lại tem " + Product, Exact = true }).First.ClickAsync();
        await Expect(Page.GetByText("Đã in 1 tem · File preview · IN LẠI", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(cart.GetByText("108.000 ₫", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(cart.GetByRole(AriaRole.Button, new() { Name = "Giảm số lượng", Exact = true })).ToHaveCountAsync(2);
    }

    private async Task CreateAreaAndTable(string areaName, string tableName, bool createArea = true)
    {
        if (createArea)
        {
            await Page.Locator("#new-area-name").FillAsync(areaName);
            await Button("Thêm khu vực").ClickAsync();
            await Expect(Page.GetByText("Đã thêm khu vực.")).ToBeVisibleAsync();
        }

        await Page.Locator("#new-table-area").SelectOptionAsync(new SelectOptionValue { Label = areaName });
        await Page.Locator("#new-table-name").FillAsync(tableName);
        await Button("Thêm bàn").ClickAsync();
        await Expect(Page.GetByText("Đã thêm bàn.")).ToBeVisibleAsync();
    }

    private async Task CreateProductViaMenuThenReturnToSales()
    {
        await Navigate("/menu-management");
        await CreateProduct();
        await Navigate("/");
    }
}
