using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable]
public sealed class WebViewBackupRestoreTests : WebViewFeatureFixture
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
        await Expect(Page.GetByText("Backup hợp lệ", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 30000 });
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
    public async Task Corrupt_backup_and_wrong_confirmation_are_rejected_then_valid_restore_can_be_retried()
    {
        await Start("open-shift", "/data-protection");
        await Navigate("/data-protection");

        // Tạo backup giả và chờ thao tác bất đồng bộ hoàn tất trước khi đọc filesystem.
        await Button("Sao lưu ngay").ClickAsync();
        await Expect(Page.GetByText("Đã tạo backup:", new() { Exact = false })).ToBeVisibleAsync();
        var backup = Directory.GetFiles(Path.Combine(App.DataDirectory, "backups"), "*.bbbackup").Single();

        // Thay file restore bằng payload hỏng trong bộ nhớ; không phụ thuộc file tương đối của test runner.
        await Page.Locator("#restore-file").SetInputFilesAsync(new FilePayload
        {
            Name = "invalid-file.bbbackup",
            MimeType = "application/octet-stream",
            Buffer = System.Text.Encoding.UTF8.GetBytes("not-a-backup")
        });

        await Expect(Page.GetByText("Backup hợp lệ", new() { Exact = false })).ToHaveCountAsync(0);
        await Expect(Page.GetByText("File backup không hợp lệ")).ToBeVisibleAsync();

        // Chọn lại backup hợp lệ rồi thử từ khóa xác nhận sai.
        await Page.Locator("#restore-file").SetInputFilesAsync(backup);
        await Expect(Page.GetByText("Backup hợp lệ", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        var identityConfirmation = Page.Locator("#restore-device-identity");
        if (await identityConfirmation.IsVisibleAsync()) await identityConfirmation.CheckAsync();
        await Page.Locator("#restore-confirmation").FillAsync("Sai từ khóa");
        await Button("Kiểm tra và chuẩn bị restore").ClickAsync();
        await Expect(Page.GetByText("Nhập KHÔI PHỤC để xác nhận thay toàn bộ dữ liệu hiện tại.", new() { Exact = true })).ToBeVisibleAsync();

        // Restore đúng
        await Page.Locator("#restore-file").SetInputFilesAsync(backup);
        await Page.Locator("#restore-confirmation").FillAsync("KHÔI PHỤC");
        await Button("Kiểm tra và chuẩn bị restore").ClickAsync();
        await Expect(Page.Locator("[data-slot='alert-description']").GetByText("Restore đã sẵn sàng", new() { Exact = false })).ToBeVisibleAsync();
    }
}