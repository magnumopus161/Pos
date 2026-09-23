using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewPaymentReconciliationTests : WebViewFeatureFixture
{
    [Test]
    public async Task Verified_payos_payment_settles_once_and_reconciliation_reports_match()
    {
        await ArrangePayOs("matched");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await ObserveAsync("Đơn đã sẵn sàng tại checkout; chuẩn bị chọn thanh toán QR PayOS.");
        await Button("QR").ClickAsync();
        await Button("Tạo QR").ClickAsync();
        var qr = Page.Locator("[data-payment-qr]");
        await Expect(qr).ToHaveAttributeAsync("data-value", new Regex(@"^E2E-QR\|REF=.*\|AMT=54000$"));
        await Expect(qr.Locator("canvas")).ToHaveCountAsync(1);
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await ObserveAsync("QR đang chờ; xác nhận thanh toán bị khóa cho tới khi PayOS xác minh.");

        await Expect(Page.GetByText("PayOS đã xác minh giao dịch tự động.")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(Button("Xác nhận thanh toán")).ToBeEnabledAsync();
        await ObserveAsync("POS tự kiểm tra PayOS, nhận bằng chứng hợp lệ và mở nút xác nhận mà không cần bấm Kiểm tra lại.");
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await ObserveAsync("Đơn đã thanh toán đúng một lần và trở về màn hình bán hàng.");

        await Navigate("/payment-reconciliation");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đối soát thanh toán" })).ToBeVisibleAsync();
        await Button("Lấy dữ liệu PayOS").ClickAsync();
        await Expect(Page.GetByText("Khớp", new() { Exact = true }).Last).ToBeVisibleAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync("Khớp");
        await Expect(row).ToContainTextAsync("54.000 ₫");
        await ObserveAsync("Đối soát hiển thị Khớp với đúng mã đơn và số tiền 54.000 ₫.");
    }

    [Test]
    public async Task Payos_credentials_ignore_environment_require_admin_password_and_survive_restart_until_deleted()
    {
        await StartWithEnvironment("/settings", new Dictionary<string, string>
        {
            ["PAYOS_PAYMENT_API_KEY"] = "environment-api-key-must-not-be-used",
            ["PAYOS_PAYMENT_CHECKSUM_KEY"] = "environment-checksum-must-not-be-used",
        });
        await Navigate("/settings");
        await Page.Locator("#payment-QrTransfer").CheckAsync();
        await Expect(Page.Locator("#payment-QrTransfer")).ToBeCheckedAsync();
        await Page.Locator("#edc-mode").SelectOptionAsync("Integrated");
        await Expect(Page.GetByText("Chưa cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await ObserveAsync("Biến môi trường giả bị bỏ qua; ứng dụng báo chưa có credential được bảo vệ trên máy.");
        await Button("Lưu thanh toán").ClickAsync();
        foreach (var (id, message) in new[]
        {
            ("#payos-api-key", "Nhập API Key PayOS."),
            ("#payos-checksum-key", "Nhập Checksum Key PayOS."),
            ("#payment-admin-password", "Nhập mật khẩu quản trị viên để xác nhận.")
        })
        {
            await Expect(Page.Locator(id)).ToHaveAttributeAsync("aria-invalid", "true");
            await Expect(Page.GetByText(message, new() { Exact = true })).ToBeVisibleAsync();
        }
        await Expect(Page.GetByText("Chưa cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#payos-api-base").FillAsync("https://api-merchant.payos.vn");
        await Page.Locator("#payos-client-id").FillAsync("e2e-client");
        await Page.Locator("#payos-api-key").FillAsync("e2e-api-key");
        await Page.Locator("#payos-checksum-key").FillAsync("e2e-checksum-key");
        await Page.Locator("#payment-admin-password").FillAsync("wrong-password");
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Mật khẩu quản trị viên không đúng.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Chưa cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await ObserveAsync("Sai mật khẩu quản trị viên: không lưu cấu hình và không ghi credential một phần.");

        await Page.Locator("#payos-api-key").FillAsync("e2e-api-key");
        await Page.Locator("#payos-checksum-key").FillAsync("e2e-checksum-key");
        await Page.Locator("#payment-admin-password").FillAsync(Password);
        await Button("Lưu thanh toán").ClickAsync();
        await Expect(Page.GetByText("Đã cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("#payos-api-key")).ToHaveValueAsync("");
        await Expect(Page.Locator("#payos-checksum-key")).ToHaveValueAsync("");
        await AssertPaymentSelectorsAsync();
        await ObserveAsync("Credential đã được lưu an toàn; PayOS và EDC tích hợp vẫn hiển thị đúng sau khi lưu.");

        await App.RestartAsync();
        await Login();
        await Navigate("/settings");
        await Expect(Page.GetByText("Đã cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await AssertPaymentSelectorsAsync();
        await ObserveAsync("Sau khi khởi động lại, credential và hai lựa chọn PayOS/EDC tích hợp vẫn còn.");
        await Page.Locator("#payment-admin-password").FillAsync(Password);
        await Button("Xóa thông tin kết nối").ClickAsync();
        await Expect(Page.GetByText("Chưa cấu hình PayOS", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("#payment-QrTransfer")).Not.ToBeCheckedAsync();
        await Expect(Page.Locator("#split-enabled")).Not.ToBeCheckedAsync();
        await ObserveAsync("Xóa thông tin kết nối có xác nhận mật khẩu hoàn tất và trạng thái trở về chưa cấu hình.");
    }

    [TestCase("mismatch", "Lệch số tiền")]
    [TestCase("unavailable", "Thiếu dữ liệu PayOS")]
    public async Task Unsafe_provider_results_never_unlock_checkout_and_are_visible_in_reconciliation(string scenario, string expectedStatus)
    {
        await ArrangePayOs(scenario);
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await Button("Tạo QR").ClickAsync();
        var providerMessage = scenario == "mismatch"
            ? "Số tiền provider trả về không khớp khoản thanh toán."
            : "PayOS E2E tạm thời không khả dụng.";
        await Expect(Page.GetByText(providerMessage, new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Expect(Button("Xác nhận thanh toán")).ToBeDisabledAsync();
        await ObserveAsync(scenario == "mismatch"
            ? "PayOS trả sai số tiền; checkout vẫn khóa xác nhận để tránh ghi nhận thiếu/thừa tiền."
            : "PayOS không khả dụng; trạng thái không rõ ràng và checkout vẫn khóa xác nhận.");

        await Navigate("/payment-reconciliation");
        await Button("Lấy dữ liệu PayOS").ClickAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync(expectedStatus);
        await ObserveAsync($"Đối soát phân loại an toàn: {expectedStatus}; không tự sửa hoặc thanh toán đơn.");
    }

    [Test]
    public async Task Two_immediate_confirm_clicks_on_verified_payos_create_only_one_paid_order()
    {
        await ArrangePayOs("matched");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await Button("Tạo QR").ClickAsync();
        await Expect(Page.GetByText("PayOS đã xác minh giao dịch tự động.")).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Expect(Button("Xác nhận thanh toán")).ToBeEnabledAsync();
        // Dispatch both click events in the same browser task, before the UI can rerender.
        await Button("Xác nhận thanh toán").EvaluateAsync("button => { button.click(); button.click(); }");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/history");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
        await Navigate("/payment-reconciliation");
        await Button("Lấy dữ liệu PayOS").ClickAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToHaveCountAsync(1);
        await Expect(row).ToContainTextAsync("Khớp");
        await Expect(row).ToContainTextAsync("54.000 ₫");
    }

    [Test]
    public async Task Duplicate_provider_evidence_is_flagged_without_duplicate_order()
    {
        await ArrangePayOs("duplicate");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await Button("Tạo QR").ClickAsync();
        await Expect(Page.GetByText("PayOS đã xác minh giao dịch tự động.")).ToBeVisibleAsync(new() { Timeout = 10_000 });
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();

        await Navigate("/payment-reconciliation");
        await Button("Lấy dữ liệu PayOS").ClickAsync();
        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync("Trùng giao dịch");
        await ObserveAsync("Provider trả hai giao dịch cùng tham chiếu; đối soát cảnh báo Trùng giao dịch.");

        await Navigate("/history");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
        await ObserveAsync("Lịch sử vẫn chỉ có đúng một đơn; bằng chứng provider trùng không tạo thêm order.");
    }

    [Test]
    public async Task Missing_provider_transaction_can_be_reasoned_and_resolution_survives_restart()
    {
        await ArrangePayOs("missing");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button("QR").ClickAsync();
        await Button("Tạo QR").ClickAsync();
        await Navigate("/payment-reconciliation");
        await Button("Lấy dữ liệu PayOS").ClickAsync();

        var row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync("Thiếu dữ liệu PayOS");
        await ObserveAsync("PayOS không có giao dịch tương ứng; dòng đối soát hiển thị Thiếu dữ liệu PayOS.");
        await row.GetByRole(AriaRole.Button, new() { Name = "Xử lý" }).ClickAsync();
        var dialog = Dialog("reconciliation-resolution");
        await Expect(dialog).ToBeVisibleAsync();
        await Page.Locator("#reconciliation-resolution-kind").SelectOptionAsync("Investigated");
        await Button(dialog, "Lưu kết quả").ClickAsync();
        await Expect(dialog).ToBeVisibleAsync();
        await Expect(dialog.Locator("[data-slot='field-error']")).ToContainTextAsync("Lý do xử lý đối soát phải có ít nhất 5 ký tự.");
        await Page.Locator("#reconciliation-reason").FillAsync("Đã kiểm tra sao kê ca và chưa nhận tiền");
        await Button(dialog, "Lưu kết quả").ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(row).ToContainTextAsync("Đã điều tra");
        await ObserveAsync("Đã lưu kết quả điều tra cùng lý do audit, không tự chuyển đơn thành đã thanh toán.");
        // Refreshing the same provider snapshot twice must not duplicate rows or lose the audit resolution.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await Button("Lấy dữ liệu PayOS").ClickAsync();
            await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code })).ToHaveCountAsync(1);
            await Expect(row).ToContainTextAsync("Đã điều tra");
            await Expect(row).ToContainTextAsync("Đã kiểm tra sao kê ca và chưa nhận tiền");
        }

        await App.RestartAsync();
        await Login();
        // Pending checkout restoration may navigate after login; wait for it before opening reconciliation.
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thanh toán", Exact = true })).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Navigate("/payment-reconciliation");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Đối soát thanh toán" })).ToBeVisibleAsync();
        row = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = code });
        await Expect(row).ToContainTextAsync("Đã điều tra");
        await Expect(row).ToContainTextAsync("Đã kiểm tra sao kê ca và chưa nhận tiền");
        await ObserveAsync("Sau khởi động lại, trạng thái và lý do điều tra vẫn được giữ nguyên.");
    }

    private async Task AssertPaymentSelectorsAsync()
    {
        var edc = Page.Locator("#edc-mode");
        await Expect(Page.GetByText("PayOS", new() { Exact = true }).Last).ToBeVisibleAsync();
        await Expect(Page.GetByText("Thủ công", new() { Exact = true })).ToHaveCountAsync(0);
        await Expect(Page.GetByText("VietQR", new() { Exact = false })).ToHaveCountAsync(0);
        await Expect(edc).ToHaveValueAsync("Integrated");
        await Expect(edc.Locator("xpath=..").Locator("[data-slot='select-value']")).ToHaveTextAsync("Tích hợp tự động");
    }

    private static async Task ObserveAsync(string message)
    {
        TestContext.Progress.WriteLine("[US25 observe] " + message);
        if (int.TryParse(Environment.GetEnvironmentVariable("POS_E2E_STEP_DELAY_MS"), out var delay) && delay > 0)
        {
            await Task.Delay(delay);
        }
    }

    private async Task ArrangePayOs(string scenario)
    {
        await StartWithEnvironment("/menu-management", new Dictionary<string, string> { ["POS_E2E_PAYOS"] = scenario });
        await Navigate("/menu-management");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Quản lý món" })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await CreateProduct();
        await new SqliteSettingsStore(Path.Combine(App.DataDirectory, "pos.db3")).SetPaymentSettingsAsync(new PaymentSettings(
            QrEnabled: true, SplitCashQrEnabled: true, QrProvider: "PayOS",
            ProviderBankAccountId: "e2e-client",
            ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey));
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
    }

}
