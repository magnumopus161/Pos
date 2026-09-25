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
        await Expect(phone.Locator("#status")).ToContainTextAsync("Chọn bàn tiếp theo", new() { Timeout = 15_000 });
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
        await Expect(phone.Locator("[data-cart-row]")).ToContainTextAsync("× 3", new() { Timeout = 10_000 });
        await Expect(Page.Locator("[data-testid='open-bill']")).ToContainTextAsync("3 món", new() { Timeout = 10_000 });
        Assert.That((await billStore.ActiveAsync()).Single().RestoreCart().Lines.Single().Quantity, Is.EqualTo(3));

        await Navigate("/waiter-devices");
        await Button("Làm mới danh sách").ClickAsync();
        await Expect(Page.Locator("[data-waiter-device]")).ToContainTextAsync("Điện thoại sảnh");
    }

    [Test]
    public async Task Api_retry_conflict_restart_and_revocation_fail_closed()
    {
        var (_, baseUrl) = await StartWaiterAsync();
        await SeedAsync();
        var code = await IssueCodeAsync();
        using var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(10) };
        var pair = await http.PostAsJsonAsync("api/waiter/pair-qr", new { code, deviceName = "Máy retry" });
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
        await Navigate("/waiter-devices");
        await Button("Làm mới danh sách").ClickAsync();
        var device = Page.Locator("[data-waiter-device]").Filter(new() { HasText = "Máy retry" });
        await device.GetByRole(AriaRole.Button, new() { Name = "Thu hồi", Exact = true }).ClickAsync();
        await Expect(device).ToContainTextAsync("Đã thu hồi");
        Assert.That((await http.GetAsync("api/waiter/overview")).StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Self_order_feature_toggle_does_not_disable_waiter_host()
    {
        var port = FreePort();
        var baseUrl = $"http://127.0.0.1:{port}/";
        await StartWithEnvironment("/settings", new Dictionary<string, string>
        {
            ["POS_WAITER_ENABLED"] = "1",
            ["POS_WAITER_ALLOW_INSECURE_LOOPBACK"] = "1",
            ["POS_SELF_ORDER_PORT"] = port.ToString(),
            ["POS_SELF_ORDER_PUBLIC_URL"] = baseUrl.TrimEnd('/')
        });

        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Dịch vụ điện thoại qua LAN", Exact = true })).ToHaveCountAsync(0);
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        await EventuallyAsync(async () => (await http.GetAsync(baseUrl + "waiter")).StatusCode == HttpStatusCode.OK);

        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật QR tự gọi món", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        await App.RestartAsync();
        await Login();

        await EventuallyAsync(async () => (await http.GetAsync(baseUrl + "health")).StatusCode == HttpStatusCode.OK);
        Assert.That((await http.GetAsync(baseUrl + "waiter")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var disabledQr = await http.GetAsync(baseUrl + "api/self-order/not-a-token/menu");
        Assert.That(disabledQr.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
        Assert.That(await disabledQr.Content.ReadAsStringAsync(), Does.Contain("QR tự gọi món đang tắt"));
    }

    [Test]
    public async Task Plaintext_waiter_transport_is_available_on_the_shop_lan()
    {
        var port = FreePort();
        var baseUrl = $"http://127.0.0.1:{port}/";
        await StartWithEnvironment("/waiter-devices", new Dictionary<string, string>
        {
            ["POS_WAITER_ENABLED"] = "1", ["POS_SELF_ORDER_PORT"] = port.ToString(),
            ["POS_SELF_ORDER_PUBLIC_URL"] = baseUrl.TrimEnd('/')
        });
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        Assert.That((await http.GetAsync(baseUrl + "waiter")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thiết bị phục vụ LAN", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByLabel("Nội dung thiết bị phục vụ LAN").GetByText(baseUrl + "waiter", new() { Exact = true })).ToBeVisibleAsync();
    }

    private async Task<(int Port, string BaseUrl)> StartWaiterAsync()
    {
        var port = FreePort();
        var baseUrl = $"http://127.0.0.1:{port}/";
        await StartWithEnvironment("/waiter-devices", new Dictionary<string, string>
        {
            ["POS_WAITER_ENABLED"] = "1", ["POS_SELF_ORDER_PORT"] = port.ToString(),
            ["POS_SELF_ORDER_PUBLIC_URL"] = baseUrl.TrimEnd('/')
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
        await Button("Làm mới danh sách").ClickAsync();
    }

    private async Task<string> IssueCodeAsync()
    {
        await Button("Ghép thiết bị").ClickAsync();
        await Button(Dialog("waiter-pairing"), "Phát hành QR").ClickAsync();
        var code = (await Dialog("waiter-pairing").Locator("[data-waiter-pair-code]").GetAttributeAsync("data-waiter-pair-code"))!.Trim();
        await Button(Dialog("waiter-pairing"), "Đã quét QR").ClickAsync();
        return code;
    }

    private async Task<string> IssuePairUrlAsync(string baseUrl)
    {
        var code = await IssueCodeAsync();
        return $"{baseUrl}waiter?pair={Uri.EscapeDataString(code)}";
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 40; i++) { try { if (await condition()) return; } catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException) { } await Task.Delay(250); }
        Assert.Fail("Waiter LAN host did not become ready after restart.");
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
