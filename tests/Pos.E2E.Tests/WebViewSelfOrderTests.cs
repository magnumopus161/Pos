using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

public sealed class WebViewSelfOrderTests : WebViewFeatureFixture
{
    [Test]
    public async Task Lan_guest_menu_is_server_priced_and_staff_accepts_qr_request_to_kitchen()
    {
        var port = FreePort();
        var baseUrl = $"http://127.0.0.1:{port}/";
        await StartWithEnvironment("/self-orders", new Dictionary<string, string>
        {
            ["POS_SELF_ORDER_ENABLED"] = "1",
            ["POS_SELF_ORDER_PORT"] = port.ToString(),
            ["POS_SELF_ORDER_PUBLIC_URL"] = baseUrl.TrimEnd('/')
        });
        var database = Path.Combine(App.DataDirectory, "pos.db3");
        var dining = new SqliteDiningTableStore(database);
        await dining.SaveAreaAsync(new DiningArea("qr-area", "Tầng QR"));
        await dining.SaveTableAsync(new DiningTable("qr-table", "qr-area", "Bàn QR"));
        var products = new SqliteProductStore(database);
        await products.SaveAsync(new Product("qr-product", "Trà QR", 42_000m, "Nước"));
        var kitchen = new SqliteKitchenTicketStore(database);
        await kitchen.SaveStationAsync(KitchenStation.Create("Bar QR", isDefault: true));

        await Button("Làm mới").ClickAsync();
        await Button("Tạo QR cho bàn").ClickAsync();
        await ChooseCombobox("self-order-table", "Bàn QR");
        await Button(Dialog("self-order-session"), "Tự gửi bar/bếp").ClickAsync();
        await Button(Dialog("self-order-session"), "Phát hành QR").ClickAsync();
        await Expect(Dialog("self-order-session")).ToContainTextAsync("QR đã sẵn sàng");
        await Expect(Dialog("self-order-session").Locator("[data-qrcode] img")).ToBeVisibleAsync();
        var url = (await Dialog("self-order-session").Locator("p").Filter(new() { HasText = baseUrl }).TextContentAsync())!.Trim();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var menu = await http.GetFromJsonAsync<JsonElement>(url.Replace("/order/", "/api/self-order/") + "/menu");
        Assert.That(menu.GetProperty("tableName").GetString(), Is.EqualTo("Bàn QR"));
        Assert.That(menu.GetProperty("items")[0].GetProperty("displayPrice").GetDecimal(), Is.EqualTo(42_000m));
        var token = new Uri(url).Segments.Last();
        var response = await http.PostAsJsonAsync(baseUrl + "api/self-order/" + token + "/requests", new
        {
            idempotencyKey = "webview-self-order-1",
            lines = new[] { new { productId = "qr-product", quantity = 1, optionValueIds = Array.Empty<string>(), note = "ít đá" } }
        });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        await Button(Dialog("self-order-session"), "Đã lưu QR").ClickAsync();
        await Button("Làm mới").ClickAsync();
        var request = Page.Locator("[data-self-order-request]").First;
        await Expect(request).ToContainTextAsync("Bàn QR");
        await Expect(request).ToContainTextAsync("QR tại bàn");
        await Expect(request).ToContainTextAsync("42.000 ₫");
        await Expect(request).ToContainTextAsync("Đã gửi bếp");

        await Navigate("/kitchen");
        await Expect(Page.Locator("body")).ToContainTextAsync("Trà QR");
        await Expect(Page.Locator("body")).ToContainTextAsync("Bàn QR");
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
