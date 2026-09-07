using Microsoft.Playwright;
using NUnit.Framework;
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
        await Page.Locator("#restore-confirmation").FillAsync("KHÔI PHỤC");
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
