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
        await CreateAreaAndTable("Sảnh booking E2E", "Bàn booking E2E");
        await Navigate("/reservations");
        await CreateBooking("Khách booking E2E", "0901234567");

        var first = Page.Locator("article").Filter(new() { HasText = "Khách booking E2E" });
        await Expect(first).ToBeVisibleAsync();
        await Expect(first).Not.ToContainTextAsync("0901234567");
        await Expect(first).ToContainTextAsync("Đã đặt");
        await Button(first, "Sửa").ClickAsync();
        await Page.Locator("#reservation-party-size").FillAsync("5");
        await Page.Locator("#reservation-note").FillAsync("Đã sửa booking E2E");
        await Button(Dialog("reservation-editor"), "Lưu booking").ClickAsync();
        await Expect(Dialog("reservation-editor")).ToBeHiddenAsync();
        await Expect(first).ToContainTextAsync("5 khách");

        await CreateBooking("Khách trùng E2E", "0911222333", expectConflict: true);
        var editor = Dialog("reservation-editor");
        await Expect(editor.GetByText("Bàn đã có booking chồng giờ", new() { Exact = false })).ToBeVisibleAsync();
        await Page.Locator("#reservation-override-reason").FillAsync("Quản lý xác nhận ghép bàn E2E");
        await Button(editor, "Ghi đè xung đột").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
        var conflicting = Page.Locator("article").Filter(new() { HasText = "Khách trùng E2E" });
        await Button(conflicting, "Hủy").ClickAsync();
        await Page.Locator("#reservation-transition-reason").FillAsync("Khách báo hủy E2E");
        await Button(Dialog("reservation-transition"), "Xác nhận").ClickAsync();
        await Expect(conflicting).ToContainTextAsync("Đã hủy");

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/reservations");
        await Page.Locator("#reservation-search").FillAsync("223");
        await Expect(Page.Locator("article").Filter(new() { HasText = "Khách trùng E2E" })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Quản lý xác nhận ghép bàn E2E", new() { Exact = false })).ToHaveCountAsync(0);
        var row = Page.Locator("article").Filter(new() { HasText = "Khách trùng E2E" });
        await Button(row, "Lịch sử").ClickAsync();
        await Expect(Dialog("reservation-audit").GetByText("Ghi đè xung đột", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Dialog("reservation-audit").GetByText("Quản lý xác nhận ghép bàn E2E", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Dialog("reservation-audit").GetByText("Khách báo hủy E2E", new() { Exact = false })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Waitlist_checkin_and_deposit_receive_refund_forfeit_apply_checkout_end_to_end()
    {
        await Start("open-shift", "/menu-management");
        await CreateProduct("Món booking E2E", "50000");
        await Navigate("/tables");
        await CreateAreaAndTable("Khu waitlist E2E", "Bàn waitlist E2E");
        await Navigate("/reservations");

        await Button("Thêm waitlist").ClickAsync();
        var editor = Dialog("reservation-editor");
        await Page.Locator("#reservation-customer-name").FillAsync("Khách waitlist E2E");
        await Page.Locator("#reservation-phone").FillAsync("0987654321");
        await Page.Locator("#reservation-start-time").FillAsync("18:00");
        await Page.Locator("#reservation-end-time").FillAsync("20:00");
        await Page.Locator("#reservation-party-size").FillAsync("3");
        await ChooseCombobox("reservation-area", "Khu waitlist E2E");
        await Button(editor, "Lưu booking").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();

        var row = Page.Locator("article").Filter(new() { HasText = "Khách waitlist E2E" });
        await Expect(row).ToContainTextAsync("Đang chờ");
        await Button(row, "Tiền cọc").ClickAsync();
        var deposit = Dialog("reservation-deposit");
        await Page.Locator("#deposit-amount").FillAsync("50000");
        await Button(deposit, "Thu cọc").ClickAsync();
        await Expect(deposit).ToContainTextAsync("50.000 ₫");
        await Page.Locator("#deposit-amount").FillAsync("10000");
        await Page.Locator("#deposit-reason").FillAsync("Khách đổi kế hoạch E2E");
        await Button(deposit, "Hoàn cọc").ClickAsync();
        await Button(deposit, "Khấu trừ").ClickAsync();
        await Expect(deposit).ToContainTextAsync("30.000 ₫");
        await Button(deposit, "Đóng").ClickAsync();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/reservations");
        row = Page.Locator("article").Filter(new() { HasText = "Khách waitlist E2E" });
        await Expect(row).ToContainTextAsync("Cọc 30.000 ₫");
        await Button(row, "Xếp bàn").ClickAsync();
        await ChooseCombobox("checkin-table", "Bàn waitlist E2E");
        await Button(Dialog("reservation-checkin"), "Xếp bàn & mở bill").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await AddToCart(product: "Món booking E2E");
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.GetByText("Khách waitlist E2E", new() { Exact = false }).First).ToBeVisibleAsync();
        await Button("Áp dụng tiền cọc").ClickAsync();
        await Expect(Page.GetByText("Đã áp dụng 30.000 ₫ tiền cọc", new() { Exact = false })).ToBeVisibleAsync();
        await Button("24.000 ₫").ClickAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await Navigate("/reservations");
        row = Page.Locator("article").Filter(new() { HasText = "Khách waitlist E2E" });
        await Expect(row).ToContainTextAsync("Cọc 0 ₫");
        await Button(row, "Lịch sử").ClickAsync();
        await Expect(Dialog("reservation-audit").GetByText("Áp dụng cọc", new() { Exact = false })).ToBeVisibleAsync();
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
}
