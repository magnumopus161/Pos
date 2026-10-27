using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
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
        await Page.Locator("#sales-service-location").ClickAsync();
        await Expect(Page.Locator("#sales-service-location-list [data-slot='combobox-item']").Filter(new() { HasText = "Bàn E2E 1" })).ToBeVisibleAsync();
        await Page.Keyboard.PressAsync("Escape");

        await CreateProductViaMenuThenReturnToSales();
        await ChooseCombobox("sales-service-location", "Sảnh E2E · Bàn E2E 1 · Trống");
        await AddToCart();
        await Navigate("/tables");
        await Expect(Page.GetByLabel("Trạng thái bàn").First).ToHaveValueAsync("Occupied");
    }

    [Test]
    public async Task Stale_takeaway_selection_keeps_cart_and_table_code_after_conflict()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sảnh xung đột", "Bàn xung đột");
        await CreateProductViaMenuThenReturnToSales();
        await ChooseCombobox("sales-service-location", "Sảnh xung đột · Bàn xung đột · Trống");
        await AddToCart();
        var store = new SqliteDiningTableStore(Path.Combine(App.DataDirectory, "pos.db3"));
        var table = (await store.TablesAsync()).Single();
        await store.SetTableStatusAsync(table.Id, DiningTableStatus.AwaitingPayment, "ORD-RACE", table.UpdatedAt);
        await ChooseCombobox("sales-service-location", "Mang đi");
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" })
            .GetByText("Bàn xung đột", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.Locator("#sales-service-location")).ToContainTextAsync("Bàn xung đột");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Xóa toàn bộ giỏ hàng" }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" })
            .GetByText("Bàn xung đột", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Button("Hoàn tất")).ToBeEnabledAsync();
        var saved = (await store.TablesAsync()).Single();
        Assert.That(saved.Status, Is.EqualTo(DiningTableStatus.AwaitingPayment));
        Assert.That(saved.CurrentOrderCode, Is.EqualTo("ORD-RACE"));
    }

    [Test]
    public async Task Switching_uncommitted_cart_tables_is_atomic_on_stale_target()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sảnh đổi bàn", "Bàn nguồn");
        await CreateAreaAndTable("Sảnh đổi bàn", "Bàn đích", createArea: false);
        await CreateAreaAndTable("Sảnh đổi bàn", "Bàn khác", createArea: false);
        await CreateProductViaMenuThenReturnToSales();
        await ChooseCombobox("sales-service-location", "Sảnh đổi bàn · Bàn nguồn · Trống");
        await AddToCart();
        var store = new SqliteDiningTableStore(Path.Combine(App.DataDirectory, "pos.db3"));
        var target = (await store.TablesAsync()).Single(t => t.Name == "Bàn đích");
        await store.SetTableStatusAsync(target.Id, DiningTableStatus.Occupied, "OTHER", target.UpdatedAt);
        await ChooseCombobox("sales-service-location", "Sảnh đổi bàn · Bàn đích · Trống");
        var afterConflict = await store.TablesAsync();
        Assert.That(afterConflict.Single(t => t.Name == "Bàn nguồn").Status, Is.EqualTo(DiningTableStatus.Occupied));
        Assert.That(afterConflict.Single(t => t.Name == "Bàn đích").CurrentOrderCode, Is.EqualTo("OTHER"));
        await Expect(Page.Locator("#sales-service-location")).ToContainTextAsync("Bàn nguồn");
        await ChooseCombobox("sales-service-location", "Sảnh đổi bàn · Bàn khác · Trống");
        await Expect(Page.Locator("#sales-service-location")).ToContainTextAsync("Bàn khác · Đang phục vụ");
        var switched = await store.TablesAsync();
        Assert.That(switched.Single(t => t.Name == "Bàn nguồn").Status, Is.EqualTo(DiningTableStatus.Available));
        Assert.That(switched.Single(t => t.Name == "Bàn khác").Status, Is.EqualTo(DiningTableStatus.Occupied));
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
    public async Task Checkout_refuses_table_reassigned_after_cart_selection()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sảnh checkout conflict", "Bàn checkout conflict");
        await CreateProductViaMenuThenReturnToSales();
        await ChooseCombobox("sales-service-location", "Sảnh checkout conflict · Bàn checkout conflict · Trống");
        await AddToCart();
        var store = new SqliteDiningTableStore(Path.Combine(App.DataDirectory, "pos.db3"));
        var observed = (await store.TablesAsync()).Single();
        await store.SetTableStatusAsync(observed.Id, DiningTableStatus.Occupied, "OTHER", observed.UpdatedAt);
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "Không mở được thanh toán" })).ToBeVisibleAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        var persisted = (await store.TablesAsync()).Single();
        Assert.That(persisted.Status, Is.EqualTo(DiningTableStatus.Occupied));
        Assert.That(persisted.CurrentOrderCode, Is.EqualTo("OTHER"));
    }

    [Test]
    public async Task Paid_checkout_keeps_table_conflict_visible_without_reversing_payment()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sảnh sau trả tiền", "Bàn sau trả tiền");
        await CreateProductViaMenuThenReturnToSales();
        await ChooseCombobox("sales-service-location", "Sảnh sau trả tiền · Bàn sau trả tiền · Trống");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        var store = new SqliteDiningTableStore(Path.Combine(App.DataDirectory, "pos.db3"));
        var table = (await store.TablesAsync()).Single();
        Assert.That(table.CurrentOrderCode, Is.EqualTo(code));
        await store.SetTableStatusAsync(table.Id, DiningTableStatus.Occupied, code, table.UpdatedAt);
        await Button("100.000 ₫").ClickAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã lưu thanh toán; không cập nhật được trạng thái bàn.", new() { Exact = false })).ToBeVisibleAsync();
        var postPayment = (await store.TablesAsync()).Single();
        Assert.That(postPayment.Status, Is.EqualTo(DiningTableStatus.Occupied));
        var paid = (await new SqliteOrderStore(Path.Combine(App.DataDirectory, "pos.db3"))
            .ByDateAsync(DateOnly.FromDateTime(DateTime.Today))).Single(item => item.Code == code);
        Assert.That(paid.Status, Is.EqualTo(OrderStatus.Paid));
        Assert.That(paid.DiningTableSnapshot?.TableId, Is.EqualTo(table.Id));
    }

    [Test]
    public async Task Dining_table_checkout_transitions_and_takeaway_flow_persist()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sảnh thanh toán E2E", "Bàn TT E2E");
        await CreateProductViaMenuThenReturnToSales();
        await ChooseCombobox("sales-service-location", "Sảnh thanh toán E2E · Bàn TT E2E · Trống");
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
        var retained = (await new Pos.Data.SqliteDiningTableStore(Path.Combine(App.DataDirectory, "pos.db3")).TablesAsync()).Single();
        Assert.That(retained.CurrentOrderCode, Is.Not.Null.And.Not.Empty, "Paid checkout must retain the table's order link.");
        await Page.GetByLabel("Trạng thái bàn").First.SelectOptionAsync("Available");
        await Page.GetByLabel("Tên bàn").First.Locator("xpath=..").GetByRole(AriaRole.Button, new() { Name = "Lưu", Exact = true }).ClickAsync();
        Assert.That((await new Pos.Data.SqliteDiningTableStore(Path.Combine(App.DataDirectory, "pos.db3")).TablesAsync()).Single().Status,
            Is.EqualTo(DiningTableStatus.NeedsCleaning), "A management save must not erase a paid table's order link.");
        await Expect(Page.GetByLabel("Trạng thái bàn").First).ToHaveValueAsync("NeedsCleaning");
        var paidTableName = Page.GetByLabel("Tên bàn").First;
        await paidTableName.FillAsync("Bàn TT sau thanh toán");
        await paidTableName.Locator("xpath=..").GetByRole(AriaRole.Button, new() { Name = "Lưu", Exact = true }).ClickAsync();
        await Expect(Page.GetByLabel("Tên bàn").First).ToHaveValueAsync("Bàn TT sau thanh toán");
        await Expect(Page.GetByLabel("Trạng thái bàn").First).ToHaveValueAsync("NeedsCleaning");
        Assert.That((await new Pos.Data.SqliteDiningTableStore(Path.Combine(App.DataDirectory, "pos.db3")).TablesAsync()).Single().CurrentOrderCode,
            Is.EqualTo(retained.CurrentOrderCode), "A management edit must preserve the paid order link.");
        await Page.GetByLabel("Tên bàn").First.Locator("xpath=..").GetByRole(AriaRole.Button, new() { Name = "Lưu trữ", Exact = true }).ClickAsync();
        await Expect(Page.GetByLabel("Trạng thái bàn").First).ToHaveValueAsync("NeedsCleaning");
        await Navigate("/bills");
        await Expect(Page.GetByText("Chưa có bill đang mở", new() { Exact = true })).ToBeVisibleAsync();

        await Navigate("/");
        await Page.Locator("#sales-service-location").ClickAsync();
        await Expect(Page.Locator("#sales-service-location-list [data-slot='combobox-item']").Filter(new() { HasText = "Bàn TT sau thanh toán" })).ToHaveCountAsync(0);
        await Page.Keyboard.PressAsync("Escape");
        await AddToCart("mang đi");
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" }).GetByText("Mang đi", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Hoàn tất")).ToBeEnabledAsync();
    }

    [Test]
    public async Task Transfer_table_moves_open_cart_to_available_target_table()
    {
        await Start("open-shift", "/tables");
        await ObserveAsync("US02-01: tạo khu vực và hai bàn A/B để minh họa chuyển bàn");
        await CreateAreaAndTable("Tầng E2E", "Bàn A E2E");
        await CreateAreaAndTable("Tầng E2E", "Bàn B E2E", createArea: false);
        await ObserveAsync("Tạo món rồi quay lại màn bán hàng");
        await CreateProductViaMenuThenReturnToSales();
        await ObserveAsync("Chọn Bàn A và thêm món vào bill đang mở");
        await ChooseCombobox("sales-service-location", "Tầng E2E · Bàn A E2E · Trống");
        await AddToCart();

        await ObserveAsync("Mở Chuyển bàn, chọn Bàn B làm bàn đích");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Chuyển bàn" }).First.ClickAsync();
        await ChooseCombobox("transfer-target-table", "Tầng E2E · Bàn B E2E");
        await Button(Dialog("transfer-table"), "Chuyển bàn").ClickAsync();

        await ObserveAsync("Xác nhận bill đã chuyển từ Bàn A sang Bàn B");
        await Expect(Page.GetByText("Đã chuyển từ Bàn A E2E sang Bàn B E2E.")).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bàn B E2E", new() { Exact = false }).First).ToBeVisibleAsync();
    }

    [Test]
    public async Task Split_and_merge_recalculate_discount_vat_and_totals()
    {
        await Start();
        await ObserveAsync("US02-01: tạo món và mở bill có 2 số lượng để tách bill");
        await CreateProduct();
        await Navigate("/");
        await AddToCart("chia đôi");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Tăng số lượng", Exact = true }).ClickAsync();
        await ObserveAsync("Áp giảm giá 10% để kiểm tách/gộp vẫn giữ đúng tổng tiền, VAT và discount");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Giảm giá & khuyến mãi", Exact = true }).ClickAsync();
        await Page.Locator("#discount-reason").FillAsync("E2E chia bill");
        await Button(Dialog("discounts-promotions"), "Giảm 10%").ClickAsync();
        await Button(Dialog("discounts-promotions"), "Đóng").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Complementary, new() { Name = "Current Order Cart" }).GetByText("97.200 ₫", new() { Exact = true })).ToBeVisibleAsync();

        await ObserveAsync("Mở Bill đang mở và nhập số lượng 1 để tách sang bill mới");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        await Page.Locator("#bill-split-0").FillAsync("1");
        await Button("Xem trước tách bill").ClickAsync();
        await ObserveAsync("Preview tách bill: bill gốc và bill mới đều 48.600 ₫");
        await Expect(Page.GetByText("Bill gốc: 48.600 ₫ · Bill mới: 48.600 ₫", new() { Exact = false })).ToBeVisibleAsync();
        await Button("Xác nhận tách bill").ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(2);
        await ObserveAsync("Gộp bill mới về bill gốc");
        await ChooseCombobox("bill-merge-target", 1);
        await Button("Xác nhận gộp bill").ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        await ObserveAsync("Sau gộp, tổng tiền quay lại 97.200 ₫");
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
        await new SqliteKitchenTicketStore(Path.Combine(App.DataDirectory, "pos.db3")).SaveStationAsync(
            KitchenStation.Create("Bar E2E", ["Trà E2E"], isDefault: true));
        await Navigate("/tables");
        await CreateAreaAndTable("Khu bếp E2E", "Bàn bếp E2E");

        await Navigate("/");
        await ChooseCombobox("sales-service-location", "Khu bếp E2E · Bàn bếp E2E · Trống");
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

        await Page.GetByLabel("Tìm khách hàng").FillAsync("không tồn tại");
        await Expect(Page.GetByText("Không tìm thấy khách hàng phù hợp.", new() { Exact = false })).ToBeVisibleAsync();
        await Button("Xóa bộ lọc").ClickAsync();
        await Expect(Page.GetByLabel("Số điện thoại khách hàng").First).ToHaveValueAsync(phone);

        await Button("Lịch sử").ClickAsync();
        await Expect(Dialog("customer-history-page")).ToBeVisibleAsync();
        await Dialog("customer-history-page").Locator("[data-slot='dialog-close']").First.ClickAsync();
        await Button("Lưu trữ").ClickAsync();
        await Expect(Page.GetByLabel("Số điện thoại khách hàng")).ToHaveCountAsync(0);
        await Page.GetByLabel("Lọc theo trạng thái khách hàng").SelectOptionAsync("inactive");
        await Expect(Page.GetByLabel("Số điện thoại khách hàng").First).ToHaveValueAsync(phone);
        await Button("Khôi phục").ClickAsync();
        await Page.GetByLabel("Lọc theo trạng thái khách hàng").SelectOptionAsync("active");
        await Expect(Page.GetByLabel("Số điện thoại khách hàng").First).ToHaveValueAsync(phone);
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
    public async Task Disabled_customer_module_hides_navigation_sales_lookup_and_direct_route_across_restart()
    {
        await Start(route: "/settings");
        await Page.GetByText("Bật khách hàng").ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.")).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Khách hàng", Exact = true })).ToHaveCountAsync(0);

        await Navigate("/");
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Khách hàng", Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thành viên" })).ToHaveCountAsync(0);
        await Navigate("/customers");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Khách hàng", Exact = true })).ToHaveCountAsync(0);

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Khách hàng", Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Thành viên" })).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Disabled_inventory_module_hides_navigation_and_direct_route_across_restart()
    {
        await Start(route: "/settings");
        var inventorySwitch = Page.Locator("[data-slot='field']").Filter(new() { HasText = "Bật kho nguyên liệu" }).Locator("input[role='switch']");
        if (await inventorySwitch.IsCheckedAsync()) await inventorySwitch.ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.")).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Kho", Exact = true })).ToHaveCountAsync(0);

        await Navigate("/inventory");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Kho nguyên liệu", Exact = true })).ToHaveCountAsync(0);
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Kho", Exact = true })).ToHaveCountAsync(0);
        await Navigate("/inventory");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Kho nguyên liệu", Exact = true })).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Ingredient_group_entity_is_selectable_unique_and_persists_across_restart()
    {
        await Start(route: "/settings");
        var inventorySwitch = Page.Locator("[data-slot='field']").Filter(new() { HasText = "Bật kho nguyên liệu" }).Locator("input[role='switch']");
        if (!await inventorySwitch.IsCheckedAsync()) await inventorySwitch.ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-name")).ToBeVisibleAsync();
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var groupName = $"Sữa E2E {suffix}";
        var ingredientName = $"Sữa nhóm E2E {suffix}";
        await Page.Locator("#ingredient-group-name").FillAsync(groupName);
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByText(groupName, new() { Exact = true }).First).ToBeVisibleAsync();
        await Page.Locator("#ingredient-group-name").FillAsync($" {groupName.ToUpperInvariant()} ");
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByText("đã tồn tại", new() { Exact = false })).ToBeVisibleAsync();
        await Page.Locator("#ingredient-name").FillAsync(ingredientName);
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await ChooseCombobox("ingredient-group", groupName);
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText($"Nhóm {groupName}", new() { Exact = false })).ToBeVisibleAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/inventory");
        await Expect(Page.GetByText(groupName, new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText($"Nhóm {groupName}", new() { Exact = false })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Inventory_movement_double_submit_is_idempotent_and_retry_does_not_duplicate_stock()
    {
        await Start(route: "/settings");
        var inventorySwitch = Page.Locator("[data-slot='field']").Filter(new() { HasText = "Bật kho nguyên liệu" }).Locator("input[role='switch']");
        if (!await inventorySwitch.IsCheckedAsync()) await inventorySwitch.ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-name")).ToBeVisibleAsync();
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var groupName = $"Nhóm idempotent {suffix}";
        var ingredientName = $"Nguyên liệu idempotent E2E {suffix}";
        var reason = $"Retry idempotent E2E {suffix}";
        await Page.Locator("#ingredient-group-name").FillAsync(groupName);
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByText(groupName, new() { Exact = true }).First).ToBeVisibleAsync();
        await Page.Locator("#ingredient-name").FillAsync(ingredientName);
        await Page.Locator("#ingredient-unit").FillAsync("g");
        await ChooseCombobox("ingredient-group", groupName);
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText(ingredientName, new() { Exact = false }).First).ToBeVisibleAsync();
        await Page.Locator("#movement-type").SelectOptionAsync("Adjust");
        await Page.Locator("#movement-qty").FillAsync("100");
        await Page.Locator("#movement-reason").FillAsync(reason);
        var save = Button("Lưu phiếu");
        await Task.WhenAll(save.ClickAsync(), save.ClickAsync());
        await Expect(Page.GetByText("100 g", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText(reason, new() { Exact = false })).ToHaveCountAsync(1);
        await Page.ReloadAsync();
        await Expect(Page.GetByText("100 g", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText(reason, new() { Exact = false })).ToHaveCountAsync(1);

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/inventory");
        await Expect(Page.GetByText(ingredientName, new() { Exact = false }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText("100 g", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText(reason, new() { Exact = false })).ToHaveCountAsync(1);
    }

    [Test]
    public async Task Inventory_optional_cards_follow_feature_toggles_and_dependencies()
    {
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await DisableFeature("Bật NCC & nhập hàng");
        await DisableFeature("Bật công thức trừ kho");
        await DisableFeature("Bật cảnh báo hết món");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();

        await Navigate("/inventory");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Kho nguyên liệu", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Nhà cung cấp & nhập hàng", new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByText("Công thức món", new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByText("Cảnh báo & giá vốn", new() { Exact = true })).ToHaveCountAsync(0);

    }

    [Test]
    public async Task Inventory_supplier_filters_paging_restore_and_pending_search_reset_are_consistent()
    {
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật NCC & nhập hàng");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-name")).ToBeVisibleAsync();

        var suffix = Guid.NewGuid().ToString("N")[..6];
        for (var index = 1; index <= 11; index++)
        {
            await Page.Locator("#supplier-name").FillAsync($"NCC phân trang {suffix} {index:00}");
            await Page.Locator("#supplier-phone").FillAsync($"0908{index:000000}");
            await Page.Locator("#supplier-email").FillAsync($"ncc-{suffix}-{index:00}@example.test");
            await Button("Thêm NCC").ClickAsync();
            await Expect(Page.Locator("#supplier-name")).ToHaveValueAsync("");
        }

        var card = Page.Locator("[data-slot='card']").Filter(new() { HasText = "Nhà cung cấp & nhập hàng" });
        await Expect(card.GetByText("Hiển thị 10 trên tổng số 11 nhà cung cấp", new() { Exact = true })).ToBeVisibleAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = "Sau", Exact = true }).ClickAsync();
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "2 / 2", Exact = true })).ToBeVisibleAsync();

        await Page.GetByLabel("Tìm nhà cung cấp").FillAsync("không tồn tại");
        await card.GetByRole(AriaRole.Button, new() { Name = "Xóa bộ lọc", Exact = true }).ClickAsync();
        await Task.Delay(350);
        await Expect(Page.GetByLabel("Tìm nhà cung cấp")).ToHaveValueAsync("");
        await Expect(Page.GetByLabel("Lọc trạng thái nhà cung cấp")).ToHaveValueAsync("all");
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "1 / 2", Exact = true })).ToBeVisibleAsync();
        await Expect(card.GetByText("Hiển thị 10 trên tổng số 11 nhà cung cấp", new() { Exact = true })).ToBeVisibleAsync();

        var supplierName = $"NCC phân trang {suffix} 01";
        await card.GetByRole(AriaRole.Button, new() { Name = $"Lưu trữ nhà cung cấp {supplierName}", Exact = true }).ClickAsync();
        await Expect(Page.GetByLabel("Lọc trạng thái nhà cung cấp")).ToHaveValueAsync("all");
        var archivedSupplierRow = card.Locator("div.rounded-md.border").Filter(new() { HasText = supplierName });
        await Expect(archivedSupplierRow.Locator("strong")).ToBeVisibleAsync();
        await Expect(archivedSupplierRow.Locator("[data-slot='badge']")).ToHaveTextAsync("Đã lưu trữ");
        var restoreSupplier = card.GetByRole(AriaRole.Button, new() { Name = "Khôi phục", Exact = true });
        await Expect(restoreSupplier.Locator("svg path")).ToHaveCountAsync(3);
        await restoreSupplier.ClickAsync();
        await Expect(archivedSupplierRow.Locator("[data-slot='badge']")).ToHaveTextAsync("Đang hoạt động");
        await Expect(Page.GetByLabel("Lọc trạng thái nhà cung cấp")).ToHaveValueAsync("all");
        await Expect(card.GetByText("Hiển thị 10 trên tổng số 11 nhà cung cấp", new() { Exact = true })).ToBeVisibleAsync();

        await Page.SetViewportSizeAsync(390, 844);
        Assert.That(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"), Is.True,
            "Bộ lọc và pagination nhà cung cấp không được tràn ngang ở viewport hẹp.");
    }

    [Test]
    public async Task Inventory_recipe_grouped_editor_duplicate_filters_and_pending_search_reset_are_consistent()
    {
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await Button("Lưu tính năng").ClickAsync();
        await DismissToasts();
        await Navigate("/menu-management");
        await CreateProduct();
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var variantNames = Enumerable.Range(1, 10).Select(index => $"Cỡ {suffix} {index:00}").ToArray();
        await AddOptionsAndAssignToProduct($"Nhóm cỡ {suffix}", variantNames);
        await Navigate("/inventory");
        await Expect(Page.Locator("#ingredient-name")).ToBeVisibleAsync();


        var ingredientNames = new[] { $"NL công thức {suffix} 01", $"NL công thức {suffix} 02" };
        foreach (var name in ingredientNames)
        {
            await Page.Locator("#ingredient-name").FillAsync(name);
            await Page.Locator("#ingredient-unit").FillAsync("g");
            await Button("Thêm").ClickAsync();
            await Expect(Page.Locator("#ingredient-name")).ToHaveValueAsync("");
        }

        var card = Page.Locator("[data-slot='card']").Filter(new() { HasText = "Công thức món" });
        await ChooseCombobox("recipe-product", Product);
        await ChooseCombobox("recipe-ingredient", ingredientNames[0]);
        await Page.Locator("#recipe-qty").FillAsync("10");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Expect(card.GetByText("1 nguyên liệu chưa lưu", new() { Exact = true })).ToBeVisibleAsync();

        await ChooseCombobox("recipe-ingredient", ingredientNames[0]);
        await Page.Locator("#recipe-qty").FillAsync("99");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Expect(card.GetByText("Nguyên liệu này đã có trong công thức.", new() { Exact = true })).ToBeVisibleAsync();

        await ChooseCombobox("recipe-ingredient", ingredientNames[1]);
        await Page.Locator("#recipe-qty").FillAsync("20");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Expect(card.GetByText("2 nguyên liệu chưa lưu", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Lưu công thức").ClickAsync();
        await Expect(Button("Lưu công thức")).ToBeDisabledAsync();
        await Expect(card.GetByText("2 nguyên liệu", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(card.GetByText("Hiển thị 1 trên tổng số 1 công thức món", new() { Exact = true })).ToBeVisibleAsync();

        await card.GetByRole(AriaRole.Button, new() { Name = $"Sửa công thức {Product}", Exact = true }).ClickAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = $"Sửa {ingredientNames[0]} trong công thức", Exact = true }).ClickAsync();
        await Page.Locator("#recipe-qty").FillAsync("25");
        await Button("Cập nhật").ClickAsync();
        await Page.ReloadAsync();
        await Expect(card.GetByText($"{ingredientNames[0]} · 25 g", new() { Exact = true })).ToBeVisibleAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = $"Sửa công thức {Product}", Exact = true }).ClickAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = $"Sửa {ingredientNames[0]} trong công thức", Exact = true }).ClickAsync();
        await Page.Locator("#recipe-qty").FillAsync("10");
        await Button("Cập nhật").ClickAsync();
        await Page.ReloadAsync();
        await Expect(card.GetByText($"{ingredientNames[0]} · 10 g", new() { Exact = true })).ToBeVisibleAsync();

        foreach (var variantName in variantNames)
        {
            await Page.Locator("#recipe-target-type").SelectOptionAsync("ProductVariant");
            await ChooseCombobox("recipe-product", Product);
            await ChooseCombobox("recipe-variant", $"Nhóm cỡ {suffix}: {variantName}");
            await ChooseCombobox("recipe-ingredient", ingredientNames[0]);
            await Page.Locator("#recipe-qty").FillAsync("10");
            await Button("Thêm nguyên liệu").ClickAsync();
            await Button("Lưu công thức").ClickAsync();
        }
        await Expect(card.GetByText("Hiển thị 10 trên tổng số 11 công thức món", new() { Exact = true })).ToBeVisibleAsync();
        await Button(card, "Sau").ClickAsync();
        await Expect(card.GetByRole(AriaRole.Button, new() { Name = "2 / 2", Exact = true })).ToBeVisibleAsync();
        await Button(card, "Trước").ClickAsync(new() { Force = true });

        await Page.GetByLabel("Tìm công thức").FillAsync("không tồn tại");
        await card.GetByRole(AriaRole.Button, new() { Name = "Xóa bộ lọc", Exact = true }).ClickAsync();
        await Task.Delay(350);
        await Expect(Page.GetByLabel("Tìm công thức")).ToHaveValueAsync("");
        await Expect(Page.GetByLabel("Lọc loại công thức")).ToHaveValueAsync("all");
        await ChooseCombobox("recipe-filter-ingredient", ingredientNames[0]);
        await Expect(card.GetByText("Hiển thị 10 trên tổng số 11 công thức món", new() { Exact = true })).ToBeVisibleAsync();
        await card.GetByRole(AriaRole.Button, new() { Name = "Xóa bộ lọc", Exact = true }).ClickAsync();
        await Page.SetViewportSizeAsync(390, 844);
        Assert.That(await Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth"), Is.True,
            "Trình soạn và danh sách công thức không được tràn ngang ở viewport hẹp.");

        await card.GetByRole(AriaRole.Button, new() { Name = $"Xóa công thức {Product}", Exact = true }).ClickAsync();
        var deleteDialog = Page.Locator("#recipe-group-delete");
        await Expect(deleteDialog.GetByText("Xóa toàn bộ công thức?", new() { Exact = true })).ToBeVisibleAsync();
        await deleteDialog.GetByRole(AriaRole.Button, new() { Name = "Xóa công thức", Exact = true }).ClickAsync();
        await Expect(deleteDialog).ToBeHiddenAsync();
        await Expect(card.GetByText("Hiển thị 10 trên tổng số 10 công thức món", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Customer_list_search_filters_and_paging_follow_management_pattern()
    {
        await Start();
        await Navigate("/customers");
        var suffix = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString()[^4..];
        for (var index = 1; index <= 11; index++)
        {
            await Page.Locator("#new-customer-name").FillAsync($"Khách phân trang {index:00}");
            await Page.Locator("#new-customer-phone").FillAsync($"09{suffix}{index:0000}");
            await Button("Thêm khách").ClickAsync();
            await Expect(Page.Locator("#new-customer-phone")).ToHaveValueAsync("");
        }

        await Expect(Page.GetByText("Hiển thị 10 trên tổng số 11 khách hàng", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Sau").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "2 / 2", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Số điện thoại khách hàng")).ToHaveCountAsync(1);
        await Button("Trước").ClickAsync(new() { Force = true });

        await Page.GetByLabel("Tìm khách hàng").FillAsync("Khách phân trang 11");
        await Expect(Page.GetByLabel("Số điện thoại khách hàng")).ToHaveCountAsync(1);
        await Expect(Page.GetByText("Hiển thị 1 trên tổng số 1 khách hàng", new() { Exact = true })).ToBeVisibleAsync();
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
        await Expect(Page.Locator("body")).ToContainTextAsync("Đã lưu cấu hình loyalty.");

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
        await Page.GetByRole(AriaRole.Button, new() { Name = "Giảm giá & khuyến mãi", Exact = true }).ClickAsync();
        var discounts = Dialog("discounts-promotions");
        await Expect(discounts).ToContainTextAsync("Khả dụng: 7 điểm");
        await Page.Locator("#loyalty-points").FillAsync("7");
        await Page.Locator("#loyalty-points").PressAsync("Tab"); // library Input commits on change/blur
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
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "In tem ly", Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "In tem " + Product, Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "In lại tem " + Product, Exact = true })).ToHaveCountAsync(0);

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
        Assert.That(preview, Does.Contain(Product).And.Contain("+ Size tem: L").And.Contain("Ghi chú: 50% đường").And.Contain("Bàn: Tại chỗ"));
        Assert.That(preview, Does.Match(@"\d{2}:\d{2} \d{2}/\d{2}"));
        Assert.That(preview, Does.Not.Contain("HÓA ĐƠN").And.Not.Contain("Thanh toán").And.Not.Contain("VAT"));
    }

    [Test]
    public async Task Optional_inventory_recipe_purchasing_and_stock_alerts_can_be_enabled_and_drive_out_of_stock_badge()
    {
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await EnableFeature("Bật NCC & nhập hàng");
        await EnableFeature("Bật cảnh báo hết món");
        await EnableFeature("Chặn nhân viên bán món hết hàng");
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.")).ToBeVisibleAsync();

        await Navigate("/menu-management");
        await CreateProduct();
        await AddOptionAndAssignToProduct("Size kho E2E", "Lớn kho E2E");
        await Navigate("/inventory");
        await Page.Locator("#ingredient-name").FillAsync("Sữa kho E2E");
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await Page.Locator("#ingredient-min").FillAsync("100");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nguyên liệu.")).ToBeVisibleAsync();
        await Page.Locator("div.rounded-md.border").Filter(new() { HasText = "Sữa kho E2E" }).GetByRole(AriaRole.Button, new() { Name = "Sửa", Exact = true }).ClickAsync();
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
        await Button("Thêm nguyên liệu").ClickAsync();
        await Button("Lưu công thức").ClickAsync();
        await Expect(Page.GetByText("Đã lưu toàn bộ công thức món/biến thể.")).ToBeVisibleAsync();
        await Page.Locator("#recipe-target-type").SelectOptionAsync("ProductVariant");
        await ChooseCombobox("recipe-product", Product);
        await ChooseCombobox("recipe-variant", "Size kho E2E: Lớn kho E2E");
        await Page.Locator("#recipe-qty").FillAsync("10");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Button("Lưu công thức").ClickAsync();
        var recipeEditor = Page.GetByLabel("Trình soạn công thức");
        await Expect(recipeEditor.GetByText($"{Product} · Size kho E2E: Lớn kho E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Sữa kho E2E · 10 ml", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.GetByText("Hết món").First).ToBeVisibleAsync();

        await Navigate("/");
        var blockedProduct = Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product });
        await Expect(blockedProduct).ToContainTextAsync("Kiểm tra khi chọn");
        await Expect(blockedProduct).ToBeEnabledAsync();

        await Navigate("/settings");
        await Page.GetByText("Cho quản lý duyệt bán vượt tồn").ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Navigate("/");
        var overrideProduct = Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product });
        await Expect(overrideProduct).ToContainTextAsync("Kiểm tra khi chọn");
        await Expect(overrideProduct).ToBeEnabledAsync();
    }

    [Test]
    public async Task Stock_threshold_paid_sale_and_disabled_warning_preserve_ledger_and_hard_block()
    {
        const string product = "Bánh ngưỡng US11 E2E";
        const string ingredient = "Bột ngưỡng US11 E2E";
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await EnableFeature("Bật cảnh báo hết món");
        await EnableFeature("Chặn nhân viên bán món hết hàng");
        await Button("Lưu tính năng").ClickAsync();
        await Navigate("/menu-management");
        await CreateProduct(product, "10000");
        await Navigate("/inventory");
        await Page.Locator("#ingredient-group-name").FillAsync("Nhóm ngưỡng US11 E2E");
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Strong).Filter(new() { HasText = "Nhóm ngưỡng US11 E2E" })).ToBeVisibleAsync();
        await Page.Locator("#ingredient-name").FillAsync(ingredient);
        await Page.Locator("#ingredient-unit").FillAsync("g");
        await ChooseCombobox("ingredient-group", "Nhóm ngưỡng US11 E2E");
        await Page.Locator("#ingredient-min").FillAsync("10");
        await Button("Thêm").ClickAsync();
        await ChooseCombobox("movement-ingredient", ingredient);
        await Page.Locator("#movement-type").SelectOptionAsync("Count");
        await Page.Locator("#movement-qty").FillAsync("20");
        await Page.Locator("#movement-reason").FillAsync("UAT-US11 mức 20");
        await Button("Lưu phiếu").ClickAsync();
        await ChooseCombobox("recipe-product", product);
        await ChooseCombobox("recipe-ingredient", ingredient);
        await Page.Locator("#recipe-qty").FillAsync("2");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Button("Lưu công thức").ClickAsync();
        await Navigate("/");
        var tile = Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = product });
        await Expect(tile).Not.ToContainTextAsync("Hết món");
        await tile.ClickAsync();
        await Button(Dialog("product-configurator"), "Thêm vào giỏ").ClickAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var paidCode = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await PayCash();
        var database = Path.Combine(App.DataDirectory, "pos.db3");
        var paidOrder = (await new SqliteOrderStore(database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today)))
            .Single(item => item.Code == paidCode);
        Assert.That(paidOrder.Status, Is.EqualTo(OrderStatus.Paid));
        Assert.That(paidOrder.Method, Is.EqualTo(PaymentMethod.Cash));
        await Navigate("/inventory");
        await Expect(Page.GetByText("18 g", new() { Exact = true })).ToBeVisibleAsync();
        var store = new SqliteInventoryStore(database);
        var movements = (await store.MovementsAsync()).Where(m => m.Type == InventoryMovementType.Sale && m.ReferenceId == paidCode).ToArray();
        Assert.That(movements, Has.Length.EqualTo(1));
        Assert.That(movements[0].QuantityDelta, Is.EqualTo(-2m));
        Assert.That(movements[0].ActorId, Is.EqualTo(paidOrder.CashierId));
        await Navigate("/settings");
        await Navigate("/inventory");
        await ChooseCombobox("movement-ingredient", ingredient);
        await Page.Locator("#movement-type").SelectOptionAsync("Count");
        await Page.Locator("#movement-qty").FillAsync("10");
        await Page.Locator("#movement-reason").FillAsync("UAT-US11 mức 10");
        await Button("Lưu phiếu").ClickAsync();
        await Navigate("/");
        await Expect(tile).ToContainTextAsync("Sắp hết");
        await Navigate("/inventory");
        await ChooseCombobox("movement-ingredient", ingredient);
        await Page.Locator("#movement-type").SelectOptionAsync("Count");
        await Page.Locator("#movement-qty").FillAsync("1");
        await Page.Locator("#movement-reason").FillAsync("UAT-US11 mức 1");
        await Button("Lưu phiếu").ClickAsync();
        await Navigate("/");
        await Expect(tile).ToContainTextAsync("Hết món");
        await Expect(tile).ToBeDisabledAsync();
        await Navigate("/settings");
        var hardBlock = Page.Locator("[data-slot='field']").Filter(new() { HasText = "Chặn nhân viên bán món hết hàng" }).Locator("input[role='switch']");
        await hardBlock.ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Navigate("/");
        await Expect(tile).ToBeEnabledAsync();
        await tile.ClickAsync();
        var configurator = Dialog("product-configurator");
        await Button(configurator, "Thêm vào giỏ").ClickAsync();
        await Expect(configurator.GetByText("Không đủ tồn kho để thêm vào giỏ", new() { Exact = false })).ToBeVisibleAsync();
        Assert.That((await store.MovementsAsync()).Count(m => m.Type == InventoryMovementType.Sale), Is.EqualTo(1));
        await Navigate("/settings");
        var warning = Page.Locator("[data-slot='field']").Filter(new() { HasText = "Bật cảnh báo hết món" }).Locator("input[role='switch']");
        await warning.ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Navigate("/");
        await Expect(tile).Not.ToContainTextAsync("Hết món");
        await Navigate("/inventory");
        await Expect(Page.GetByText("1 g", new() { Exact = true })).ToBeVisibleAsync();
        Assert.That((await store.MovementsAsync()).Count(m => m.Type == InventoryMovementType.Sale), Is.EqualTo(1));
        await Navigate("/settings");
        await warning.ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Navigate("/");
        await Expect(tile).ToContainTextAsync("Hết món");
        await Expect(tile).ToBeEnabledAsync(); // The separately disabled hard-block toggle stays disabled.
    }

    [Test]
    public async Task Stock_override_requires_permission_is_idempotent_and_persists_offline_restart()
    {
        const string product = "Bánh US11 E2E";
        const string ingredient = "Bột US11 E2E";
        const string cashier = "cashier-us11-e2e";

        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await EnableFeature("Bật cảnh báo hết món");
        await EnableFeature("Chặn nhân viên bán món hết hàng");
        await EnableFeature("Cho quản lý duyệt bán vượt tồn");
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.")).ToBeVisibleAsync();

        await Navigate("/menu-management");
        await CreateProduct(product, "10000");
        await Navigate("/inventory");
        await Page.Locator("#ingredient-group-name").FillAsync("Nhóm US11 E2E");
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Strong).Filter(new() { HasText = "Nhóm US11 E2E" })).ToBeVisibleAsync();
        await Page.Locator("#ingredient-name").FillAsync(ingredient);
        await Page.Locator("#ingredient-unit").FillAsync("g");
        await ChooseCombobox("ingredient-group", "Nhóm US11 E2E");
        await Page.Locator("#ingredient-min").FillAsync("10");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nguyên liệu.")).ToBeVisibleAsync();
        await ChooseCombobox("movement-ingredient", ingredient);
        await Page.Locator("#movement-type").SelectOptionAsync("Count");
        await Page.Locator("#movement-qty").FillAsync("1");
        await Page.Locator("#movement-reason").FillAsync("UAT-US11 mức 1 E2E");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.GetByText("1 g", new() { Exact = true })).ToBeVisibleAsync();
        await ChooseCombobox("recipe-product", product);
        await ChooseCombobox("recipe-ingredient", ingredient);
        await Page.Locator("#recipe-qty").FillAsync("2");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Button("Lưu công thức").ClickAsync();
        await Expect(Page.GetByText("Đã lưu toàn bộ công thức món/biến thể.")).ToBeVisibleAsync();
        await Expect(Page.GetByText(product, new() { Exact = true }).Last).ToBeVisibleAsync();
        await Expect(Page.GetByText("Hết món", new() { Exact = true }).Last).ToBeVisibleAsync();

        await Navigate("/users");
        await Button("Thêm tài khoản").ClickAsync();
        var userEditor = Dialog("user-editor-dialog");
        var inputs = userEditor.Locator("input:not([type='hidden'])");
        await inputs.Nth(0).FillAsync("Thu ngân US11 E2E");
        await inputs.Nth(1).FillAsync(cashier);
        await inputs.Nth(2).FillAsync(Password);
        await inputs.Nth(3).FillAsync(Password);
        await userEditor.Locator("[data-slot='combobox-trigger']").ClickAsync();
        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = "Thu ngân" }).ClickAsync();
        await Button(userEditor, "Lưu tài khoản").ClickAsync();
        await Expect(userEditor).ToBeHiddenAsync();

        await Navigate("/logout");
        await Login(cashier);
        await OpenShift();
        await Navigate("/");
        var overrideProduct = Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = product });
        await Expect(overrideProduct).ToContainTextAsync("Hết món");
        await Expect(overrideProduct).ToBeEnabledAsync();
        await overrideProduct.ClickAsync();
        var configurator = Dialog("product-configurator");
        await Button(configurator, "Thêm vào giỏ").ClickAsync();
        await Expect(Page.Locator("#stock-product-reason")).ToBeVisibleAsync();
        await Expect(configurator.GetByText("Nhập lý do bán vượt tồn.", new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#stock-product-reason").FillAsync("Khách đã xác nhận chờ nhập bù");
        await Button(configurator, "Thêm vào giỏ").ClickAsync();
        await Expect(configurator.GetByText("Nhập tài khoản và mật khẩu quản lý để duyệt bán vượt tồn.", new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#stock-product-manager").FillAsync("admin-e2e");
        await Page.Locator("#stock-product-password").FillAsync("sai-mat-khau");
        await Button(configurator, "Thêm vào giỏ").ClickAsync();
        await Expect(configurator.GetByText(Pos.Core.ManagerApprovalService.GenericApprovalFailure, new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#stock-product-password").FillAsync(Password);
        await Button(configurator, "Thêm vào giỏ").ClickAsync();
        await Expect(configurator).ToBeHiddenAsync();
        await Expect(Page.GetByText("Đã duyệt vượt tồn", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Cần duyệt lại để tăng số lượng vượt tồn" })).ToBeDisabledAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var orderCode = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("100.000 ₫").ClickAsync();
        await Button("Xác nhận thanh toán").DblClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await Navigate("/logout");
        await Login();
        await OpenShift();
        await Navigate("/inventory");
        await Expect(Page.GetByText("-1 g", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bán " + product, new() { Exact = false })).ToHaveCountAsync(1);
        var sales = (await new Pos.Data.SqliteInventoryStore(Path.Combine(App.DataDirectory, "pos.db3")).MovementsAsync())
            .Where(movement => movement.Type == Pos.Core.InventoryMovementType.Sale && movement.ReferenceId == orderCode).ToArray();
        Assert.That(sales, Has.Length.EqualTo(1));
        var sale = sales[0];
        Assert.That(sale.QuantityDelta, Is.EqualTo(-2m));
        var users = new Pos.Data.SqliteUserStore(Path.Combine(App.DataDirectory, "pos.db3"));
        var administrator = await users.FindByUsernameAsync("ADMIN-E2E");
        var cashierAccount = await users.FindByUsernameAsync(cashier.ToUpperInvariant());
        Assert.That(administrator, Is.Not.Null);
        Assert.That(cashierAccount, Is.Not.Null);
        Assert.That(sale.ActorId, Is.EqualTo(cashierAccount!.Id));
        Assert.That(sale.Reason, Does.Contain(administrator!.DisplayName));
        var approvalAudit = (await new Pos.Data.SqlitePricingStore(Path.Combine(App.DataDirectory, "pos.db3")).AuditAsync())
            .Single(item => item.Action == "InventoryOverride" && item.SafeSummary.Contains(orderCode, StringComparison.Ordinal));
        Assert.That(approvalAudit.ActorId, Is.EqualTo(cashierAccount.Id));
        Assert.That(approvalAudit.SafeSummary, Does.Contain(administrator.Id));
        Assert.That(approvalAudit.SafeSummary, Does.Not.Contain(Password));
        var approvedOrder = (await new SqliteOrderStore(Path.Combine(App.DataDirectory, "pos.db3"))
            .ByDateAsync(DateOnly.FromDateTime(DateTime.Today))).Single(item => item.Code == orderCode);
        Assert.That(approvedOrder.Items.Single().InventoryOverride, Is.Not.Null);
        Assert.That(approvedOrder.Items.Single().InventoryOverride!.RequesterId, Is.EqualTo(cashierAccount.Id));
        Assert.That(approvedOrder.Items.Single().InventoryOverride!.ApproverId, Is.EqualTo(administrator.Id));
        Assert.That(System.Text.Json.JsonSerializer.Serialize(approvedOrder), Does.Not.Contain(Password));

        await App.RestartAsync();
        await Page.Context.SetOfflineAsync(true);
        await Login();
        await OpenShift();
        await Navigate("/inventory");
        await Expect(Page.GetByText("-1 g", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bán " + product, new() { Exact = false })).ToHaveCountAsync(1);
        await Navigate("/");
        await Expect(Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = product })).ToContainTextAsync("Hết món");

        // Direct manager approval is a separate path from cashier-initiated delegated approval.
        await Navigate("/inventory");
        await ChooseCombobox("movement-ingredient", ingredient);
        await Page.Locator("#movement-type").SelectOptionAsync("Count");
        await Page.Locator("#movement-qty").FillAsync("1");
        await Page.Locator("#movement-reason").FillAsync("UAT-US11 manager direct");
        await Button("Lưu phiếu").ClickAsync();
        await Navigate("/");
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = product }).ClickAsync();
        var managerConfigurator = Dialog("product-configurator");
        await Button(managerConfigurator, "Thêm vào giỏ").ClickAsync();
        await Page.Locator("#stock-product-reason").FillAsync("Quản lý duyệt trực tiếp");
        await Expect(Page.Locator("#stock-product-manager")).ToHaveCountAsync(0);
        await Button(managerConfigurator, "Thêm vào giỏ").ClickAsync();
        await Expect(managerConfigurator).ToBeHiddenAsync();
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Cần duyệt lại để tăng số lượng vượt tồn" })).ToBeDisabledAsync();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var managerOrderCode = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("100.000 ₫").ClickAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/inventory");
        await Expect(Page.GetByText("-1 g", new() { Exact = true })).ToBeVisibleAsync();
        var managerSale = (await new SqliteInventoryStore(Path.Combine(App.DataDirectory, "pos.db3")).MovementsAsync())
            .Single(item => item.Type == InventoryMovementType.Sale && item.ReferenceId == managerOrderCode);
        Assert.That(managerSale.ActorId, Is.EqualTo(administrator.Id));
        var managerAudit = (await new SqlitePricingStore(Path.Combine(App.DataDirectory, "pos.db3")).AuditAsync())
            .Single(item => item.Action == "InventoryOverride" && item.SafeSummary.Contains(managerOrderCode, StringComparison.Ordinal));
        Assert.That(managerAudit.ActorId, Is.EqualTo(administrator.Id));
        Assert.That(managerAudit.SafeSummary, Does.Contain(administrator.Id));
    }

    [Test]
    public async Task Product_variant_recipe_replaces_default_recipe_and_deducts_stock_after_paid_order()
    {
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.")).ToBeVisibleAsync();

        await Navigate("/menu-management");
        await CreateProduct();
        await AddOptionAndAssignToProduct("Size biến thể E2E", "Lớn");
        await Navigate("/inventory");
        await Page.Locator("#ingredient-group-name").FillAsync("Nhóm biến thể E2E");
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Strong).Filter(new() { HasText = "Nhóm biến thể E2E" })).ToBeVisibleAsync();
        await Page.Locator("#ingredient-name").FillAsync("Sữa biến thể E2E");
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await ChooseCombobox("ingredient-group", "Nhóm biến thể E2E");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nguyên liệu.")).ToBeVisibleAsync();

        await ChooseCombobox("movement-ingredient", "Sữa biến thể E2E");
        await Page.Locator("#movement-type").SelectOptionAsync("Count");
        await Page.Locator("#movement-qty").FillAsync("100");
        await Page.Locator("#movement-reason").FillAsync("Tồn đầu kỳ variant recipe E2E");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.GetByText("Đã lưu phiếu kiểm kê và chênh lệch.")).ToBeVisibleAsync();

        await ChooseCombobox("recipe-product", Product);
        await ChooseCombobox("recipe-ingredient", "Sữa biến thể E2E");
        await Page.Locator("#recipe-qty").FillAsync("30");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Button("Lưu công thức").ClickAsync();
        await Expect(Page.GetByText("Đã lưu toàn bộ công thức món/biến thể.")).ToBeVisibleAsync();

        await Page.Locator("#recipe-target-type").SelectOptionAsync("ProductVariant");
        await ChooseCombobox("recipe-product", Product);
        await ChooseCombobox("recipe-variant", "Size biến thể E2E: Lớn");
        await ChooseCombobox("recipe-ingredient", "Sữa biến thể E2E");
        await Page.Locator("#recipe-qty").FillAsync("70");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Button("Lưu công thức").ClickAsync();
        await Expect(Page.GetByText($"{Product} · Size biến thể E2E: Lớn", new() { Exact = true })).ToBeVisibleAsync();

        await Navigate("/");
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product }).ClickAsync();
        var config = Dialog("product-configurator");
        await config.Locator("button").Filter(new() { HasText = "Lớn" }).ClickAsync();
        await Button(config, "Thêm vào giỏ").ClickAsync();
        await Expect(config).ToBeHiddenAsync();
        await Button("Hoàn tất").ClickAsync();
        await PayCash();

        await Navigate("/inventory");
        await Expect(Page.GetByText("30 ml", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bán " + Product, new() { Exact = false }).First).ToBeVisibleAsync();
    }

    [Test]
    public async Task Recipe_sale_deducts_stock_and_next_insufficient_add_is_blocked_before_checkout()
    {
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.")).ToBeVisibleAsync();

        await Navigate("/menu-management");
        await CreateProduct();
        await Navigate("/inventory");
        await Page.Locator("#ingredient-group-name").FillAsync("Nhóm trừ kho E2E");
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Strong).Filter(new() { HasText = "Nhóm trừ kho E2E" })).ToBeVisibleAsync();
        await Page.Locator("#ingredient-name").FillAsync("Sữa trừ kho E2E");
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await ChooseCombobox("ingredient-group", "Nhóm trừ kho E2E");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nguyên liệu.")).ToBeVisibleAsync();

        await ChooseCombobox("movement-ingredient", "Sữa trừ kho E2E");
        await Page.Locator("#movement-type").SelectOptionAsync("Count");
        await Page.Locator("#movement-qty").FillAsync("100");
        await Page.Locator("#movement-reason").FillAsync("Tồn đầu kỳ recipe E2E");
        await Button("Lưu phiếu").ClickAsync();
        await Expect(Page.GetByText("Đã lưu phiếu kiểm kê và chênh lệch.")).ToBeVisibleAsync();
        await Expect(Page.GetByText("100 ml", new() { Exact = true })).ToBeVisibleAsync();

        await ChooseCombobox("recipe-product", Product);
        await ChooseCombobox("recipe-ingredient", "Sữa trừ kho E2E");
        await Page.Locator("#recipe-qty").FillAsync("60");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Button("Lưu công thức").ClickAsync();
        await Expect(Page.GetByText("Đã lưu toàn bộ công thức món/biến thể.")).ToBeVisibleAsync();

        await Navigate("/");
        await AddToCart("đơn trừ kho");
        await Button("Hoàn tất").ClickAsync();
        await PayCash();

        await Navigate("/inventory");
        await Expect(Page.GetByText("40 ml", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bán " + Product, new() { Exact = false }).First).ToBeVisibleAsync();

        await Navigate("/");
        await Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = Product }).ClickAsync();
        var config = Dialog("product-configurator");
        await Button(config, "Thêm vào giỏ").ClickAsync();
        await Expect(config.GetByText("Không đủ tồn kho để thêm vào giỏ", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(config).ToBeVisibleAsync();
    }

    [Test]
    public async Task Recipe_sale_offline_restart_retry_history_and_gross_margin_snapshot_remain_consistent()
    {
        await Start(route: "/settings");
        await EnableFeature("Bật kho nguyên liệu");
        await EnableFeature("Bật công thức trừ kho");
        await EnableFeature("Bật NCC & nhập hàng");
        await EnableFeature("Bật cảnh báo hết món");
        await Button("Lưu tính năng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu tính năng tùy chọn.")).ToBeVisibleAsync();

        await Navigate("/menu-management");
        await CreateProduct();
        await Navigate("/inventory");
        await Page.Locator("#ingredient-group-name").FillAsync("Nhóm audit recipe E2E");
        await Button("Tạo nhóm").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Strong).Filter(new() { HasText = "Nhóm audit recipe E2E" })).ToBeVisibleAsync();
        await Page.Locator("#ingredient-name").FillAsync("Sữa audit E2E");
        await Page.Locator("#ingredient-unit").FillAsync("ml");
        await ChooseCombobox("ingredient-group", "Nhóm audit recipe E2E");
        await Button("Thêm").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nguyên liệu.")).ToBeVisibleAsync();

        await Page.Locator("#supplier-name").FillAsync("NCC audit recipe E2E");
        await Button("Thêm NCC").ClickAsync();
        await Expect(Page.GetByText("Đã lưu nhà cung cấp.")).ToBeVisibleAsync();
        await ChooseCombobox("purchase-supplier", "NCC audit recipe E2E");
        await ChooseCombobox("purchase-ingredient", "Sữa audit E2E");
        await Page.Locator("#purchase-qty").FillAsync("100");
        await Page.Locator("#purchase-cost").FillAsync("100");
        await Button("Nhập").ClickAsync();
        await Expect(Page.GetByText("Đã nhập hàng và tăng tồn kho.")).ToBeVisibleAsync();

        await ChooseCombobox("recipe-product", Product);
        await ChooseCombobox("recipe-ingredient", "Sữa audit E2E");
        await Page.Locator("#recipe-qty").FillAsync("60");
        await Button("Thêm nguyên liệu").ClickAsync();
        await Button("Lưu công thức").ClickAsync();
        await Expect(Page.GetByText("Đã lưu toàn bộ công thức món/biến thể.")).ToBeVisibleAsync();

        await Navigate("/");
        await AddToCart("audit trừ kho");
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var orderCode = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("100.000 ₫").ClickAsync();
        await Button("Xác nhận thanh toán").DblClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await Navigate("/inventory");
        await Expect(Page.GetByText("40 ml", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bán " + Product, new() { Exact = false })).ToHaveCountAsync(1);

        await App.RestartAsync();
        await Page.Context.SetOfflineAsync(true);
        await Login();
        await OpenShift();
        await Navigate("/inventory");
        await Expect(Page.GetByText("40 ml", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bán " + Product, new() { Exact = false })).ToHaveCountAsync(1);
        await Button("Xem lãi gộp").ClickAsync();
        const string grossMargin = "Doanh thu tin cậy: 50.000 ₫ · Giá vốn: 6.000 ₫ · Lãi gộp: 44.000 ₫";
        await Expect(Page.GetByText(grossMargin, new() { Exact = true })).ToBeVisibleAsync();

        await Navigate("/history");
        await Page.Locator($"button[data-target='history-{orderCode}']").ClickAsync();
        var history = Dialog("history-" + orderCode);
        await Expect(history.GetByText(Product, new() { Exact = false })).ToBeVisibleAsync();
        await history.Locator("[data-slot='dialog-close']").First.ClickAsync();
        await Expect(history).ToBeHiddenAsync();

        await Navigate("/inventory");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sửa công thức " + Product, Exact = true }).ClickAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Sửa Sữa audit E2E trong công thức", Exact = true }).ClickAsync();
        await Page.Locator("#recipe-qty").FillAsync("80");
        await Button("Cập nhật").ClickAsync();
        await Expect(Page.GetByText("Đã cập nhật định lượng công thức.")).ToBeVisibleAsync();
        await Expect(Page.GetByText("40 ml", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bán " + Product, new() { Exact = false })).ToHaveCountAsync(1);
        await Button("Xem lãi gộp").ClickAsync();
        await Expect(Page.GetByText(grossMargin, new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Kitchen_board_tracks_progress_reprint_and_cancellation_without_resending_old_quantity()
    {
        await Start();
        await CreateProduct();
        await Navigate("/");
        var send = Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi bar/bếp" });
        await Expect(send).ToBeDisabledAsync();
        await AddToCart("ít đá");
        await send.ClickAsync();
        await Expect(Page.GetByText("Đã gửi 1 phiếu", new() { Exact = true })).ToBeVisibleAsync();
        await send.ClickAsync();
        await Expect(Page.GetByText("Không có món mới", new() { Exact = true })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button, new() { Name = "Tăng số lượng", Exact = true }).ClickAsync();
        await send.ClickAsync();
        await Navigate("/kitchen");
        await Expect(Page.GetByText("MỚI", new() { Exact = true })).ToHaveCountAsync(1);
        await Expect(Page.GetByText("BỔ SUNG", new() { Exact = true })).ToHaveCountAsync(1);
        await Expect(Page.GetByText("1 × " + Product, new() { Exact = true })).ToHaveCountAsync(2);
        await Expect(Page.GetByText("2 × " + Product, new() { Exact = true })).ToHaveCountAsync(0);
        await Button("Bắt đầu làm").First.DblClickAsync();
        await Expect(Page.GetByText("Đang làm", new() { Exact = true })).ToHaveCountAsync(1);
        await Button("Xong món").ClickAsync();
        await Button("Đã phục vụ").ClickAsync();
        await Expect(Page.GetByText("Đã phục vụ", new() { Exact = true })).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Gửi lại · IN LẠI" }).First.DblClickAsync();
        await Expect(Page.GetByText("Đã gửi lại phiếu · IN LẠI.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("IN LẠI", new() { Exact = true })).ToHaveCountAsync(1);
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
        await Page.Locator("#seller-name").FillAsync("Không được lưu một phần");

        await Page.Locator("#label-copies").FillAsync("0");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Số bản in tem phải từ 1 đến 10.")).ToBeVisibleAsync();
        await Page.Locator("#label-copies").FillAsync("11");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Số bản in tem phải từ 1 đến 10.")).ToBeVisibleAsync();
        await Page.Locator("#label-copies").FillAsync("1");

        await Page.Locator("#label-host").FillAsync("");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Địa chỉ hoặc cổng máy in tem không hợp lệ.")).ToBeVisibleAsync();
        await Page.Locator("#label-host").FillAsync("127.0.0.1");
        await Page.Locator("#label-port").FillAsync("65536");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Địa chỉ hoặc cổng máy in tem không hợp lệ.")).ToBeVisibleAsync();
        await Page.Locator("#label-port").FillAsync("9100");

        foreach (var (field, invalid) in new[] { ("#label-width-mm", "39"), ("#label-width-mm", "101"), ("#label-height-mm", "39"), ("#label-height-mm", "151") })
        {
            await Page.Locator(field).FillAsync(invalid);
            await Button("Lưu máy in & HĐĐT").ClickAsync();
            await Expect(Page.GetByText("Khổ tem phải rộng 40–100 mm, cao 40–150 mm.")).ToBeVisibleAsync();
            await Page.Locator(field).FillAsync(field.Contains("width") ? "60" : "80");
        }

        var settingsStore = new SqliteSettingsStore(Path.Combine(App.DataDirectory, "pos.db3"));
        var unchanged = await settingsStore.GetLabelPrinterSettingsAsync();
        var unchangedReceipt = await settingsStore.GetReceiptInvoiceSettingsAsync();
        Assert.Multiple(() =>
        {
            Assert.That(unchanged.Enabled, Is.False);
            Assert.That(unchanged.Transport, Is.EqualTo(LabelPrinterTransport.FilePreview));
            Assert.That(unchanged.Copies, Is.EqualTo(1));
            Assert.That(unchangedReceipt.Seller.DisplayName, Is.EqualTo("Beans & Bills"), "Invalid label settings must not partially save adjacent receipt settings.");
        });

        await Page.Locator("#seller-name").FillAsync("Beans & Bills");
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
        await ObserveAsync("US02-01: tạo món và lưu bill A với 2 số lượng");
        await CreateProduct();
        await Navigate("/");
        await AddToCart("bill A");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Tăng số lượng", Exact = true }).ClickAsync();
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(1);
        await ObserveAsync("Tạo Bill mới để giữ nhiều bill đang mở song song");
        await Button("Bill mới").ClickAsync();

        await ObserveAsync("Thêm món vào bill B");
        await AddToCart("bill B");
        await Page.GetByRole(AriaRole.Button).Filter(new() { HasText = "Bill đang mở" }).First.ClickAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(2);

        await ObserveAsync("Chọn bill A và tách 1 số lượng sang bill mới");
        var firstBill = Page.GetByTestId("open-bill").First;
        await firstBill.GetByRole(AriaRole.Button, new() { Name = "Chọn", Exact = true }).ClickAsync();
        await Page.Locator("#bill-split-0").FillAsync("1");
        await Button("Xem trước tách bill").ClickAsync();
        await Expect(Page.GetByText("Bill mới:", new() { Exact = false })).ToBeVisibleAsync();
        await Button("Xác nhận tách bill").ClickAsync();
        await Expect(Page.GetByText("Đã tách bill và lưu cả hai bill.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(3);

        await ObserveAsync("Gộp bill vừa tách lại, còn 2 bill đang mở");
        await ChooseCombobox("bill-merge-target", 1);
        await Button("Xác nhận gộp bill").ClickAsync();
        await Expect(Page.GetByText("Đã gộp bill.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(2);
        await ObserveAsync("Restart app để kiểm bill đang mở được lưu local");
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/bills");
        await Expect(Page.GetByTestId("open-bill")).ToHaveCountAsync(2);
        await ObserveAsync("Mở lại bill bán hàng sau restart");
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

    private async Task EnableFeature(string label)
    {
        var toggle = Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']");
        if (!await toggle.IsCheckedAsync()) await toggle.ClickAsync();
    }

    private async Task DisableFeature(string label)
    {
        var toggle = Page.Locator("[data-slot='field']").Filter(new() { HasText = label }).Locator("input[role='switch']");
        if (await toggle.IsCheckedAsync()) await toggle.ClickAsync();
    }

    private async Task DismissToasts()
    {
        await Page.EvaluateAsync("() => document.querySelectorAll('.toastify .toast-close').forEach(button => button.click())");
        await Expect(Page.Locator(".toastify")).ToHaveCountAsync(0);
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

    private async Task AddOptionAndAssignToProduct(string groupName, string valueName) =>
        await AddOptionsAndAssignToProduct(groupName, [valueName]);

    private async Task AddOptionsAndAssignToProduct(string groupName, IReadOnlyList<string> valueNames)
    {
        await Page.Locator("[data-slot='collapsible-trigger']").Filter(new() { HasText = "Nhóm tùy chọn" }).ClickAsync();
        await Page.Locator("button[data-target='menu-option-group-editor']").First.ClickAsync();
        var editor = Dialog("menu-option-group-editor");
        await Page.Locator("#option-group-label").FillAsync(groupName);
        await editor.Locator("input[id^='option-value-label-']").First.FillAsync(valueNames[0]);
        await editor.Locator("input[id^='option-value-price-']").First.FillAsync("5000");
        foreach (var valueName in valueNames.Skip(1))
        {
            await Button(editor, "Giá trị").ClickAsync();
            var rows = editor.Locator("[data-purpose='option-value-row']");
            for (var index = 0; index < await rows.CountAsync(); index++)
            {
                var row = rows.Nth(index);
                var label = row.Locator("input[id^='option-value-label-']");
                if ((await label.InputValueAsync()).Length != 0) continue;
                await label.FillAsync(valueName);
                await row.Locator("input[id^='option-value-price-']").FillAsync("5000");
                break;
            }
        }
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

    private static async Task ObserveAsync(string message)
    {
        TestContext.Progress.WriteLine("[observe] " + message);
        if (int.TryParse(Environment.GetEnvironmentVariable("POS_E2E_STEP_DELAY_MS"), out var delay) && delay > 0)
            await Task.Delay(delay);
    }
}
