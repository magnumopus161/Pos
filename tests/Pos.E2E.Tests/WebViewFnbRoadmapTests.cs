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
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sảnh E2E", "Bàn E2E 1");
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/");
        await Expect(Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bàn E2E 1" })).ToBeVisibleAsync();

        await CreateProductViaMenuThenReturnToSales();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bàn E2E 1" }).ClickAsync();
        await AddToCart();
        await Navigate("/tables");
        await Expect(Page.GetByLabel("Trạng thái bàn").First).ToHaveValueAsync("Occupied");
    }

    [Test]
    public async Task Dining_area_and_table_crud_archive_restore_and_confirm_delete()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sân E2E", "Bàn CRUD E2E");

        var areaName = Page.GetByLabel("Tên khu vực").First;
        await areaName.FillAsync("Sân vườn E2E");
        await areaName.Locator("xpath=..").GetByRole(AriaRole.Button, new() { Name = "Lưu", Exact = true }).ClickAsync();
        await Expect(Page.GetByLabel("Tên khu vực").First).ToHaveValueAsync("Sân vườn E2E");

        var tableName = Page.GetByLabel("Tên bàn").First;
        await tableName.FillAsync("Bàn CRUD 02");
        await Page.GetByLabel("Số ghế").First.FillAsync("6");
        await tableName.Locator("xpath=..").GetByRole(AriaRole.Button, new() { Name = "Lưu", Exact = true }).ClickAsync();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/tables");
        await Expect(Page.GetByLabel("Tên khu vực").First).ToHaveValueAsync("Sân vườn E2E");
        await Expect(Page.GetByLabel("Tên bàn").First).ToHaveValueAsync("Bàn CRUD 02");
        await Expect(Page.GetByLabel("Số ghế").First).ToHaveValueAsync("6");

        var areaRow = Page.GetByLabel("Tên khu vực").First.Locator("xpath=..");
        await Expect(areaRow).Not.ToHaveClassAsync(new System.Text.RegularExpressions.Regex("(^|\\s)border($|\\s)"));

        var tableRow = Page.GetByLabel("Tên bàn").First.Locator("xpath=..");
        await tableRow.GetByRole(AriaRole.Button, new() { Name = "Lưu trữ", Exact = true }).ClickAsync();
        await Page.GetByLabel("Lọc bàn theo trạng thái").SelectOptionAsync("archived");
        await Page.GetByLabel("Lọc bàn theo khu vực").ClickAsync();
        await Page.Locator("#table-area-filter-list [data-slot='combobox-item']").Filter(new() { HasText = "Sân vườn E2E" }).ClickAsync();
        await Button("Xóa bộ lọc").ClickAsync();
        await Expect(Page.GetByLabel("Lọc bàn theo khu vực")).ToContainTextAsync("Tất cả khu vực");
        await Expect(Page.GetByLabel("Lọc bàn theo trạng thái")).ToHaveValueAsync("all");
        await Page.GetByLabel("Lọc bàn theo trạng thái").SelectOptionAsync("archived");
        tableRow = Page.GetByLabel("Tên bàn").First.Locator("xpath=..");
        await tableRow.GetByRole(AriaRole.Button, new() { Name = "Xóa bàn Bàn CRUD 02", Exact = true }).ClickAsync();
        var tableDelete = Dialog("delete-dining-table");
        await Expect(tableDelete).ToBeVisibleAsync();
        await Button(tableDelete, "Hủy").ClickAsync();
        await Expect(tableDelete).ToBeHiddenAsync();
        await Expect(Page.GetByLabel("Tên bàn").First).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button, new() { Name = "Xóa bàn Bàn CRUD 02", Exact = true }).ClickAsync();
        await Button(tableDelete, "Xóa bàn").ClickAsync();
        await Expect(tableDelete).ToBeHiddenAsync();
        await Expect(Page.GetByLabel("Tên bàn")).ToHaveCountAsync(0);

        areaRow = Page.GetByLabel("Tên khu vực").First.Locator("xpath=..");
        await areaRow.GetByRole(AriaRole.Button, new() { Name = "Lưu trữ", Exact = true }).ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Xóa khu vực Sân vườn E2E", Exact = true }).ClickAsync();
        var areaDelete = Dialog("delete-dining-area");
        await Expect(areaDelete).ToContainTextAsync("sẽ bị xóa vĩnh viễn");
        await Button(areaDelete, "Xóa khu vực").ClickAsync();
        await Expect(areaDelete).ToBeHiddenAsync();
        await Expect(Page.GetByLabel("Tên khu vực")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Dining_table_checkout_transitions_and_takeaway_flow_persist()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sảnh thanh toán E2E", "Bàn TT E2E");
        await CreateProductViaMenuThenReturnToSales();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bàn TT E2E" }).ClickAsync();
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Button("100.000 ₫").ClickAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeEnabledAsync();

        await Navigate("/tables");
        await Expect(Page.GetByLabel("Trạng thái bàn").First).ToHaveValueAsync("AwaitingPayment");
        await Navigate("/checkout");
        await PayCash();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/tables");
        await Expect(Page.GetByLabel("Trạng thái bàn").First).ToHaveValueAsync("NeedsCleaning");
        await Navigate("/bills");
        await Expect(Page.GetByText("Chưa có bill đang mở", new() { Exact = true })).ToBeVisibleAsync();

        await Navigate("/");
        await Expect(Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bàn TT E2E" })).ToBeDisabledAsync();
        await Button("Mang đi").ClickAsync();
        await AddToCart("mang đi");
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" }).GetByText("Mang đi", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Hoàn tất")).ToBeEnabledAsync();
    }

    [Test]
    public async Task Transfer_table_moves_open_cart_to_available_target_table()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Tầng E2E", "Bàn A E2E");
        await CreateAreaAndTable("Tầng E2E", "Bàn B E2E", createArea: false);
        await CreateProductViaMenuThenReturnToSales();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bàn A E2E" }).ClickAsync();
        await AddToCart();

        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Chuyển bàn" }).First.ClickAsync();
        await ChooseCombobox("transfer-target-table", "Tầng E2E · Bàn B E2E");
        await Button(Dialog("transfer-table"), "Chuyển bàn").ClickAsync();

        await Expect(Page.GetByText("Đã chuyển từ Bàn A E2E sang Bàn B E2E.")).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bàn B E2E", new() { Exact = false }).First).ToBeVisibleAsync();
    }

    [Test]
    public async Task Split_and_merge_recalculate_discount_vat_and_totals()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart("chia đôi");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Tăng số lượng", Exact = true }).ClickAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Giảm giá & khuyến mãi" }).ClickAsync();
        await Page.Locator("#discount-reason").FillAsync("E2E chia bill");
        await Button(Dialog("discounts-promotions"), "Giảm 10%").ClickAsync();
        await Button(Dialog("discounts-promotions"), "Đóng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" }).GetByText("97.200 ₫", new() { Exact = true })).ToBeVisibleAsync();

        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        await Page.Locator("#bill-split-0").FillAsync("1");
        await Button("Xem trước tách bill").ClickAsync();
        await Expect(Page.GetByText("Bill gốc: 48.600 ₫ · Bill mới: 48.600 ₫", new() { Exact = false })).ToBeVisibleAsync();
        await Button("Xác nhận tách bill").ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(2);
        await ChooseCombobox("bill-merge-target", 1);
        await Button("Xác nhận gộp bill").ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        await Expect(Page.GetByTestId("bill-editor")).ToContainTextAsync("97.200 ₫");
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
    public async Task Kitchen_station_routes_category_and_preserves_ticket_snapshot()
    {
        await Start();
        await CreateProduct();
        await AddOptionAndAssignToProduct("Topping bếp", "Trân châu bếp");
        await Navigate("/tables");
        await CreateAreaAndTable("Khu bếp E2E", "Bàn bếp E2E");
        await Page.Locator("#new-station-name").FillAsync("Bar E2E");
        await Page.Locator("#new-station-categories").FillAsync("Trà E2E");
        await Button("Thêm quầy").ClickAsync();
        await Expect(Page.GetByLabel("Tên quầy").First).ToHaveValueAsync("Bar E2E");

        await Navigate("/");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bàn bếp E2E" }).ClickAsync();
        await AddConfiguredProductToCart("không ống hút");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" }).ClickAsync();
        await Expect(Page.GetByText("Đã gửi 1 phiếu", new() { Exact = true })).ToBeVisibleAsync();
        await Navigate("/kitchen");
        var ticket = Page.Locator("[data-slot='card']").Filter(new() { HasText = "1 × " + Product });
        await Expect(ticket).ToHaveCountAsync(1);
        await Expect(ticket).ToContainTextAsync("Bar E2E");
        await ChooseCombobox("kitchen-station-filter", "Bar E2E");
        await Expect(ticket).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bàn bếp E2E", new() { Exact = false }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText("1 × " + Product, new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Topping bếp: Trân châu bếp", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("không ống hút", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Người gửi:", new() { Exact = false }).First).ToBeVisibleAsync();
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
        await Expect(Page.GetByText("Đang gắn", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Dialog("customer-lookup").GetByText(customerName, new() { Exact = true })).ToBeVisibleAsync();
        await Button(Dialog("customer-lookup"), "Đóng").ClickAsync();
        await Expect(Dialog("customer-lookup")).ToBeHiddenAsync();
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        var code = await PayCash();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/history");
        await Page.Locator($"button[data-target='history-{code}']").ClickAsync();
        await Expect(Dialog("history-" + code).GetByText(customerName, new() { Exact = true })).ToBeVisibleAsync();
        await Dialog("history-" + code).Locator("[data-slot='dialog-close']").First.ClickAsync();
        await Expect(Dialog("history-" + code)).ToBeHiddenAsync();
        await Navigate("/customers");
        await Page.SetViewportSizeAsync(390, 844);
        await Expect(Page.GetByLabel("Tên khách hàng").First).ToHaveValueAsync(customerName);
        await Button("Lịch sử").ClickAsync();
        var customerHistory = Dialog("customer-history-page");
        await Expect(customerHistory.GetByText(customerName, new() { Exact = true })).ToBeVisibleAsync();
        await Expect(customerHistory.GetByText("***" + phone[^3..], new() { Exact = true })).ToBeVisibleAsync();
        await Expect(customerHistory.GetByText("54.000 ₫", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(customerHistory.Locator("[data-slot='item-title']").Filter(new() { HasText = code })).ToBeVisibleAsync();
        Assert.That(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"), Is.True);
    }

    [Test]
    public async Task Customer_history_archive_and_duplicate_failure_retry_are_actionable()
    {
        await Start();
        await Navigate("/customers");
        var suffix = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()[^5..];
        var phone = $"09876{suffix}";
        await Page.Locator("#new-customer-name").FillAsync($"Khách recovery {suffix}");
        await Page.Locator("#new-customer-phone").FillAsync(phone);
        await Button("Thêm khách").ClickAsync();
        await Expect(Page.GetByLabel("Số điện thoại khách hàng").First).ToHaveValueAsync(phone);

        await Button("Lịch sử").ClickAsync();
        await Expect(Dialog("customer-history-page")).ToBeVisibleAsync();
        await Dialog("customer-history-page").Locator("[data-slot='dialog-close']").First.ClickAsync();
        await Button("Lưu trữ").ClickAsync();
        await Expect(Page.GetByLabel("Số điện thoại khách hàng")).ToHaveCountAsync(0);

        await Page.Locator("#new-customer-name").FillAsync($"Khách retry A {suffix}");
        await Page.Locator("#new-customer-phone").FillAsync(phone);
        await Button("Thêm khách").ClickAsync();
        await Expect(Page.GetByLabel("Số điện thoại khách hàng")).ToHaveCountAsync(0);
        await Expect(Page.Locator("#new-customer-phone")).ToHaveValueAsync(phone);
        var retryPhone = $"09776{suffix}";
        await Page.Locator("#new-customer-phone").FillAsync(retryPhone);
        await Button("Thêm khách").ClickAsync();
        await Expect(Page.GetByLabel("Số điện thoại khách hàng").First).ToHaveValueAsync(retryPhone);
        await Expect(Page.GetByLabel("Số điện thoại khách hàng")).ToHaveCountAsync(1);
    }

    [Test]
    public async Task Loyalty_item_count_policy_persists_and_earns_only_after_paid_order()
    {
        await Start();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món", Exact = true })).ToBeVisibleAsync();
        await CreateProduct();
        await Navigate("/settings");
        await Page.Locator("#loyalty-basis").SelectOptionAsync("ItemCount");
        await Page.Locator("#loyalty-item-points").FillAsync("7");
        await Page.Locator("#loyalty-tier-period").FillAsync("90");
        await Button("Lưu loyalty").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình loyalty.", new() { Exact = true })).ToBeVisibleAsync();

        var suffix = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()[^5..];
        var customerName = $"Khách điểm món {suffix}";
        var phone = $"09345{suffix}";
        await Navigate("/");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thành viên" }).ClickAsync();
        await Page.Locator("#new-order-customer-name").FillAsync(customerName);
        await Page.Locator("#new-order-customer-phone").FillAsync(phone);
        await Button(Dialog("customer-lookup"), "Tạo và gắn khách hàng").ClickAsync();
        await Button(Dialog("customer-lookup"), "Đóng").ClickAsync();
        await AddToCart();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/");
        await Expect(Page.GetByText("Đã khôi phục giỏ hàng và ca làm việc", new() { Exact = false })).ToBeVisibleAsync();
        await Button("Hủy draft").ClickAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thành viên" }).ClickAsync();
        await Page.Locator("#customer-phone-search").FillAsync(phone);
        await Expect(Dialog("customer-lookup").GetByText("0 điểm", new() { Exact = false })).ToBeVisibleAsync();
        await Button(Dialog("customer-lookup"), "Gắn").ClickAsync();
        await Button(Dialog("customer-lookup"), "Đóng").ClickAsync();
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        var earnedOrderCode = await PayCash();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thành viên" }).ClickAsync();
        await Page.Locator("#customer-phone-search").FillAsync(phone);
        await Expect(Dialog("customer-lookup").GetByText("7 điểm", new() { Exact = false })).ToBeVisibleAsync();
        await Button(Dialog("customer-lookup"), "Gắn").ClickAsync();
        await Button(Dialog("customer-lookup"), "Đóng").ClickAsync();
        await AddToCart();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Giảm giá & khuyến mãi" }).ClickAsync();
        var discounts = Dialog("discounts-promotions");
        await Expect(discounts).ToContainTextAsync("Khả dụng: 7 điểm");
        await Page.Locator("#loyalty-points").FillAsync("7");
        var redeem = Button(discounts, "Đổi điểm");
        await Expect(redeem).ToBeEnabledAsync();
        await redeem.ClickAsync(new() { Force = true });
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" })).ToContainTextAsync("Dùng điểm");
        await Button(discounts, "Đóng").ClickAsync();
        await Button("Hoàn tất").ClickAsync();
        await PayCash();

        await Navigate("/customers");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Lịch sử", Exact = true }).First.ClickAsync();
        var history = Dialog("customer-history-page");
        await ChooseCombobox("loyalty-reverse-order", earnedOrderCode);
        await Page.Locator("#loyalty-adjust-points").FillAsync("3");
        await Page.Locator("#loyalty-adjust-reason").FillAsync("Bù điểm chăm sóc");
        await Button(history, "Ghi điều chỉnh").ClickAsync();
        await Expect(history.GetByText("Adjust · +3 điểm", new() { Exact = false })).ToBeVisibleAsync();
        await Page.Locator("#loyalty-reverse-reason").FillAsync("Hoàn tiền đơn");
        await Button(history, "Đảo điểm đơn").ClickAsync();
        await Expect(history.GetByText("Reverse · -7 điểm", new() { Exact = false })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Cup_label_feature_toggle_and_preview_contain_complete_non_financial_snapshot()
    {
        await Start();
        await CreateProduct();
        await AddOptionAndAssignToProduct("Size tem", "L");
        await Navigate("/");
        await AddConfiguredProductToCart("50% đường");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Tăng số lượng", Exact = true }).ClickAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "In tem ly" }).ClickAsync();
        await Expect(Page.GetByText("Tem đang tắt")).ToBeVisibleAsync();

        await Navigate("/settings");
        await Page.GetByText("Bật in tem ly").ClickAsync();
        await Page.Locator("#label-copies").FillAsync("1");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình in tem ly.")).ToBeVisibleAsync();
        await Navigate("/");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "In tem ly" }).ClickAsync();
        await Expect(Page.GetByText("Đã in 2 tem", new() { Exact = false })).ToBeVisibleAsync();

        var labelFolder = Path.Combine(App.DataDirectory, "labels");
        await WaitForFilesAsync(labelFolder, 1);
        var preview = await File.ReadAllTextAsync(Directory.GetFiles(labelFolder, "*.txt").Single());
        Assert.That(preview, Does.Contain("TEM LY").And.Contain("Order: ORD-").And.Contain("Tem: 1/2").And.Contain("Tem: 2/2"));
        Assert.That(preview, Does.Contain(Product).And.Contain("+ Size tem: L").And.Contain("Ghi chú: 50% đường").And.Contain("Bàn: Mang đi"));
        Assert.That(preview, Does.Match(@"\d{2}:\d{2} \d{2}/\d{2}"));
        Assert.That(preview, Does.Not.Contain("HÓA ĐƠN").And.Not.Contain("Thanh toán").And.Not.Contain("VAT"));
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
        await CreateProduct();
        await AddOptionAndAssignToProduct("Topping kho E2E", "Thêm sữa kho E2E");
        await Navigate("/inventory");
        await Page.Locator("#ingredient-name").FillAsync("Sữa kho E2E");
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await Page.Locator("#ingredient-min").FillAsync("100");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nguyên liệu.")).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true }).First.ClickAsync();
        await Page.Locator("#ingredient-min").FillAsync("80");
        await Button("Lưu").ClickAsync();
        await Page.Locator("#supplier-name").FillAsync("NCC kho E2E");
        await Page.Locator("#supplier-phone").FillAsync("0909000111");
        await Page.Locator("#supplier-email").FillAsync("kho@example.test");
        await Page.Locator("#supplier-address").FillAsync("1 Đường Kho");
        await Page.Locator("#supplier-note").FillAsync("Giao buổi sáng");
        await Button("Thêm NCC").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nhà cung cấp.")).ToBeVisibleAsync();
        await Page.Locator("#purchase-qty").FillAsync("50");
        await Page.Locator("#purchase-cost").FillAsync("100");
        await Button("Nhập").ClickAsync();
        await Expect(Page.GetByText("Đã nhập hàng và tăng tồn kho.")).ToBeVisibleAsync();
        await Page.Locator("#movement-type").SelectOptionAsync("Count");
        await Page.Locator("#movement-qty").FillAsync("40");
        await Page.Locator("#movement-reason").FillAsync("Kiểm kê cuối ngày E2E");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.GetByText("Đã lưu phiếu kiểm kê và chênh lệch.")).ToBeVisibleAsync();
        await Expect(Page.GetByText("40 ml", new() { Exact = true })).ToBeVisibleAsync();
        await ChooseCombobox("recipe-product", Product);
        await Page.Locator("#recipe-qty").FillAsync("60");
        await Button("Lưu CT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu công thức món/tùy chọn.")).ToBeVisibleAsync();
        await Page.Locator("#recipe-target-type").SelectOptionAsync("OptionValue");
        await ChooseCombobox("recipe-product", "Topping kho E2E: Thêm sữa kho E2E");
        await Page.Locator("#recipe-qty").FillAsync("10");
        await Button("Lưu CT").ClickAsync();
        await Expect(Page.GetByText("Topping kho E2E: Thêm sữa kho E2E dùng 10 Sữa kho E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Hết món").First).ToBeVisibleAsync();

        await Navigate("/");
        var blockedProduct = Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product });
        await Expect(blockedProduct).ToContainTextAsync("Hết món");
        await Expect(blockedProduct).ToBeDisabledAsync();

        await Navigate("/settings");
        await Page.GetByText("Cho phép tồn âm").ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Navigate("/");
        var overrideProduct = Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product });
        await Expect(overrideProduct).ToContainTextAsync("Hết món");
        await Expect(overrideProduct).ToBeEnabledAsync();
    }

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
        await Page.SetViewportSizeAsync(390, 844);
        await Expect(Page.GetByText("HỦY MÓN", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Đã phục vụ", new() { Exact = true })).ToBeVisibleAsync();
        Assert.That(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"), Is.True,
            "Bảng bar/bếp không được tràn ngang ở viewport hẹp.");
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
        await Page.SetViewportSizeAsync(390, 844);
        await Expect(Page.Locator("#label-device-name")).ToHaveValueAsync("Quầy tem riêng");
        Assert.That(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"), Is.True,
            "Cấu hình máy in tem không được tràn ngang ở viewport hẹp.");
        await Expect(Page.Locator("#label-transport")).ToHaveValueAsync("TsplTcp");
        await Expect(Page.Locator("#label-height-mm")).ToHaveValueAsync("100");
        await Page.SetViewportSizeAsync(1440, 900);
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

    [Test]
    public async Task Open_bills_save_split_merge_reopen_and_restart_persist()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart("bill A");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Tăng số lượng", Exact = true }).ClickAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        await Button("Bill mới").ClickAsync();

        await AddToCart("bill B");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(2);

        var firstBill = Page.GetByTestId("open-bill").First;
        await firstBill.GetByRole(AriaRole.Button, new() { Name = "Chọn", Exact = true }).ClickAsync();
        await Page.Locator("#bill-split-0").FillAsync("1");
        await Button("Xem trước tách bill").ClickAsync();
        await Expect(Page.GetByText("Bill mới:", new() { Exact = false })).ToBeVisibleAsync();
        await Button("Xác nhận tách bill").ClickAsync();
        await Expect(Page.GetByText("Đã tách bill và lưu cả hai bill.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(3);

        await ChooseCombobox("bill-merge-target", 1);
        await Button("Xác nhận gộp bill").ClickAsync();
        await Expect(Page.GetByText("Đã gộp bill.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(2);
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/bills");
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(2);
        await Page.GetByTestId("open-bill").First.GetByRole(AriaRole.Button, new() { Name = "Chọn", Exact = true }).ClickAsync();
        await Button("Mở bill bán hàng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" }).GetByText(Product, new() { Exact = true }).First).ToBeVisibleAsync();
    }

    [Test]
    public async Task Checkout_locks_open_bill_and_back_releases_empty_payment_session()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        await AddToCart("lock bill");
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Button("100.000 ₫").ClickAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeEnabledAsync();
        await Button("Bill đang mở").ClickAsync();
        await Expect(Page.GetByText("Khóa thanh toán", new() { Exact = false }).First).ToBeVisibleAsync();
        await Expect(Button("Tiếp tục thanh toán")).ToBeVisibleAsync();
        await Button("Hủy phiên chưa có giao dịch").ClickAsync();
        await Expect(Page.GetByText("Đã hủy phiên chưa có giao dịch. Có thể sửa bill.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Mở bill bán hàng")).ToBeVisibleAsync();
        await Button("Mở bill bán hàng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" }).GetByText(Product, new() { Exact = true })).ToBeVisibleAsync();
    }

    private async Task CreateAreaAndTable(string areaName, string tableName, bool createArea = true)
    {
        if (createArea)
        {
            await Page.Locator("#new-area-name").FillAsync(areaName);
            await Button("Thêm khu vực").ClickAsync();
            await Expect(Page.GetByLabel("Tên khu vực").First).ToHaveValueAsync(areaName);
        }

        await ChooseCombobox("new-table-area", areaName);
        await Page.Locator("#new-table-name").FillAsync(tableName);
        await Button("Thêm bàn").ClickAsync();
        await Expect(Page.GetByLabel("Tên bàn").Last).ToHaveValueAsync(tableName);
    }

    private async Task CreateProductViaMenuThenReturnToSales()
    {
        await Navigate("/menu-management");
        await CreateProduct();
        await Navigate("/");
    }

    private async Task AddOptionAndAssignToProduct(string groupName, string valueName)
    {
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Nhóm tùy chọn" }).ClickAsync();
        await Page.Locator("button[data-target='menu-option-group-editor']").First.ClickAsync();
        var editor = Dialog("menu-option-group-editor");
        await Page.Locator("#option-group-label").FillAsync(groupName);
        await editor.Locator("input[id^='option-value-label-']").First.FillAsync(valueName);
        await editor.Locator("input[id^='option-value-price-']").First.FillAsync("5000");
        await Button(editor, "Lưu nhóm").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await Button("Sửa món " + Product).ClickAsync();
        await Page.GetByLabel("Chọn nhóm tùy chọn để thêm vào món", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-option-group-list [data-slot='combobox-item']").Filter(new() { HasText = groupName }).ClickAsync();
        await Button(Dialog("menu-product-editor"), "Lưu món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
    }

    private async Task AddConfiguredProductToCart(string note)
    {
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product }).ClickAsync();
        var config = Dialog("product-configurator");
        await config.Locator("button").Filter(new() { HasText = "Trân châu bếp" }).Or(config.Locator("button").Filter(new() { HasText = "L" })).ClickAsync();
        await Page.Locator("#config-note").FillAsync(note);
        await Button(config, "Thêm vào giỏ").ClickAsync();
        await Expect(config).ToBeHiddenAsync();
    }

    private static async Task WaitForFilesAsync(string folder, int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while ((!Directory.Exists(folder) || Directory.GetFiles(folder, "*.txt").Length < count) && DateTime.UtcNow < deadline)
            await Task.Delay(100);
        Assert.That(Directory.Exists(folder) ? Directory.GetFiles(folder, "*.txt").Length : 0, Is.GreaterThanOrEqualTo(count));
    }
}
