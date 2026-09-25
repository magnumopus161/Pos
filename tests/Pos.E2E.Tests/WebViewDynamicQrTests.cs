using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewDynamicQrTests : WebViewFeatureFixture
{
    private ILocator CreateQrButton => Page.Locator("button:visible").Filter(new() { HasText = "Tạo QR" }).First;

    [Test]
    public async Task Unknown_payos_payment_survives_restart_without_manual_confirmation_or_duplicate_order()
    {
        await ArrangePayOs("unavailable", enableSplit: false);
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        var qr = Page.Locator("[data-payment-qr]");
        await Expect(qr).ToHaveAttributeAsync("data-value", new Regex(@"^E2E-QR\|REF=.*\|AMT=54000$"));
        await Expect(qr.Locator("canvas")).ToHaveCountAsync(1);
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Expect(Page.Locator("#payment-reference")).ToHaveCountAsync(0);
        await Expect(Page.GetByText("PayOS E2E tạm thời không khả dụng.")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        var store = new SqliteOrderStore(Path.Combine(App.DataDirectory, "pos.db3"));
        var versionBeforeRestart = (await store.FindPaymentSessionAsync(code))!.Version;

        await App.RestartAsync();
        await Login();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Đã khôi phục giao dịch có trạng thái chưa rõ", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("PayOS E2E tạm thời không khả dụng.")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        Assert.That((await store.FindPaymentSessionAsync(code))!.Version, Is.GreaterThan(versionBeforeRestart));
        await Expect(Page.Locator("#payment-reference")).ToHaveCountAsync(0);
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Navigate("/orders");
        await Expect(Page.GetByText("Chưa có đơn hàng", new() { Exact = true })).ToBeVisibleAsync();
        await Navigate("/checkout");
        await Expect(Page.Locator("header p")).ToHaveTextAsync(code);
    }

    [Test]
    public async Task Pending_qr_stays_unpaid_during_blocked_https_and_recovers_once_after_restart()
    {
        await ArrangePayOs("unavailable", enableSplit: false);
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        var qrPayload = (await Page.Locator("[data-payment-qr]").GetAttributeAsync("data-value"))!;
        var reference = Regex.Match(qrPayload, @"REF=([^|]+)").Groups[1].Value;
        await Button("QR").ClickAsync();
        await Expect(Page.Locator("[data-payment-qr]")).ToHaveAttributeAsync("data-value", qrPayload);
        Assert.That((await new SqliteOrderStore(Path.Combine(App.DataDirectory, "pos.db3"))
            .FindPaymentSessionAsync(code))!.Lines.Count, Is.EqualTo(1));
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();

        // Configure only test credentials through the administrator UI. The next process uses
        // the actual HTTPS adapter, with outbound HTTPS forced to a dead loopback proxy;
        // WebView CDP/local SQLite remain reachable without disconnecting the host NIC.
        await Navigate("/settings");
        await Page.Locator("#payos-client-id").FillAsync("offline-e2e-client");
        await Page.Locator("#payos-api-key").FillAsync("offline-e2e-api");
        await Page.Locator("#payos-checksum-key").FillAsync("offline-e2e-checksum");
        await Page.Locator("#payment-admin-password").FillAsync(Password);
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await App.RestartAsync(new Dictionary<string, string>
        {
            ["POS_E2E_PAYOS"] = "", ["HTTPS_PROXY"] = "http://127.0.0.1:1", ["NO_PROXY"] = ""
        });
        await Login();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Button("Kiểm tra lại").ClickAsync();
        await Expect(Page.GetByText("Không kết nối được PayOS khi tra cứu. Giữ nguyên yêu cầu và kiểm tra mạng/TLS.")).ToBeVisibleAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await Expect(Page.GetByText(reference, new() { Exact = true })).ToHaveCountAsync(0);
        await Navigate("/orders");
        await Expect(Page.GetByText("Chưa có đơn hàng", new() { Exact = true })).ToBeVisibleAsync();

        // Recover the same persisted reference using deterministic signed-provider simulation;
        // this proves local restart/retry, not a real PayOS/bank settlement.
        await App.RestartAsync(new Dictionary<string, string> { ["POS_E2E_PAYOS"] = "matched" });
        await Login();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText(reference, new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync(new() { Timeout = 20_000 });
        var recovered = await new SqliteOrderStore(Path.Combine(App.DataDirectory, "pos.db3")).FindPaymentSessionAsync(code);
        Assert.That(recovered!.Lines.Single().Reference, Is.EqualTo(reference));
        await Navigate("/history");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
    }

    [Test]
    public async Task Split_is_hidden_by_default_even_when_saved_setting_is_enabled()
    {
        await ArrangePayOs("matched", enableSplit: false);
        var database = Path.Combine(App.DataDirectory, "pos.db3");
        await new SqliteSettingsStore(database).SetPaymentSettingsAsync(new PaymentSettings(
            QrEnabled: true, SplitCashQrEnabled: true, QrProvider: "PayOS",
            ProviderBankAccountId: "e2e-client",
            ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
        await Navigate("/checkout");
        await Expect(Button("Kết hợp")).ToHaveCountAsync(0);
        await Expect(Button("QR")).ToBeVisibleAsync();
        await Navigate("/settings");
        await Expect(Page.Locator("#split-enabled")).ToHaveCountAsync(0);
    }

    [Test]
    public async Task Cash_and_payos_split_requires_exact_verified_qr_and_persists_both_payment_lines()
    {
        await ArrangePayOs("matched", enableSplit: true);
        var database = Path.Combine(App.DataDirectory, "pos.db3");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("Kết hợp").ClickAsync();
        await Page.Locator("#cash-allocation").FillAsync("20000");
        await Page.Locator("#split-tendered").FillAsync("50000");
        await CreateQrButton.ClickAsync();
        var renderedQr = Page.Locator("[data-payment-qr]");
        await Expect(renderedQr).ToHaveAttributeAsync("data-value", new Regex(@"^E2E-QR\|REF=.*\|AMT=34000$"));
        await Expect(renderedQr.Locator("canvas")).ToHaveCountAsync(1);
        await Expect(Page.Locator("#split-reference")).ToHaveCountAsync(0);
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();

        await Expect(Page.GetByText("PayOS đã xác minh giao dịch tự động.")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(Button("Xác nhận thanh toán")).ToBeEnabledAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        var order = (await new SqliteOrderStore(database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today)))
            .Single(item => item.Code == code);
        Assert.That(order.Method, Is.EqualTo(PaymentMethod.Combined));
        Assert.That(order.Payments.Single(line => line.Method == PaymentMethod.Cash).Amount, Is.EqualTo(20_000m));
        Assert.That(order.Payments.Single(line => line.Method == PaymentMethod.Cash).Change, Is.EqualTo(30_000m));
        var qr = order.Payments.Single(line => line.Method == PaymentMethod.QrTransfer);
        Assert.That(qr.Amount, Is.EqualTo(34_000m));
        Assert.That(qr.ConfirmationSource, Is.EqualTo(PaymentConfirmationSource.Provider));
        Assert.That(qr.Provider, Is.EqualTo("PayOS"));
    }

    private async Task ArrangePayOs(string scenario, bool enableSplit)
    {
        await StartWithEnvironment("/menu-management", new Dictionary<string, string> { ["POS_E2E_PAYOS"] = scenario, ["POS_SPLIT_CASH_QR_ENABLED"] = enableSplit ? "1" : "0" });
        await Navigate("/menu-management");
        await CreateProduct();
        await new SqliteSettingsStore(Path.Combine(App.DataDirectory, "pos.db3")).SetPaymentSettingsAsync(new PaymentSettings(
            QrEnabled: true, SplitCashQrEnabled: enableSplit, QrProvider: "PayOS",
            ProviderBankAccountId: "e2e-client",
            ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
    }

}
