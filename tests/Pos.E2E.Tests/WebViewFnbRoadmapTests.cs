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
