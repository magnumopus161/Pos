using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable]
public sealed class WebViewReservationTests : WebViewFeatureFixture
{
    [Test]
    public async Task Booking_create_edit_conflict_override_masked_search_and_restart_persist()
    {
        await Start("open-shift", "/tables");
        await ObserveAsync("US23-01 Booking: tạo khu vực và bàn trước khi nhận đặt bàn");
        await CreateAreaAndTable("Sảnh booking E2E", "Bàn booking E2E");
        await ObserveAsync("Vào màn Đặt bàn và tạo booking đầu tiên");
        await Navigate("/reservations");
        await CreateBooking("Khách booking E2E", "0901234567");

        await ObserveAsync("Booking đã lưu: danh sách che số điện thoại và hiển thị trạng thái Đã đặt");
        var first = Page.Locator("article").Filter(new() { HasText = "Khách booking E2E" });
        await Expect(first).ToBeVisibleAsync();
        await Expect(first).Not.ToContainTextAsync("0901234567");
        await Expect(first).ToContainTextAsync("Đã đặt");
        await ObserveAsync("Sửa booking: đổi số khách và ghi chú");
        await Button(first, "Sửa").ClickAsync();
        await Page.Locator("#reservation-party-size").FillAsync("5");
        await Page.Locator("#reservation-note").FillAsync("Đã sửa booking E2E");
        await Button(Dialog("reservation-editor"), "Lưu booking").ClickAsync();
        await Expect(Dialog("reservation-editor")).ToBeHiddenAsync();
        await Expect(first).ToContainTextAsync("5 khách");

        await ObserveAsync("Tạo booking trùng bàn/giờ để thấy cảnh báo xung đột");
        await CreateBooking("Khách trùng E2E", "0911222333", expectConflict: true);
        var editor = Dialog("reservation-editor");
        await Expect(editor.GetByText("Bàn đã có booking chồng giờ", new() { Exact = false })).ToBeVisibleAsync();
        await ObserveAsync("Nhập lý do và ghi đè xung đột");
        await Page.Locator("#reservation-override-reason").FillAsync("Quản lý xác nhận ghép bàn E2E");
        await Button(editor, "Ghi đè xung đột").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        await ObserveAsync("Hủy booking trùng và nhập lý do hủy");
        var conflicting = Page.Locator("article").Filter(new() { HasText = "Khách trùng E2E" });
        await Button(conflicting, "Hủy").ClickAsync();
        await Page.Locator("#reservation-transition-reason").FillAsync("Khách báo hủy E2E");
        await Button(Dialog("reservation-transition"), "Xác nhận").ClickAsync();
        await Expect(conflicting).ToContainTextAsync("Đã hủy");

        await ObserveAsync("Restart app để kiểm booking/audit vẫn còn trong SQLite local");
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/reservations");
        await Page.Locator("#reservation-search").FillAsync("223");
        await Expect(Page.Locator("article").Filter(new() { HasText = "Khách trùng E2E" })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Quản lý xác nhận ghép bàn E2E", new() { Exact = false })).ToHaveCountAsync(0);
        var row = Page.Locator("article").Filter(new() { HasText = "Khách trùng E2E" });
        await ObserveAsync("Mở Lịch sử để xem audit ghi đè xung đột và lý do hủy");
        await Button(row, "Lịch sử").ClickAsync();
        await Expect(Dialog("reservation-audit").GetByText("Ghi đè xung đột", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Dialog("reservation-audit").GetByText("Quản lý xác nhận ghép bàn E2E", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Dialog("reservation-audit").GetByText("Khách báo hủy E2E", new() { Exact = false })).ToBeVisibleAsync();
        await ObserveAsync("US23-01 Booking đạt: booking, xung đột, hủy và audit đều persisted");
    }

    [Test]
    public async Task Waitlist_checkin_and_deposit_receive_refund_forfeit_apply_checkout_end_to_end()
    {
        await Start("open-shift", "/menu-management");
        await ObserveAsync("US23-01 Waitlist: tạo món để lát nữa mở bill và thanh toán");
        await CreateProduct("Món booking E2E", "50000");
        await ObserveAsync("Tạo khu vực/bàn để xếp khách waitlist");
        await Navigate("/tables");
        await CreateAreaAndTable("Khu waitlist E2E", "Bàn waitlist E2E");
        await ObserveAsync("Vào Đặt bàn và bấm Thêm waitlist");
        await Navigate("/reservations");

        await Button("Thêm waitlist").ClickAsync();
        var editor = Dialog("reservation-editor");
        await Page.Locator("#reservation-customer-name").FillAsync("Khách waitlist E2E");
        await Page.Locator("#reservation-phone").FillAsync("0987654321");
        await Page.Locator("#reservation-start-time").FillAsync("18:00");
        await Page.Locator("#reservation-end-time").FillAsync("20:00");
        await Page.Locator("#reservation-party-size").FillAsync("3");
        await ChooseCombobox("reservation-area", "Khu waitlist E2E");
        await ObserveAsync("Lưu waitlist walk-in");
        await Button(editor, "Lưu booking").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();

        await ObserveAsync("Waitlist xuất hiện với trạng thái Đang chờ");
        var row = Page.Locator("article").Filter(new() { HasText = "Khách waitlist E2E" });
        await Expect(row).ToContainTextAsync("Đang chờ");
        await ObserveAsync("Mở Tiền cọc để thu/hoàn/khấu trừ cọc");
        await Button(row, "Tiền cọc").ClickAsync();
        var deposit = Dialog("reservation-deposit");
        await ObserveAsync("Thu cọc 50.000 ₫");
        await Page.Locator("#deposit-amount").FillAsync("50000");
        await Button(deposit, "Thu cọc").ClickAsync();
        await Expect(deposit).ToContainTextAsync("50.000 ₫");
        await ObserveAsync("Hoàn cọc 10.000 ₫ rồi khấu trừ 10.000 ₫, số dư còn 30.000 ₫");
        await Page.Locator("#deposit-amount").FillAsync("10000");
        await Page.Locator("#deposit-reason").FillAsync("Khách đổi kế hoạch E2E");
        await Button(deposit, "Hoàn cọc").ClickAsync();
        await Button(deposit, "Khấu trừ").ClickAsync();
        await Expect(deposit).ToContainTextAsync("30.000 ₫");
        await Button(deposit, "Đóng").ClickAsync();

        await ObserveAsync("Restart app: số dư cọc 30.000 ₫ phải được phục hồi");
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/reservations");
        row = Page.Locator("article").Filter(new() { HasText = "Khách waitlist E2E" });
        await Expect(row).ToContainTextAsync("Cọc 30.000 ₫");
        await ObserveAsync("Xếp bàn cho khách waitlist và mở bill bán hàng");
        await Button(row, "Xếp bàn").ClickAsync();
        await ChooseCombobox("checkin-table", "Bàn waitlist E2E");
        await Button(Dialog("reservation-checkin"), "Xếp bàn & mở bill").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await ObserveAsync("Thêm món vào bill rồi vào thanh toán");
        await AddToCart(product: "Món booking E2E");
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.GetByText("Khách waitlist E2E", new() { Exact = false }).First).ToBeVisibleAsync();
        await ObserveAsync("Áp dụng 30.000 ₫ tiền cọc vào thanh toán");
        await Button("Áp dụng tiền cọc").ClickAsync();
        await Expect(Page.GetByText("Đã áp dụng 30.000 ₫ tiền cọc", new() { Exact = false })).ToBeVisibleAsync();
        await ObserveAsync("Thanh toán phần còn lại 24.000 ₫");
        await Button("24.000 ₫").ClickAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await ObserveAsync("Quay lại Đặt bàn: cọc đã áp dụng hết, số dư phải về 0 ₫");
        await Navigate("/reservations");
        row = Page.Locator("article").Filter(new() { HasText = "Khách waitlist E2E" });
        await Expect(row).ToContainTextAsync("Cọc 0 ₫");
        await Button(row, "Lịch sử").ClickAsync();
        await Expect(Dialog("reservation-audit").GetByText("Áp dụng cọc", new() { Exact = false })).ToBeVisibleAsync();
        await ObserveAsync("US23-01 Waitlist đạt: cọc đã áp dụng vào bill và audit có Áp dụng cọc");
    }

    private async Task CreateAreaAndTable(string area, string table)
    {
        await Page.Locator("#new-area-name").FillAsync(area);
        await Button("Thêm khu vực").ClickAsync();
        await Expect(Page.GetByLabel("Tên khu vực").First).ToHaveValueAsync(area);
        await ChooseCombobox("new-table-area", area);
        await Page.Locator("#new-table-name").FillAsync(table);
        await Button("Thêm bàn").ClickAsync();
        await Expect(Page.GetByLabel("Tên bàn").First).ToHaveValueAsync(table);
    }

    private async Task CreateBooking(string name, string phone, bool expectConflict = false)
    {
        await Button("Tạo booking").ClickAsync();
        var editor = Dialog("reservation-editor");
        await Page.Locator("#reservation-customer-name").FillAsync(name);
        await Page.Locator("#reservation-phone").FillAsync(phone);
        await Page.Locator("#reservation-start-time").FillAsync("18:00");
        await Page.Locator("#reservation-end-time").FillAsync("20:00");
        await Page.Locator("#reservation-party-size").FillAsync("4");
        await ChooseCombobox("reservation-area", "Sảnh booking E2E");
        await ChooseCombobox("reservation-table", "Bàn booking E2E");
        await Button(editor, "Lưu booking").ClickAsync();
        if (!expectConflict) await Expect(editor).ToBeHiddenAsync();
    }

    private static async Task ObserveAsync(string message)
    {
        TestContext.Progress.WriteLine("[observe] " + message);
        if (int.TryParse(Environment.GetEnvironmentVariable("POS_E2E_STEP_DELAY_MS"), out var delay) && delay > 0)
            await Task.Delay(delay);
    }
}
