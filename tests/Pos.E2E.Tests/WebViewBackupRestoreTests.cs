using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;
using Pos.Core;
using Pos.Data;
using Pos.Tests;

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
    public async Task Frozen_source_package_activates_a_fresh_profile_that_sells_without_and_after_signed_reissue()
    {
        const string migratedProduct = "Món bàn giao E2E";
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var root = Path.Combine(Path.GetTempPath(), "pos-webview-e2e", Guid.NewGuid().ToString("N"));
        var sourceData = Path.Combine(root, "old", "data");
        var targetRoot = Path.Combine(root, "new");
        var targetData = Path.Combine(targetRoot, "data");
        try
        {
            await Start("open-shift", "/menu-management");
            await CreateProduct(migratedProduct);
            await Navigate("/data-protection");
            await Button("Sao lưu ngay").ClickAsync();
            await Expect(Page.GetByText("Đã tạo backup:", new() { Exact = false })).ToBeVisibleAsync();
            var uiBackup = Directory.GetFiles(Path.Combine(App.DataDirectory, "backups"), "*.bbbackup").Single();
            System.IO.Compression.ZipFile.ExtractToDirectory(uiBackup, Path.Combine(root, "old"));
            await App.DisposeAsync();
            App = null!;
            var (receipt, package) = await LocalHandoverFence.FreezeWithBackupAsync(sourceData, "new Windows test server", Path.Combine(root, "transfer"));
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.EnsureCanStart(sourceData));
            await LocalHandoverFence.ActivateFreshTargetAsync(targetData, package, LocalHandoverFence.MarkerPath(sourceData), receipt.Id);
            await using (var replacement = await WebViewApp.StartExistingAsync(targetRoot,
                new Dictionary<string, string> { ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem() }))
            {
                var page = replacement.Page;
                await Expect(page.Locator("#username")).ToBeVisibleAsync();
                await page.Locator("#username").FillAsync("admin-e2e");
                await page.Locator("#password").FillAsync(Password);
                await page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập", Exact = true }).ClickAsync();
                // Licence enforcement removed (owner decision 2026-10-26): a handed-over profile without an
                // entitlement is never sale-blocked; the reissue below is informational only.
                await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Bán hàng", Exact = true })).ToBeVisibleAsync();
                await Expect(page.Locator("#license-sale-blocked")).ToHaveCountAsync(0);
                await page.EvaluateAsync("route => Blazor.navigateTo(route)", "/menu-management");
                await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Sửa món " + migratedProduct, Exact = true }))
                    .ToBeVisibleAsync(); // migrated catalogue remains available
                await page.EvaluateAsync("route => Blazor.navigateTo(route)", "/support");
                await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Kiểm tra thiết bị", Exact = true })).ToBeVisibleAsync();
                await Expect(page.Locator("#distribution-status")).ToContainTextAsync("Không yêu cầu bản quyền");
                var now = DateTimeOffset.UtcNow;
                var envelope = TestSignedEnvelopeSigner.Sign(new LicenseEntitlement("reissued-test-shop", "Standard",
                    now.AddMinutes(-1), now.AddMonths(1)), signer);
                var licence = Path.Combine(root, "test-reissued.bblicense");
                await File.WriteAllTextAsync(licence, JsonSerializer.Serialize(envelope));
                await page.Locator("#distribution-license-file").SetInputFilesAsync(licence);
                await page.Locator("#distribution-import-license").ClickAsync();
                await Expect(page.Locator("#distribution-status")).ToContainTextAsync("Hoạt động");
                await page.EvaluateAsync("route => Blazor.navigateTo(route)", "/menu-management");
                await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Sửa món " + migratedProduct, Exact = true }))
                    .ToBeVisibleAsync(new() { Timeout = 30000 });
                await Expect(page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
                await replacement.RestartAsync();
                page = replacement.Page;
                await Expect(page.Locator("#username")).ToBeVisibleAsync();
                await page.Locator("#username").FillAsync("admin-e2e");
                await page.Locator("#password").FillAsync(Password);
                await page.GetByRole(AriaRole.Button, new() { Name = "Đăng nhập", Exact = true }).ClickAsync();
                await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Bán hàng", Exact = true })).ToBeVisibleAsync();
                await page.EvaluateAsync("route => Blazor.navigateTo(route)", "/menu-management");
                await Expect(page.GetByRole(AriaRole.Button, new() { Name = "Sửa món " + migratedProduct, Exact = true }))
                    .ToBeVisibleAsync(new() { Timeout = 30000 });
            }
            using (var db = new SQLite.SQLiteConnection(Path.Combine(targetData, "pos.db3"), SQLite.SQLiteOpenFlags.ReadOnly))
                Assert.That(db.ExecuteScalar<int>("SELECT COUNT(*) FROM products WHERE Name = ?", migratedProduct), Is.EqualTo(1));
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.EnsureCanStart(sourceData));
        }
        finally
        {
            // WebView2 Crashpad can retain its profile briefly after the POS process exits.
            for (var attempt = 0; attempt < 20 && Directory.Exists(root); attempt++)
            {
                try { Directory.Delete(root, recursive: true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 19) TestContext.Progress.WriteLine($"WebView2 Crashpad cleanup pending for disposable profile {root}: {ex.Message}");
                    else await Task.Delay(250);
                }
            }
        }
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