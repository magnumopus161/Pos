using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewPayOsCleanProfileTests : WebViewFeatureFixture
{
    [Test]
    public async Task Fresh_profile_configures_payos_in_ui_pays_and_reconciles_after_native_restart()
    {
        // Empty database/WebView profile; only the provider transport is deterministic DEBUG simulation.
        await StartWithEnvironment("/setup", new Dictionary<string, string> { ["POS_E2E_PAYOS"] = "matched" }, mode: null);
        await Expect(Page.Locator("#display-name")).ToBeVisibleAsync();
        await Page.Locator("#display-name").FillAsync("Quản trị E2E");
        await Page.Locator("#username").FillAsync("admin-e2e");
        await Page.Locator("#password").FillAsync(Password);
        await Page.Locator("#confirm-password").FillAsync(Password);
        await Button("Tạo tài khoản quản trị").ClickAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login\\?returnUrl=%2Fstore-setup$", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        await App.RestartAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/login(?:\\?|$)"));
        await Login();
        await Expect(Page.Locator("#opening-cash")).ToBeVisibleAsync();
        await Page.GetByRole(AriaRole.Radio, new() { Name = "Ca sáng" }).ClickAsync();
        await Page.Locator("#opening-cash").FillAsync("0");
        await Button("Bắt đầu ca").ClickAsync();
        await Expect(Button("Vào bán hàng")).ToBeVisibleAsync();
        await Button("Vào bán hàng").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await Navigate("/settings");
        await Expect(Page.GetByText("Chưa cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#payment-QrTransfer").CheckAsync();
        await Page.Locator("#payos-api-base").FillAsync("https://api-merchant.payos.vn");
        await Page.Locator("#payos-client-id").FillAsync("e2e-client");
        await Page.Locator("#payos-api-key").FillAsync("e2e-api-key");
        await Page.Locator("#payos-checksum-key").FillAsync("e2e-checksum-key");
        await Page.Locator("#payment-admin-password").FillAsync(Password);
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("#payos-api-key")).ToHaveValueAsync("");

        await Navigate("/menu-management");
        await CreateProduct();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 15_000 });

        await App.RestartAsync();
        await Login();
        await Navigate("/payment-reconciliation");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đối soát thanh toán" })).ToBeVisibleAsync();
        await Button("Lấy dữ liệu PayOS").ClickAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("Khớp");
        await Expect(row).ToContainTextAsync("54.000 ₫");
        await Navigate("/history");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
    }

    [Test, Category("ExternalPayOs")]
    public async Task Recover_existing_paid_live_reference_without_creating_another_payment_link()
    {
        // Only for an interrupted supervised test after the operator has paid. Never POST a new link.
        var directory = Environment.GetEnvironmentVariable("POS_E2E_RECOVER_LIVE_DIR");
        if (string.IsNullOrWhiteSpace(directory))
            Assert.Ignore("Set POS_E2E_RECOVER_LIVE_DIR to the interrupted isolated profile; do not rerun payment creation.");
        var database = Path.Combine(directory, "data", "pos.db3");
        string code;
        int existingOrders;
        using (var db = new SQLite.SQLiteConnection(database, SQLite.SQLiteOpenFlags.ReadOnly))
        {
            Assert.That(db.ExecuteScalar<int>("SELECT count(*) FROM payment_sessions"), Is.EqualTo(1));
            Assert.That(db.ExecuteScalar<int>("SELECT count(*) FROM payment_attempt_index WHERE Provider = 'PayOS'"), Is.EqualTo(1));
            existingOrders = db.ExecuteScalar<int>("SELECT count(*) FROM orders");
            Assert.That(existingOrders, Is.InRange(0, 1));
            code = db.ExecuteScalar<string>("SELECT OrderCode FROM payment_sessions LIMIT 1");
        }
        App = await WebViewApp.StartExistingAsync(directory);
        await Login();
        if (existingOrders == 0)
        {
            await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
            await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        }
        using (var db = new SQLite.SQLiteConnection(database, SQLite.SQLiteOpenFlags.ReadOnly))
            Assert.That(db.ExecuteScalar<int>("SELECT count(*) FROM orders WHERE Code = ?", code), Is.EqualTo(1));
        await Navigate("/payment-reconciliation");
        await Button("Lấy dữ liệu PayOS").ClickAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("Khớp");
        await Expect(row).ToContainTextAsync("2.160 ₫");
        await App.RestartAsync();
        await Login();
        await Navigate("/history");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
    }

    [Test, Category("ExternalPayOs")]
    public async Task Approved_live_merchant_transfer_settles_exactly_once_after_bank_payment()
    {
        // Never execute a real payment as part of the normal WebView suite. A second operator
        // must approve the 2,160 VND transfer and pay the QR using a test bank account.
        if (Environment.GetEnvironmentVariable("POS_E2E_LIVE_PAYOS") != "1")
            Assert.Ignore("External PayOS UAT requires POS_E2E_LIVE_PAYOS=1 and an approved small bank transfer.");
        var clientId = Environment.GetEnvironmentVariable("POS_E2E_LIVE_PAYOS_CLIENT_ID");
        var apiKey = Environment.GetEnvironmentVariable("POS_E2E_LIVE_PAYOS_API_KEY");
        var checksumKey = Environment.GetEnvironmentVariable("POS_E2E_LIVE_PAYOS_CHECKSUM_KEY");
        if (new[] { clientId, apiKey, checksumKey }.Any(string.IsNullOrWhiteSpace))
            Assert.Ignore("Provide live merchant credentials via the runner secret store; do not pass them on the command line.");

        // Disable inherited DEBUG simulation explicitly; the provider request and settlement are real.
        await StartWithEnvironment("/settings", new Dictionary<string, string> { ["POS_E2E_PAYOS"] = "" });
        await Navigate("/settings");
        await Page.Locator("#payment-QrTransfer").CheckAsync();
        await Page.Locator("#payos-api-base").FillAsync("https://api-merchant.payos.vn");
        await Page.Locator("#payos-client-id").FillAsync(clientId!);
        await Page.Locator("#payos-api-key").FillAsync(apiKey!);
        await Page.Locator("#payos-checksum-key").FillAsync(checksumKey!);
        await Page.Locator("#payment-admin-password").FillAsync(Password);
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await Navigate("/menu-management");
        await CreateProduct(price: "2000");
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await Expect(Page.Locator("[data-payment-qr]")).ToBeVisibleAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        TestContext.Progress.WriteLine("[US25 live] Scan the visible QR on the test POS and approve exactly 2,160 VND from the designated test bank account within fifteen minutes. The test waits at this QR until the operator transfers; never record credentials or payer data in test artifacts.");
        var deadline = DateTimeOffset.UtcNow.AddMinutes(15);
        while (DateTimeOffset.UtcNow < deadline && !await Page.GetByPlaceholder("Tìm kiếm sản phẩm...").IsVisibleAsync())
        {
            await Task.Delay(5_000);
            if (await Button("Kiểm tra lại").IsVisibleAsync() && await Button("Kiểm tra lại").IsEnabledAsync())
                await Button("Kiểm tra lại").ClickAsync();
        }
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/payment-reconciliation");
        await Button("Lấy dữ liệu PayOS").ClickAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("Khớp");
        await Expect(row).ToContainTextAsync("2.160 ₫");
        await App.RestartAsync();
        await Login();
        await Navigate("/history");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
    }
}
