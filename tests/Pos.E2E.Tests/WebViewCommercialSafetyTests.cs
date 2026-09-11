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
        await Expect(Page.GetByText("Đã tạo backup:", new() { Exact = false })).ToBeVisibleAsync();
        var backup = Directory.GetFiles(Path.Combine(App.DataDirectory, "backups"), "*.bbbackup").Single();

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
        await Expect(Page.GetByText("Restore đã sẵn sàng", new() { Exact = false })).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        if (await Page.Locator("#opening-cash").IsVisibleAsync()) await OpenShift();
        await Navigate("/menu-management");
        await Expect(Button("Sửa món " + before)).ToBeVisibleAsync();
        await Expect(Button("Sửa món " + after)).ToHaveCountAsync(0);
        Assert.That(await File.ReadAllTextAsync(Path.Combine(assets, "operator-note.txt")), Is.EqualTo("before-backup"));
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
    public async Task Paid_order_can_be_partially_refunded_and_cash_ledger_explains_the_reversal()
    {
        await ArrangeCheckout();
        var code = await PayCash();
        await Navigate("/financial-corrections");
        await Page.Locator("button[data-target='financial-correction-editor']").ClickAsync();
        var dialog = Dialog("financial-correction-editor");
        await dialog.Locator("#correction-order-code").FillAsync(code);
        await Button(dialog, "Kiểm tra đơn").ClickAsync();
        await Button(dialog, "Hoàn một phần").ClickAsync();
        await dialog.Locator("#refund-line-0").ClickAsync();
        await dialog.Locator("#correction-reason").FillAsync("Khách trả lại món chưa sử dụng");
        await Button(dialog, "Xác nhận adjustment").ClickAsync();
        await Expect(dialog.GetByText($"Đã ghi Hoàn một phần cho {code}", new() { Exact = false })).ToBeVisibleAsync();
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
}
