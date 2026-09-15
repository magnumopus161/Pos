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
    public async Task Lan_guest_menu_is_server_priced_and_staff_accepts_qr_request_into_open_bill()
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
        var optionGroups = new SqliteOptionGroupStore(database);
        await optionGroups.SaveAsync(new MenuOptionGroup("qr-size", "Size", OptionSelectionMode.Single, 1, 1, 0,
            Values:
            [
                new MenuOptionValue("qr-size-s", "S", 0m, 0),
                new MenuOptionValue("qr-size-l", "L", 5_000m, 1),
                new MenuOptionValue("qr-size-xl", "XL", 10_000m, 2)
            ]));
        await optionGroups.SaveAsync(new MenuOptionGroup("qr-ice", "Lượng đá", OptionSelectionMode.Single, 0, 1, 1,
            Values:
            [
                new MenuOptionValue("qr-ice-normal", "Bình thường", 0m, 0),
                new MenuOptionValue("qr-ice-less", "Ít đá", 0m, 1),
                new MenuOptionValue("qr-ice-side", "Đá riêng", 0m, 2)
            ]));
        await optionGroups.SaveAsync(new MenuOptionGroup("qr-toppings", "Topping", OptionSelectionMode.Multiple, 0, 7, 2,
            Values:
            [
                new MenuOptionValue("qr-pearl", "Trân châu đen", 5_000m, 0),
                new MenuOptionValue("qr-white-pearl", "Trân châu trắng", 5_000m, 1),
                new MenuOptionValue("qr-brown-pearl", "Trân châu đường đen", 6_000m, 2),
                new MenuOptionValue("qr-jelly", "Thạch rau câu", 4_000m, 3),
                new MenuOptionValue("qr-coffee-jelly", "Thạch cà phê", 4_000m, 4),
                new MenuOptionValue("qr-fruit-jelly", "Thạch trái cây", 4_000m, 5),
                new MenuOptionValue("qr-pudding", "Pudding trứng", 7_000m, 6),
                new MenuOptionValue("qr-hidden", "Topping ngừng bán", 9_000m, 7, IsAvailable: false)
            ]));
        await new SqliteProductOptionAssignmentStore(database).SaveForProductAsync("qr-product",
            [
                new ProductOptionAssignment("qr-product", "qr-size", 0, IsRequired: true),
                new ProductOptionAssignment("qr-product", "qr-ice", 1),
                new ProductOptionAssignment("qr-product", "qr-toppings", 2)
            ]);
        await Button("Làm mới danh sách").ClickAsync();
        await Button("Tạo QR cửa hàng").ClickAsync();
        await Expect(Dialog("self-order-session")).ToContainTextAsync("khách chọn đúng khu vực/bàn");
        await Button(Dialog("self-order-session"), "Phát hành QR").ClickAsync();
        await Expect(Dialog("self-order-session")).ToContainTextAsync("QR đã sẵn sàng");
        await Expect(Dialog("self-order-session").Locator("[data-qrcode] img")).ToBeVisibleAsync();
        await Expect(Dialog("self-order-session")).ToContainTextAsync("QR cửa hàng");
        var url = (await Dialog("self-order-session").Locator("p").Filter(new() { HasText = baseUrl }).TextContentAsync())!.Trim();

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var menu = await http.GetFromJsonAsync<JsonElement>(url.Replace("/order/", "/api/self-order/") + "/menu");
        Assert.That(menu.GetProperty("tableName").GetString(), Is.EqualTo("Chọn bàn"));
        Assert.That(menu.GetProperty("tables")[0].GetProperty("areaName").GetString(), Is.EqualTo("Tầng QR"));
        Assert.That(menu.GetProperty("tables")[0].GetProperty("name").GetString(), Is.EqualTo("Bàn QR"));
        Assert.That(menu.GetProperty("items")[0].GetProperty("displayPrice").GetDecimal(), Is.EqualTo(42_000m));

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(GuestBrowserOptions());
        var guestConsoleErrors = new List<string>();
        var guest = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 390, Height = 844 } });
        guest.Console += (_, message) =>
        {
            if (message.Text.Contains("Content Security Policy", StringComparison.OrdinalIgnoreCase)
                || message.Text.Contains("violates the following", StringComparison.OrdinalIgnoreCase))
                guestConsoleErrors.Add(message.Text);
        };
        await guest.GotoAsync(url);
        await Expect(guest.GetByRole(AriaRole.Heading, new() { Name = "Gọi món", Exact = true })).ToHaveCountAsync(1);
        await guest.Locator("#guest-table").ClickAsync();
        await guest.Locator("#guest-table-list [data-value='qr-table']").ClickAsync();
        await guest.Locator("[data-product='0']").ClickAsync();
        var configurator = guest.Locator("#guest-product-0 [data-configurator]");
        await Expect(guest.Locator("#guest-product-0 [data-option-value]")).ToHaveCountAsync(13);
        await Expect(guest.Locator("#guest-product-0")).ToContainTextAsync("Trân châu đen");
        await Expect(guest.Locator("#guest-product-0")).ToContainTextAsync("Trân châu trắng");
        await Expect(guest.Locator("#guest-product-0")).ToContainTextAsync("Trân châu đường đen");
        await Expect(guest.Locator("#guest-product-0")).ToContainTextAsync("Thạch rau câu");
        await Expect(guest.Locator("#guest-product-0")).ToContainTextAsync("Thạch cà phê");
        await Expect(guest.Locator("#guest-product-0")).ToContainTextAsync("Thạch trái cây");
        await Expect(guest.Locator("#guest-product-0")).ToContainTextAsync("Pudding trứng");
        await Expect(guest.Locator("#guest-product-0")).Not.ToContainTextAsync("Topping ngừng bán");
        Assert.That(await configurator.EvaluateAsync<bool>("element => element.scrollHeight > element.clientHeight"), Is.True,
            "Dialog nhiều option phải tạo vùng cuộn riêng trên màn hình điện thoại.");
        await guest.Locator("#guest-product-0 [data-quantity]").ScrollIntoViewIfNeededAsync();
        Assert.That(await configurator.EvaluateAsync<double>("element => element.scrollTop"), Is.GreaterThan(0),
            "Phải cuộn được tới số lượng và ghi chú thay vì cắt mất data phía dưới.");
        await guest.Locator("#guest-product-0 [data-option-value='qr-size-s']").ClickAsync();
        await guest.Locator("#guest-product-0 [data-option-value='qr-pearl']").ClickAsync();
        await guest.Locator("#guest-product-0 [data-quantity-increase]").ClickAsync();
        await Expect(guest.Locator("#guest-product-0 [data-quantity]")).ToHaveValueAsync("2");
        await guest.Locator("#guest-product-0 [data-quantity-decrease]").ClickAsync();
        await guest.Locator("#guest-product-0 [data-quantity]").FillAsync("0");
        await guest.Locator("[data-add='0']").ClickAsync();
        await Expect(guest.Locator("#guest-product-0 [data-quantity-error]")).ToContainTextAsync("Số lượng phải từ 1 đến 99.");
        await guest.Locator("#guest-product-0 [data-quantity]").FillAsync("1");
        await guest.Locator("#guest-product-0 [data-note]").FillAsync("ít đá");
        await guest.Locator("[data-add='0']").ClickAsync();
        await Expect(guest.Locator("#guest-cart")).ToContainTextAsync("ít đá");
        await guest.ScreenshotAsync(new() { Path = Path.Combine(TestContext.CurrentContext.WorkDirectory, "guest-order-desktop.png"), FullPage = true });
        var requestAttempts = 0;
        await guest.RouteAsync("**/api/self-order/*/requests", async route =>
        {
            requestAttempts++;
            var response = await route.FetchAsync();
            if (requestAttempts == 1) await route.AbortAsync(); // Server committed; response lost.
            else await route.FulfillAsync(new() { Response = response });
        });
        await guest.Locator("#send").ClickAsync();
        await Expect(guest.Locator("#guest-status")).ToContainTextAsync("thử lại an toàn");
        await guest.Locator("#send").ClickAsync();
        await Expect(guest.Locator("#guest-status")).ToContainTextAsync("Đã gửi QR-");
        Assert.That(guestConsoleErrors, Is.Empty, "Trang khách không được bị CSP chặn asset/script/style khi mở từ QR.");

        await Button(Dialog("self-order-session"), "Đã lưu QR").ClickAsync();
        await Expect(Page.Locator("[data-self-order-request]")).ToHaveCountAsync(1, new() { Timeout = 7_000 });
        var request = Page.Locator("[data-self-order-request]").First;
        await Expect(request).ToContainTextAsync("Bàn QR");
        await Expect(request).ToContainTextAsync("QR tại bàn");
        await Expect(request).ToContainTextAsync("Trân châu đen");
        await Expect(request).ToContainTextAsync("50.760 ₫");
        await Expect(request).ToContainTextAsync("Chờ xác nhận");
        await Button(request, "Xác nhận").ClickAsync();
        await Expect(Page.Locator("body")).ToContainTextAsync("Đã xác nhận yêu cầu QR.");
        await Expect(request).ToContainTextAsync("Đã vào bill");
        await Expect(request).ToContainTextAsync("Bước tiếp theo: mở danh sách bill");
        await Expect(request.GetByRole(AriaRole.Link, new() { Name = "Mở bill đang mở" })).ToBeVisibleAsync();

        var rejectResponse = await http.PostAsJsonAsync(url.Replace("/order/", "/api/self-order/") + "/requests", new
        {
            idempotencyKey = "reject-dialog-close",
            tableId = "qr-table",
            lines = new[] { new { productId = "qr-product", quantity = 1, optionValueIds = new[] { "qr-size-s" }, note = "reject e2e" } }
        });
        Assert.That(rejectResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        await Expect(Page.Locator("[data-self-order-request]")).ToHaveCountAsync(2, new() { Timeout = 7_000 });
        var pendingRequest = Page.Locator("[data-self-order-request]").Filter(new() { HasText = "reject e2e" }).First;
        await Button(pendingRequest, "Từ chối").ClickAsync();
        var rejectDialog = Dialog("self-order-reject");
        await Button(rejectDialog, "Xác nhận từ chối").ClickAsync();
        await Expect(rejectDialog).ToBeVisibleAsync();
        await Expect(rejectDialog).ToContainTextAsync("Lý do từ chối là bắt buộc");
        await rejectDialog.GetByLabel("Lý do").FillAsync("Khách yêu cầu hủy");
        await Button(rejectDialog, "Xác nhận từ chối").ClickAsync();
        await Expect(rejectDialog).ToBeHiddenAsync();
        await Expect(pendingRequest).ToContainTextAsync("Đã từ chối");

        await Navigate("/bills");
        await Expect(Page.Locator("body")).ToContainTextAsync("QR-");
        await Expect(Page.Locator("body")).ToContainTextAsync("Trà QR");
    }

    [Test]
    public async Task Invalid_retry_and_restart_recovery_are_fail_closed_and_idempotent()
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
        await dining.SaveTableAsync(new DiningTable("qr-table-disabled", "qr-area", "Bàn ngưng", DiningTableStatus.Disabled));
        var products = new SqliteProductStore(database);
        await products.SaveAsync(new Product("qr-product", "Trà QR", 42_000m, "Nước"));
        await Button("Làm mới danh sách").ClickAsync();
        await Button("Tạo QR cửa hàng").ClickAsync();
        await Button(Dialog("self-order-session"), "Phát hành QR").ClickAsync();
        var url = (await Dialog("self-order-session").Locator("p").Filter(new() { HasText = baseUrl }).TextContentAsync())!.Trim();
        var token = new Uri(url).Segments.Last();
        var api = baseUrl + "api/self-order/" + token + "/requests";

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(GuestBrowserOptions());
        var guest = await browser.NewPageAsync();
        await guest.GotoAsync(url);
        await guest.Locator("#send").ClickAsync();
        await Expect(guest.Locator("#table-error")).ToContainTextAsync("Vui lòng chọn bàn");
        await guest.Locator("#guest-table").ClickAsync();
        await guest.Locator("#guest-table-list [data-value='qr-table']").ClickAsync();
        await guest.Locator("#send").ClickAsync();
        await Expect(guest.Locator("#guest-status")).ToContainTextAsync("Vui lòng chọn ít nhất một món.");

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var disabledTable = await http.PostAsJsonAsync(api, new
        {
            idempotencyKey = "disabled-table",
            tableId = "qr-table-disabled",
            lines = new[] { new { productId = "qr-product", quantity = 1, optionValueIds = Array.Empty<string>(), note = "" } }
        });
        Assert.That(disabledTable.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await disabledTable.Content.ReadAsStringAsync(), Does.Contain("Bàn đã chọn không còn hoạt động."));

        var invalidOption = await http.PostAsJsonAsync(api, new
        {
            idempotencyKey = "invalid-option",
            tableId = "qr-table",
            lines = new[] { new { productId = "qr-product", quantity = 1, optionValueIds = new[] { "forged-option" }, note = "" } }
        });
        Assert.That(invalidOption.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await invalidOption.Content.ReadAsStringAsync(), Does.Contain("Tùy chọn món đã bị thay đổi hoặc không hợp lệ."));

        var first = await http.PostAsJsonAsync(api, new
        {
            idempotencyKey = "retry-once",
            tableId = "qr-table",
            lines = new[] { new { productId = "qr-product", quantity = 1, optionValueIds = Array.Empty<string>(), note = "ít đá" } }
        });
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var firstJson = await first.Content.ReadFromJsonAsync<JsonElement>();
        var firstId = firstJson.GetProperty("id").GetString();
        var repeated = await http.PostAsJsonAsync(api, new
        {
            idempotencyKey = "retry-once",
            tableId = "qr-table",
            lines = new[] { new { productId = "qr-product", quantity = 1, optionValueIds = Array.Empty<string>(), note = "ít đá" } }
        });
        Assert.That(repeated.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var repeatedJson = await repeated.Content.ReadFromJsonAsync<JsonElement>();
        Assert.That(repeatedJson.GetProperty("id").GetString(), Is.EqualTo(firstId));

        var changedRetry = await http.PostAsJsonAsync(api, new
        {
            idempotencyKey = "retry-once",
            tableId = "qr-table",
            lines = new[] { new { productId = "qr-product", quantity = 2, optionValueIds = Array.Empty<string>(), note = "ít đá" } }
        });
        Assert.That(changedRetry.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await changedRetry.Content.ReadAsStringAsync(), Does.Contain("Mã chống gửi trùng đã được dùng cho nội dung khác."));

        await Button(Dialog("self-order-session"), "Đã lưu QR").ClickAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/self-orders");
        await Button("Làm mới danh sách").ClickAsync();
        var request = Page.Locator("[data-self-order-request]").Filter(new() { HasText = "Bàn QR" });
        await Expect(request).ToContainTextAsync("Chờ xác nhận");
        await Button(request, "Xác nhận").ClickAsync();
        await Expect(request).ToContainTextAsync("Đã vào bill");
        await Navigate("/bills");
        await Expect(Page.Locator("body")).ToContainTextAsync("Trà QR");
    }

    [Test]
    public async Task Shop_QR_generation_issues_one_revocable_session_and_guest_selects_table()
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
        await dining.SaveTableAsync(new DiningTable("qr-table-a", "qr-area", "Bàn QR A"));
        await dining.SaveTableAsync(new DiningTable("qr-table-b", "qr-area", "Bàn QR B"));
        await dining.SaveTableAsync(new DiningTable("qr-table-off", "qr-area", "Bàn tắt", DiningTableStatus.Disabled));
        var products = new SqliteProductStore(database);
        await products.SaveAsync(new Product("qr-product-a", "Cà phê QR", 35_000m, "Nước"));
        await Button("Làm mới danh sách").ClickAsync();

        await Button("Tạo QR cửa hàng").ClickAsync();
        await Expect(Dialog("self-order-session")).ToContainTextAsync("khách chọn đúng khu vực/bàn");
        await Button(Dialog("self-order-session"), "Phát hành QR").ClickAsync();
        await Expect(Dialog("self-order-session")).ToContainTextAsync("QR đã sẵn sàng");
        await Expect(Dialog("self-order-session").Locator("[data-issued-self-order]")).ToHaveCountAsync(1);
        var url = (await Dialog("self-order-session").Locator("p").Filter(new() { HasText = baseUrl }).TextContentAsync())!.Trim();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var menu = await http.GetFromJsonAsync<JsonElement>(url.Replace("/order/", "/api/self-order/") + "/menu");
        var tables = menu.GetProperty("tables");
        Assert.That(tables.GetArrayLength(), Is.EqualTo(2));
        Assert.That(tables.EnumerateArray().Select(item => item.GetProperty("areaName").GetString() + " · " + item.GetProperty("name").GetString()), Does.Contain("Tầng QR · Bàn QR A"));
        Assert.That(tables.EnumerateArray().Select(item => item.GetProperty("name").GetString()), Does.Not.Contain("Bàn tắt"));

        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(GuestBrowserOptions());
        var guestConsoleErrors = new List<string>();
        var guest = await browser.NewPageAsync();
        guest.Console += (_, message) =>
        {
            if (message.Text.Contains("Content Security Policy", StringComparison.OrdinalIgnoreCase)
                || message.Text.Contains("violates the following", StringComparison.OrdinalIgnoreCase))
                guestConsoleErrors.Add(message.Text);
        };
        await guest.GotoAsync(url);
        await Expect(guest.Locator("#guest-table")).ToBeVisibleAsync();
        await guest.Locator("#guest-table").ClickAsync();
        await Expect(guest.Locator("#guest-table-list")).ToContainTextAsync("Tầng QR · Bàn QR A");
        await guest.Locator("#guest-table-list [data-value='qr-table-a']").ClickAsync();
        await Expect(guest.Locator("#send")).ToBeVisibleAsync();
        await Expect(guest.Locator("[data-product='0']")).ToContainTextAsync("Cà phê QR");
        await guest.SetViewportSizeAsync(390, 844);
        await guest.ScreenshotAsync(new() { Path = Path.Combine(TestContext.CurrentContext.WorkDirectory, "guest-order-mobile.png"), FullPage = true });
        Assert.That(await guest.EvaluateAsync<bool>("document.documentElement.scrollWidth <= innerWidth"), Is.True);
        await guest.Locator("#sales-product-search").FillAsync("không tồn tại");
        await Expect(guest.Locator("#no-products")).ToBeVisibleAsync();
        await guest.Locator("#sales-product-search").FillAsync("");
        await Expect(guest.Locator("[data-product='0']")).ToBeVisibleAsync();
        // Exercise the no-native-dialog fallback used by Safari before 15.4.
        await guest.EvaluateAsync("HTMLDialogElement.prototype.showModal = undefined");
        await guest.Locator("[data-product='0']").ClickAsync();
        await Expect(guest.Locator("#guest-product-0")).ToBeVisibleAsync();
        await Expect(guest.Locator("#guest-product-0 [data-quantity]")).ToHaveValueAsync("1");
        await guest.Locator("[data-add='0']").ClickAsync();
        await Expect(guest.Locator("#guest-product-0")).ToBeHiddenAsync();
        await Expect(guest.Locator("#guest-cart")).ToContainTextAsync("Cà phê QR");
        await guest.Locator("[data-remove]").ClickAsync();
        await Expect(guest.Locator("#empty-cart")).ToBeVisibleAsync();
        Assert.That(guestConsoleErrors, Is.Empty, "Trang khách không được bị CSP chặn asset/script/style khi mở từ QR.");

        await Button(Dialog("self-order-session"), "Đã lưu QR").ClickAsync();
        await Button("Làm mới danh sách").ClickAsync();
        var session = Page.Locator("[data-self-order-session]").First;
        await Button(session, "Thu hồi").ClickAsync();
        await Expect(session).ToContainTextAsync("Đã thu hồi");
        await guest.ReloadAsync();
        await Expect(guest.GetByRole(AriaRole.Alert)).ToContainTextAsync("QR đã hết hạn");
    }

    private static BrowserTypeLaunchOptions GuestBrowserOptions() => new()
    {
        Headless = Environment.GetEnvironmentVariable("POS_E2E_OBSERVE_GUEST") != "1",
        SlowMo = int.TryParse(Environment.GetEnvironmentVariable("POS_E2E_STEP_DELAY_MS"), out var delay) && delay > 0 ? delay : null
    };

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
