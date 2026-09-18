using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable]
public sealed class WebViewTablesTests : WebViewFeatureFixture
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
    public async Task Dining_area_and_table_crud_archive_restore_and_confirm_delete()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("Sân E2E", "Bàn CRUD E2E");

        var areaName = Page.GetByLabel("Tên khu vực").First;
        await areaName.FillAsync("Sân vườn E2E");
        await areaName.Locator("xpath=..").GetByRole(AriaRole.Button, new() { Name = "Lưu", Exact = true }).ClickAsync();
        await Expect(areaName).ToHaveValueAsync("Sân vườn E2E");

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
        await areaRow.GetByRole(AriaRole.Button, new() { Name = "Xóa", Exact = true }).ClickAsync();
        await Expect(areaRow).Not.ToBeVisibleAsync();
    }

    [Test]
    public async Task Table_qr_self_order_flow()
    {
        await Start("open-shift", "/tables");
        await CreateAreaAndTable("QR Area", "QR Table");

        await Navigate("/tables");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Tạo QR" }).ClickAsync();
        await Expect(Dialog("self-order-session")).ToContainTextAsync("QR đã sẵn sàng");
        var qrUrl = await Dialog("self-order-session").Locator("p").Filter(new() { HasText = "http" }).TextContentAsync();

        using var playwright = await Playwright.CreateAsync();
        var guest = await playwright.Chromium.LaunchAsync(GuestBrowserOptions()).ThenAsync(b => b.NewPageAsync());
        await guest.GotoAsync(qrUrl.TrimEnd('/'));
        await guest.Locator("#guest-table").ClickAsync();
        await guest.Locator("[data-value='QR Table']").ClickAsync();
        await Expect(guest.GetByRole(AriaRole.Heading, new() { Name = "Gọi món" })).ToBeVisibleAsync();
    }
}