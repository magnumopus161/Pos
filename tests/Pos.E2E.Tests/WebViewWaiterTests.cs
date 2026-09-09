using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

public sealed class WebViewWaiterTests : WebViewFeatureFixture
{
    [Test]
    public async Task Manager_pairs_phone_waiter_edits_table_bill_and_sends_one_kitchen_delta()
    {
        var (port, baseUrl) = await StartWaiterAsync();
        await SeedAsync();
        var code = await IssueCodeAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Headless = true });
        await using var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 390, Height = 844 } });
        var phone = await context.NewPageAsync();
        await phone.GotoAsync(baseUrl + "waiter");
        await phone.Locator("#code").FillAsync(code);
        await phone.Locator("#username").FillAsync("admin-e2e");
        await phone.Locator("#password").FillAsync(Password);
        await phone.Locator("#device").FillAsync("Điện thoại sảnh");
        await phone.Locator("#pairButton").ClickAsync();
        await Expect(phone.Locator("#workspace")).ToBeVisibleAsync();
        await Expect(phone.Locator("#table")).ToHaveValueAsync("waiter-table");
        var item = phone.Locator("#menu article").Filter(new() { HasText = "Trà phục vụ" });
        await Expect(item).ToBeVisibleAsync();
        await item.Locator(".qty").FillAsync("2");
        await Expect(item.Locator(".qty")).ToHaveValueAsync("2");
        await phone.Locator("#kitchen").CheckAsync();
        await phone.Locator("#save").ClickAsync();
        await Expect(phone.Locator("#status")).ToContainTextAsync("và gửi bếp", new() { Timeout = 15_000 });
        await Expect(phone.Locator("#bill")).ToContainTextAsync("ORD-");

        var database = Path.Combine(App.DataDirectory, "pos.db3");
        var bills = await new SqliteOpenBillStore(database).ActiveAsync();
        Assert.That(bills, Has.Count.EqualTo(1));
        Assert.That(bills[0].RestoreCart().Lines.Single().Quantity, Is.EqualTo(2));
        Assert.That((await new SqliteKitchenTicketStore(database).TicketsByOrderAsync(bills[0].OrderCode))
            .Count(x => x.Kind == KitchenTicketKind.New), Is.EqualTo(1));
        await Navigate("/self-orders");
        await Button("Làm mới").ClickAsync();
        await Expect(Page.Locator("[data-waiter-device]")).ToContainTextAsync("Điện thoại sảnh");
    }

    [Test]
    public async Task Api_retry_conflict_restart_and_revocation_fail_closed()
    {
        var (_, baseUrl) = await StartWaiterAsync();
        await SeedAsync();
        var code = await IssueCodeAsync();
        using var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(10) };
        var pair = await http.PostAsJsonAsync("api/waiter/pair", new { code, username = "admin-e2e", password = Password, deviceName = "Máy retry" });
        Assert.That(pair.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var token = (await pair.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var command = new { idempotencyKey = "same-key", tableId = "waiter-table", billId = (string?)null,
            expectedRevision = 0, lines = new[] { new { productId = "waiter-product", quantity = 1, optionValueIds = Array.Empty<string>(), note = "" } }, sendToKitchen = false };
        var first = await http.PutAsJsonAsync("api/waiter/bill", command);
        var repeated = await http.PutAsJsonAsync("api/waiter/bill", command);
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await repeated.Content.ReadAsStringAsync(), Is.EqualTo(await first.Content.ReadAsStringAsync()));
        var changedReuse = await http.PutAsJsonAsync("api/waiter/bill", command with { lines = new[] { new { productId = "waiter-product", quantity = 2, optionValueIds = Array.Empty<string>(), note = "" } } });
        Assert.That(changedReuse.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var stale = await http.PutAsJsonAsync("api/waiter/bill", command with { idempotencyKey = "stale-key" });
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));

        await App.RestartAsync();
        await EventuallyAsync(async () => (await http.GetAsync("api/waiter/overview?tableId=waiter-table")).StatusCode == HttpStatusCode.OK);
        await Login();
        await Navigate("/self-orders");
        await Button("Làm mới").ClickAsync();
        var device = Page.Locator("[data-waiter-device]").Filter(new() { HasText = "Máy retry" });
        await device.GetByRole(AriaRole.Button, new() { Name = "Thu hồi", Exact = true }).ClickAsync();
        await Expect(device).ToContainTextAsync("Đã thu hồi");
        Assert.That((await http.GetAsync("api/waiter/overview")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Plaintext_waiter_transport_fails_closed_without_explicit_debug_loopback_switch()
    {
        var port = FreePort();
        var baseUrl = $"http://127.0.0.1:{port}/";
        await StartWithEnvironment("/self-orders", new Dictionary<string, string>
        {
            ["POS_WAITER_ENABLED"] = "1", ["POS_SELF_ORDER_PORT"] = port.ToString(),
            ["POS_SELF_ORDER_PUBLIC_URL"] = baseUrl.TrimEnd('/')
        });
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        Assert.That((await http.GetAsync(baseUrl + "waiter")).StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "QR tự gọi món", Exact = true })).ToBeVisibleAsync();
    }

    private async Task<(int Port, string BaseUrl)> StartWaiterAsync()
    {
        var port = FreePort();
        var baseUrl = $"http://127.0.0.1:{port}/";
        await StartWithEnvironment("/self-orders", new Dictionary<string, string>
        {
            ["POS_WAITER_ENABLED"] = "1", ["POS_WAITER_ALLOW_INSECURE_LOOPBACK"] = "1",
            ["POS_SELF_ORDER_PORT"] = port.ToString(), ["POS_SELF_ORDER_PUBLIC_URL"] = baseUrl.TrimEnd('/')
        });
        return (port, baseUrl);
    }

    private async Task SeedAsync()
    {
        var database = Path.Combine(App.DataDirectory, "pos.db3");
        var dining = new SqliteDiningTableStore(database);
        await dining.SaveAreaAsync(new("waiter-area", "Sảnh"));
        await dining.SaveTableAsync(new("waiter-table", "waiter-area", "Bàn phục vụ"));
        await new SqliteProductStore(database).SaveAsync(new("waiter-product", "Trà phục vụ", 45_000m, "Nước"));
        await new SqliteKitchenTicketStore(database).SaveStationAsync(KitchenStation.Create("Bar phục vụ", isDefault: true));
        await Button("Làm mới").ClickAsync();
    }

    private async Task<string> IssueCodeAsync()
    {
        await Button("Ghép thiết bị").ClickAsync();
        await Button(Dialog("waiter-pairing"), "Phát hành mã").ClickAsync();
        var code = (await Dialog("waiter-pairing").Locator("[data-waiter-pair-code]").TextContentAsync())!.Trim();
        await Button(Dialog("waiter-pairing"), "Đã ghi mã").ClickAsync();
        return code;
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 40; i++) { try { if (await condition()) return; } catch (HttpRequestException) { } await Task.Delay(250); }
        Assert.Fail("Waiter LAN host did not become ready after restart.");
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
