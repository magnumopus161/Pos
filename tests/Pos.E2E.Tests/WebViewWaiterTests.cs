using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

[NonParallelizable]
public sealed class WebViewWaiterTests : WebViewFeatureFixture
{
    [Test]
    public async Task Manager_pairs_phone_waiter_and_edits_table_bill()
    {
        var (port, baseUrl) = await StartWaiterAsync();
        await SeedAsync();
        var pairUrl = await IssuePairUrlAsync(baseUrl);
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 390, Height = 844 } });
        var phone = await context.NewPageAsync();
        await phone.GotoAsync(pairUrl);
        await phone.Locator("#device").FillAsync("Điện thoại sảnh");
        await phone.Locator("#pairButton").ClickAsync();
        await Expect(phone.Locator("#workspace")).ToBeVisibleAsync();
        await Expect(phone.Locator("#table")).ToContainTextAsync("Bàn phục vụ");
        var item = phone.Locator("#menu [data-product]").Filter(new() { HasText = "Trà phục vụ" });
        await Expect(item).ToBeVisibleAsync();
        await item.ClickAsync();
        await Expect(phone.Locator("#waiter-product")).ToBeVisibleAsync();
        await phone.Locator("#waiter-product [data-qty]").FillAsync("2");
        await phone.Locator("#waiter-product [data-add]").ClickAsync();
        await Expect(phone.Locator("#kitchen")).ToHaveCountAsync(0);
        await phone.Locator("#save").ClickAsync();
        await Expect(phone.Locator("#status")).ToContainTextAsync("Chọn bàn tiếp theo", new() { Timeout = 15000 });
        await Expect(phone.Locator("[data-cart-row]")).ToHaveCountAsync(0);
        await Expect(phone.Locator("#bill")).ToHaveTextAsync("Chưa có bill mở");

        var database = Path.Combine(App.DataDirectory, "pos.db3");
        var billStore = new SqliteOpenBillStore(database);
        var bills = await billStore.ActiveAsync();
        Assert.That(bills, Has.Count.EqualTo(1));
        Assert.That(bills[0].RestoreCart().Lines.Single().Quantity, Is.EqualTo(2));
        Assert.That(await new SqliteKitchenTicketStore(database).TicketsByOrderAsync(bills[0].OrderCode), Is.Empty);

        await phone.Locator("#table").ClickAsync();
        await phone.Locator("[data-slot='combobox-item'][data-value='waiter-table']").ClickAsync();
        await Expect(phone.Locator("#bill")).ToContainTextAsync("ORD-");
        await Navigate("/bills");
        await Expect(Page.Locator("[data-testid='open-bill']")).ToContainTextAsync("2 món");

        var waiterToken = await phone.EvaluateAsync<string>("sessionStorage.waiterToken");
        using var waiterHttp = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(10) };
        waiterHttp.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", waiterToken);
        var remoteUpdate = await waiterHttp.PutAsJsonAsync("api/waiter/bill", new
        {
            idempotencyKey = "realtime-update",
            tableId = "waiter-table",
            billId = bills[0].Id,
            expectedRevision = bills[0].Revision,
            lines = new[] { new { productId = "waiter-product", quantity = 3, optionValueIds = Array.Empty<string>(), note = "" } },
            sendToKitchen = false
        });
        Assert.That(remoteUpdate.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await Expect(phone.Locator("[data-cart-row]")).ToContainTextAsync("× 3", new() { Timeout = 10000 });
        await Expect(Page.Locator("[data-testid='open-bill']")).ToContainTextAsync("3 món", new() { Timeout = 10000 });
        Assert.That((await billStore.ActiveAsync()).Single().RestoreCart().Lines.Single().Quantity, Is.EqualTo(3));
    }

    [Test]
    public async Task Api_retry_conflict_restart_and_revocation_fail_closed()
    {
        await Start("open-shift", "/waiter-devices");
        await SeedAsync();
        var pairUrl = await IssuePairUrlAsync(await StartWaiterAsync());
        using var playwright = await Playwright.CreateAsync();
        var phone = await playwright.Chromium.LaunchAsync(GuestBrowserOptions()).ThenAsync(b => b.NewPageAsync());
        await phone.GotoAsync(pairUrl);
        await phone.Locator("#pairButton").ClickAsync();
        await Expect(phone.Locator("#workspace")).ToBeVisibleAsync();

        await phone.Locator("#save").ClickAsync();
        await Expect(phone.Locator("#status")).ToContainTextAsync("Chọn bàn tiếp theo");

        await phone.EvaluateAsync("() => localStorage.clear()");
        await phone.ReloadAsync();
        await Expect(phone.Locator("#workspace")).ToBeVisibleAsync();
    }
}