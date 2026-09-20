using System.Text;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewCommercialSafetyTests : WebViewFeatureFixture
{
    [Test]
    public async Task Backup_change_restore_roundtrip_recovers_database_and_assets()
    {
        const string before = "Món trước backup E2E";
        const string after = "Món sau backup E2E";
        await Start("open-shift", "/menu-management");
        await CreateProduct(before);
        var assets = Path.Combine(App.DataDirectory, "user-assets");
        Directory.CreateDirectory(assets);
        await File.WriteAllTextAsync(Path.Combine(assets, "operator-note.txt"), "before-backup");

        await Navigate("/data-protection");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Sao lưu & khôi phục", Exact = true })).ToBeVisibleAsync();
        await Button("Sao lưu ngay").ClickAsync();
        await Expect(Page.Locator("[data-slot='alert-description']").GetByText("Đã tạo backup:", new() { Exact = false })).ToBeVisibleAsync();
        var backup = Directory.GetFiles(Path.Combine(App.DataDirectory, "backups"), "*.bbbackup").Single();
        await DismissToasts();

        await Navigate("/menu-management");
        await Page.Locator("button[data-target='menu-product-editor']").First.ClickAsync();
        var productDialog = Dialog("menu-product-editor");
        await productDialog.Locator("#product-name").FillAsync(after);
        await productDialog.Locator("#product-price").FillAsync("50000");
        await productDialog.GetByLabel("Chọn danh mục món", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-category-list [data-slot='combobox-item']").Filter(new() { HasText = "Trà E2E" }).ClickAsync();
        await Button(productDialog, "Thêm món").ClickAsync();
        await Expect(productDialog).ToBeHiddenAsync();
        await File.WriteAllTextAsync(Path.Combine(assets, "operator-note.txt"), "after-backup");
        await Navigate("/data-protection");
        await Page.Locator("#restore-file").SetInputFilesAsync(backup);
        await Expect(Page.GetByText("Backup hợp lệ", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        var identityConfirmation = Page.Locator("#restore-device-identity");
        if (await identityConfirmation.IsVisibleAsync()) await identityConfirmation.CheckAsync();
        await Page.Locator("#restore-confirmation").FillAsync("KHÔI PHỤC");
        await Expect(Button("Kiểm tra và chuẩn bị restore")).ToBeEnabledAsync();
        await Button("Kiểm tra và chuẩn bị restore").ClickAsync();
        await Expect(Page.Locator("[data-slot='alert-description']").GetByText("Restore đã sẵn sàng", new() { Exact = false })).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        if (await Page.Locator("#opening-cash").IsVisibleAsync()) await OpenShift();
        await Navigate("/menu-management");
        await Expect(Button("Sửa món " + before)).ToBeVisibleAsync();
        await Expect(Button("Sửa món " + after)).ToHaveCountAsync(0);
        Assert.That(await File.ReadAllTextAsync(Path.Combine(assets, "operator-note.txt")), Is.EqualTo("before-backup"));
    }

    [Test]
    public async Task OneDrive_destination_is_detected_saved_and_used_after_restart()
    {
        var cloudRoot = Path.Combine(Path.GetTempPath(), $"pos-e2e-onedrive-{Guid.NewGuid():N}");
        Directory.CreateDirectory(cloudRoot);
        var environment = new Dictionary<string, string>
        {
            ["OneDrive"] = cloudRoot,
            ["OneDriveCommercial"] = cloudRoot,
            ["OneDriveConsumer"] = cloudRoot,
        };

        await StartWithEnvironment("/data-protection", environment);
        await Button("OneDrive").ClickAsync();
        var expected = Path.Combine(cloudRoot, "BeansAndBills", "Backups");
        await Expect(Page.Locator("#backup-directory")).ToHaveValueAsync(expected);
        await Expect(Page.Locator("#backup-directory")).ToHaveAttributeAsync("readonly", "");
        await Expect(Page.GetByRole(AriaRole.Button, new() { Name = "Chọn thư mục lưu backup", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Đã tìm thấy OneDrive", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("POS chỉ xác nhận file đã tạo trên máy.", new() { Exact = false })).ToBeVisibleAsync();

        await Page.Locator("#backup-enabled").CheckAsync();
        await Button("Lưu lịch backup").ClickAsync();
        await Expect(Page.GetByText("Đã lưu lịch backup.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Sao lưu thủ công")).ToBeVisibleAsync();
        await Button("Sao lưu thủ công").ClickAsync();
        await Expect(Page.Locator("[data-slot='alert-description']").GetByText("Đã tạo backup:", new() { Exact = false })).ToBeVisibleAsync();
        Assert.That(Directory.GetFiles(expected, "*.bbbackup"), Has.Length.EqualTo(1));
        Assert.That(Directory.GetFiles(expected, "*.partial"), Is.Empty);
        await DismissToasts();

        await App.RestartAsync();
        await Login();
        if (await Page.Locator("#opening-cash").IsVisibleAsync()) await OpenShift();
        await Navigate("/data-protection");
        await Expect(Page.Locator("button[data-backup-provider='onedrive']")).ToHaveAttributeAsync("aria-pressed", "true");
        await Expect(Page.Locator("#backup-directory")).ToHaveValueAsync(expected);
        await Expect(Page.Locator("#backup-enabled")).ToBeCheckedAsync();
    }

    [Test]
    public async Task Missing_cloud_client_keeps_backup_disabled_without_blocking_local_sales()
    {
        var missingRoot = Path.Combine(Path.GetTempPath(), $"pos-e2e-missing-onedrive-{Guid.NewGuid():N}");
        var environment = new Dictionary<string, string>
        {
            ["OneDrive"] = missingRoot,
            ["OneDriveCommercial"] = missingRoot,
            ["OneDriveConsumer"] = missingRoot,
        };

        await StartWithEnvironment("/data-protection", environment);
        await Expect(Page.GetByText("Backup tự động đang tắt.", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.Locator("#backup-enabled")).Not.ToBeCheckedAsync();

        await Button("OneDrive").ClickAsync();
        await Expect(Page.GetByText("Chưa tự tìm thấy thư mục đồng bộ", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("POS vẫn hoạt động offline", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.Locator("#backup-directory")).ToHaveValueAsync("");
        await Expect(Button("Sao lưu ngay")).ToBeDisabledAsync();
        await Expect(Button("Sao lưu thủ công")).ToBeDisabledAsync();
        await Expect(Button("Lưu lịch backup")).ToBeDisabledAsync();
        Assert.That(Directory.Exists(missingRoot), Is.False,
            "Selecting an unavailable provider must not create a folder or report a local backup success.");

        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Corrupt_backup_and_wrong_confirmation_are_rejected_then_valid_restore_can_be_retried()
    {
        await Start("open-shift", "/data-protection");
        await Page.Locator("#restore-file").SetInputFilesAsync(new FilePayload
        {
            Name = "corrupt.bbbackup",
            MimeType = "application/zip",
            Buffer = "not-a-backup"u8.ToArray(),
        });
        await Expect(Page.GetByText("Backup không hợp lệ", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Kiểm tra và chuẩn bị restore")).ToBeDisabledAsync();

        await Button("Sao lưu ngay").ClickAsync();
        await Expect(Page.Locator("[data-slot='alert-description']").GetByText("Đã tạo backup:", new() { Exact = false })).ToBeVisibleAsync();
        var backup = Directory.GetFiles(Path.Combine(App.DataDirectory, "backups"), "*.bbbackup").Single();
        await DismissToasts();
        await Page.Locator("#restore-file").SetInputFilesAsync(backup);
        await Expect(Page.GetByText("Backup hợp lệ", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        var identityConfirmation = Page.Locator("#restore-device-identity");
        if (await identityConfirmation.IsVisibleAsync()) await identityConfirmation.CheckAsync();
        await Page.Locator("#restore-confirmation").FillAsync("SAI");
        await Button("Kiểm tra và chuẩn bị restore").ClickAsync();
        await Expect(Page.GetByText("Nhập KHÔI PHỤC để xác nhận thay toàn bộ dữ liệu hiện tại.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Chờ khởi động lại", new() { Exact = true })).ToHaveCountAsync(0);

        await Navigate("/menu-management");
        await CreateProduct();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        await Navigate("/data-protection");
        await Page.Locator("#restore-file").SetInputFilesAsync(backup);
        await Expect(Page.GetByText("Backup hợp lệ", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        identityConfirmation = Page.Locator("#restore-device-identity");
        if (await identityConfirmation.IsVisibleAsync()) await identityConfirmation.CheckAsync();
        await Page.Locator("#restore-confirmation").FillAsync("KHÔI PHỤC");
        await Button("Kiểm tra và chuẩn bị restore").ClickAsync();
        await Expect(Page.GetByText("Không thể khôi phục khi còn phiên thanh toán đang chờ hoặc chưa xác định. Hãy xử lý giao dịch trước.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Chờ khởi động lại", new() { Exact = true })).ToHaveCountAsync(0);

        await Navigate("/checkout");
        await Page.GetByRole(AriaRole.Button, new() { Name = "Quay lại bán hàng", Exact = true }).ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        await Navigate("/data-protection");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Sao lưu & khôi phục", Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#restore-file").SetInputFilesAsync(backup);
        await Expect(Page.GetByText("Backup hợp lệ", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        identityConfirmation = Page.Locator("#restore-device-identity");
        if (await identityConfirmation.IsVisibleAsync()) await identityConfirmation.CheckAsync();
        await Page.Locator("#restore-confirmation").FillAsync("KHÔI PHỤC");
        await Button("Kiểm tra và chuẩn bị restore").ClickAsync();
        await Expect(Page.Locator("[data-slot='alert-description']").GetByText("Restore đã sẵn sàng", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Chờ khởi động lại", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Support_diagnostics_runs_test_job_and_exports_redacted_bundle_without_database()
    {
        await Start("open-shift", "/support");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Kiểm tra thiết bị", Exact = true })).ToBeVisibleAsync();
        await Page.Locator("#support-test-receiptprinter").ClickAsync();
        await Expect(Page.GetByText("Đạt", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("ID [a-f0-9]{8}"))).ToBeVisibleAsync();

        await Page.Locator("#support-export-bundle").ClickAsync();
        await Expect(Page.Locator("#support-bundle-result")).ToContainTextAsync("diagnostics-");
        var bundle = Directory.GetFiles(Path.Combine(App.DataDirectory, "support"), "diagnostics-*.zip").Single();
        using var archive = System.IO.Compression.ZipFile.OpenRead(bundle);
        Assert.That(archive.Entries.Select(entry => entry.FullName), Does.Contain("manifest.json"));
        Assert.That(archive.Entries.Select(entry => entry.FullName), Does.Not.Contain("pos.db3"));
    }

    [Test]
    public async Task Paid_order_prints_once_through_real_cross_escpos_tcp_emulator()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        await using var emulator = new EscPosTcpEmulator();
        await Start("open-shift", "/settings");

        await Page.Locator("#receipt-adapter").SelectOptionAsync(nameof(PrinterAdapterType.Tcp9100));
        await Page.Locator("#receipt-device-name").FillAsync("CrossEscPos E2E");
        await Page.Locator("#receipt-host").FillAsync("127.0.0.1");
        await Page.Locator("#receipt-port").FillAsync(emulator.Port.ToString());
        await Page.Locator("#receipt-timeout").FillAsync("5");
        await Button("Lưu máy in & HĐĐT").ClickAsync();
        await Expect(Page.GetByText("Đã lưu cấu hình máy in & HĐĐT.", new() { Exact = true })).ToBeVisibleAsync();

        await Navigate("/menu-management");
        await CreateProduct();
        await Navigate("/");
        await AddToCart("In qua giả lập ESC/POS");
        await Button("Hoàn tất").ClickAsync();
        var orderCode = await PayCash();
        var payload = await emulator.WaitForPayloadAsync(TimeSpan.FromSeconds(10));

        Assert.Multiple(() =>
        {
            Assert.That(payload.AsSpan(0, EscPos.Init.Length).SequenceEqual(EscPos.Init), Is.True, "The real app must initialize the ESC/POS printer.");
            Assert.That(CountSequence(payload, EscPos.PartialCut), Is.EqualTo(1), "A paid order must produce exactly one cut command.");
            Assert.That(emulator.Printer.ReceiptStack.Count(item => !item.IsEmpty), Is.EqualTo(1), "CrossEscPos must parse exactly one receipt.");
            Assert.That(emulator.Printer.ReceiptStack.First(item => !item.IsEmpty).GetTotalPrintHeight(), Is.GreaterThan(0));
        });

        var decoded = Encoding.GetEncoding(1258).GetString(payload).Normalize(NormalizationForm.FormC);
        Assert.That(decoded, Does.Contain(orderCode));
        Assert.That(decoded, Does.Contain(Product));
        var parsedText = emulator.ParsedText();
        Assert.That(parsedText, Does.Contain("HOÁ ĐƠN BÁN HÀNG"), "The emulator must decode Vietnamese receipt headings with the configured CP1258 table.");
        Assert.That(parsedText, Does.Contain(Product), "The emulator-rendered product name must retain every Vietnamese diacritic.");
        Assert.That(parsedText, Does.Contain("In qua giả lập ESC/POS"), "The emulator-rendered note must retain every Vietnamese diacritic.");
        Assert.That(parsedText, Does.Contain("Tạm tính"));
        Assert.That(parsedText, Does.Contain("Thuế VAT 8%"));
        Assert.That(parsedText, Does.Contain("TỔNG CỘNG"));
        Assert.That(parsedText, Does.Contain("Tiền mặt"));
        Assert.That(parsedText, Does.Contain("Khách đưa"));
        Assert.That(parsedText, Does.Contain("Tiền thối"));
        Assert.That(parsedText, Does.Contain("Cảm ơn quý khách!"));
        await Task.Delay(500);
        Assert.That(emulator.Payloads, Has.Count.EqualTo(1), "Auto-print must not duplicate the paid receipt.");

        var imagePath = emulator.RenderFirstReceipt(Path.Combine(TestContext.CurrentContext.WorkDirectory,
            "webview-artifacts", TestContext.CurrentContext.Test.Name, "cross-escpos-paid-receipt.png"));
        TestContext.AddTestAttachment(imagePath, "Receipt rendered by CrossEscPos 1.2.0 from the app TCP payload");
    }

    private static int CountSequence(byte[] payload, byte[] sequence)
    {
        var count = 0;
        for (var index = 0; index <= payload.Length - sequence.Length; index++)
            if (payload.AsSpan(index, sequence.Length).SequenceEqual(sequence)) count++;
        return count;
    }

    [Test]
    public async Task Paid_orders_can_be_voided_and_fully_refunded_with_exact_cash_reversals()
    {
        await ArrangeCheckout();
        var fullRefundCode = await PayCash();
        await ArrangeCheckoutFromSales();
        var voidCode = await PayCash();

        await ApplyFinancialCorrection(fullRefundCode, "Hoàn toàn bộ", "Hoàn toàn bộ do khách đổi ý");
        await ApplyFinancialCorrection(voidCode, "Hủy giao dịch", "Hủy giao dịch nhập nhầm");

        await Expect(Page.GetByText("Tổng điều chỉnh hôm nay", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("body")).ToContainTextAsync("108.000 ₫");
        await Expect(Page.Locator("body")).ToContainTextAsync("Số thao tác");
        await Expect(Page.Locator("body")).ToContainTextAsync("2");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = fullRefundCode })).ToContainTextAsync("Hoàn toàn bộ");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = voidCode })).ToContainTextAsync("Hủy giao dịch");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = fullRefundCode })).ToContainTextAsync("−54.000 ₫");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = voidCode })).ToContainTextAsync("−54.000 ₫");

        await Navigate("/cash-ledger");
        var ledger = Page.GetByRole(AriaRole.Table, new() { Name = "Sổ quỹ trong ca" });
        await Expect(ledger.GetByText(new System.Text.RegularExpressions.Regex("−54[.,]000"))).ToHaveCountAsync(2);
    }

    [Test]
    public async Task Paid_order_can_be_partially_refunded_and_cash_ledger_explains_the_reversal()
    {
        var code = await ArrangePaidOrderWithManyLinesForCorrectionDialog();
        await Navigate("/financial-corrections");
        await Page.Locator("button[data-target='financial-correction-editor']").ClickAsync();
        var dialog = Dialog("financial-correction-editor");
        await dialog.Locator("#correction-order-code").FillAsync(code);
        await Button(dialog, "Kiểm tra đơn").ClickAsync();
        await Button(dialog, "Hoàn một phần").ClickAsync();
        await dialog.Locator("#refund-line-0").ClickAsync();
        await dialog.EvaluateAsync("el => { el.style.height = '360px'; el.style.maxHeight = '360px'; }");
        var scrollViewport = dialog.Locator("[data-slot='scroll-area-viewport']");
        await Expect(scrollViewport).ToBeVisibleAsync();
        Assert.That(await scrollViewport.EvaluateAsync<bool>("el => el.scrollHeight > el.clientHeight"), Is.True,
            "Financial correction dialog body must become scrollable when content exceeds the available height.");
        await scrollViewport.EvaluateAsync("el => el.scrollTop = el.scrollHeight");
        Assert.That(await scrollViewport.EvaluateAsync<double>("el => el.scrollTop"), Is.GreaterThan(0));
        await Button(dialog, "Xác nhận hủy / hoàn tiền").ClickAsync();
        var reasonField = dialog.Locator("#correction-reason").Locator("xpath=ancestor::*[@data-slot='field'][1]");
        await Expect(reasonField).ToContainTextAsync("Lý do hủy/hoàn tiền là bắt buộc.");
        await dialog.Locator("#correction-reason").FillAsync("Khách trả lại món chưa sử dụng");
        await dialog.Locator("#correction-amount").FillAsync("0");
        await Button(dialog, "Xác nhận hủy / hoàn tiền").ClickAsync();
        var amountField = dialog.Locator("#correction-amount").Locator("xpath=ancestor::*[@data-slot='field'][1]");
        await Expect(amountField).ToContainTextAsync("Số tiền hoàn phải lớn hơn 0 và không vượt số tiền còn có thể hoàn.");
        await dialog.Locator("#correction-amount").FillAsync("54000");
        await Button(dialog, "Xác nhận hủy / hoàn tiền").ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(Page.GetByText($"Đã ghi Hoàn một phần cho {code}", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Hoàn tiền mặt", new() { Exact = false }).First).ToBeVisibleAsync();

        await Navigate("/cash-ledger");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Sổ quỹ", Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Hoàn tiền", new() { Exact = true }).First).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Table, new() { Name = "Sổ quỹ trong ca" }).GetByText(new System.Text.RegularExpressions.Regex("−54[.,]000"))).ToBeVisibleAsync();

        await Page.Locator("button[data-target='cash-movement-editor']").ClickAsync();
        var movement = Dialog("cash-movement-editor");
        await movement.Locator("#cash-amount").FillAsync("100000");
        await movement.Locator("#cash-category").FillAsync("Bổ sung tiền lẻ");
        await movement.Locator("#cash-reason").FillAsync("Bổ sung đầu ngày");
        await Button(movement, "Ghi sổ").ClickAsync();
        await Expect(Page.GetByText("Đã ghi movement vào sổ quỹ.")).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bổ sung tiền lẻ", new() { Exact = true })).ToBeVisibleAsync();
    }

    private async Task<string> ArrangePaidOrderWithManyLinesForCorrectionDialog()
    {
        await Start();
        await CreateProduct(Product, "50000");
        var extraProducts = Enumerable.Range(1, 7).Select(index => $"Món phụ hoàn tiền E2E {index}").ToArray();
        foreach (var product in extraProducts) await CreateAdditionalProduct(product, "1000");
        await Navigate("/");
        await AddToCart(product: Product);
        foreach (var product in extraProducts) await AddToCart(product: product);
        await Button("Hoàn tất").ClickAsync();
        return await PayCash();
    }

    private async Task CreateAdditionalProduct(string name, string price)
    {
        await Page.Locator("button[data-target='menu-product-editor']:visible").First.ClickAsync();
        await Page.Locator("#product-name").FillAsync(name);
        await Page.Locator("#product-price").FillAsync(price);
        await Page.GetByLabel("Chọn danh mục món", new() { Exact = true }).ClickAsync();
        await Page.Locator("#product-category-list [data-slot='combobox-item']").Filter(new() { HasText = "Trà E2E" }).ClickAsync();
        await Button(Dialog("menu-product-editor"), "Thêm món").ClickAsync();
        await Expect(Dialog("menu-product-editor")).ToBeHiddenAsync();
        await Expect(Button("Sửa món " + name)).ToBeVisibleAsync();
    }

    [Test]
    public async Task Financial_corrections_support_qr_transfer_for_full_partial_and_cancel_and_close_dialog()
    {
        await ArrangeCheckout();
        var fullRefundCode = await PayManual("QR", "US16-FULL-QR");
        await ArrangeCheckoutFromSales();
        var partialRefundCode = await PayManual("QR", "US16-PARTIAL-QR");
        await ArrangeCheckoutFromSales();
        var cancelCode = await PayManual("QR", "US16-CANCEL-QR");

        await ApplyFinancialCorrection(fullRefundCode, "Hoàn toàn bộ", "QR hoàn toàn bộ", "QR");
        await ApplyFinancialCorrection(partialRefundCode, "Hoàn một phần", "QR hoàn một phần", "QR", partial: true);
        await ApplyFinancialCorrection(cancelCode, "Hủy giao dịch", "QR hủy giao dịch", "QR");

        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = fullRefundCode })).ToContainTextAsync("Hoàn QR/chuyển khoản");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = partialRefundCode })).ToContainTextAsync("Hoàn QR/chuyển khoản");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = cancelCode })).ToContainTextAsync("Hoàn QR/chuyển khoản");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = fullRefundCode })).ToContainTextAsync("−54.000 ₫");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = partialRefundCode })).ToContainTextAsync("−54.000 ₫");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = cancelCode })).ToContainTextAsync("−54.000 ₫");
        await Expect(Dialog("financial-correction-editor")).ToBeHiddenAsync();
    }

    private async Task<string> PayManual(string method, string reference)
    {
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
        var code = (await Page.Locator("header p").InnerTextAsync()).Trim();
        await Button(method).ClickAsync();
        await Page.Locator("#payment-reference").FillAsync(reference);
        await Page.GetByRole(AriaRole.Checkbox).CheckAsync();
        await Expect(Button("Xác nhận thanh toán")).ToBeEnabledAsync();
        await Button("Xác nhận thanh toán").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
        return code;
    }

    private async Task ArrangeCheckoutFromSales()
    {
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        await Expect(Page.Locator("header p")).ToContainTextAsync("ORD-");
    }

    private async Task DismissToasts()
    {
        await Page.EvaluateAsync("() => document.querySelectorAll('.toastify .toast-close').forEach(button => button.click())");
        await Expect(Page.Locator(".toastify")).ToHaveCountAsync(0);
    }

    private async Task ApplyFinancialCorrection(string code, string type, string reason, string method = "Tiền mặt", bool partial = false)
    {
        await Navigate("/financial-corrections");
        await Page.Locator("button[data-target='financial-correction-editor']").ClickAsync();
        var dialog = Dialog("financial-correction-editor");
        await dialog.Locator("#correction-order-code").FillAsync(code);
        await Button(dialog, "Kiểm tra đơn").ClickAsync();
        await Button(dialog, type).ClickAsync();
        if (partial) await dialog.Locator("#refund-line-0").ClickAsync();
        await Button(dialog, method).ClickAsync();
        await dialog.Locator("#correction-reason").FillAsync(reason);
        await Button(dialog, "Xác nhận hủy / hoàn tiền").ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
        await Expect(Page.GetByText($"Đã ghi {type} cho {code}", new() { Exact = false })).ToBeVisibleAsync();
    }
}
