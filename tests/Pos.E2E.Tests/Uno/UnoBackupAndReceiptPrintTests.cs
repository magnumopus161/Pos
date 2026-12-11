using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

/// <summary>
/// Software-only data-protection and printing paths. These prove the app produces a verified backup
/// package and a real ESC/POS preview artefact, which is everything that can be verified without a
/// physical receipt printer; physical output stays a manual/hardware gate.
/// </summary>
[TestFixture]
[Category("Uno")]
[Category("Functional")]
[NonParallelizable]
public sealed class UnoBackupAndReceiptPrintTests
{
    [Test]
    public async Task Backup_CreateFromDataProtectionPage_WritesVerifiedPackage()
    {
        var destination = Path.Combine(Path.GetTempPath(), "pos-uno-backup-e2e", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(destination);

        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
            await new SqliteProductStore(dbPath).AllAsync();
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Sao lưu dữ liệu", "Sao lưu & xuất dữ liệu");
            await app.Ui.SetEditValueAsync(0, destination);
            await app.Ui.ClickByTextAsync("Tạo backup ngay", exactMatch: true);
            await app.Ui.WaitForTextAsync("Đã tạo backup");

            var packages = Directory.GetFiles(destination, "*.bbbackup", SearchOption.AllDirectories);
            Assert.That(packages, Is.Not.Empty, "Backup action must write a .bbbackup package.");

            // The package must be a real archive with a manifest, not an empty placeholder.
            var bytes = await File.ReadAllBytesAsync(packages[0]);
            Assert.That(bytes.Length, Is.GreaterThan(1024));
            Assert.That(bytes[0], Is.EqualTo((byte)'P'));
            Assert.That(bytes[1], Is.EqualTo((byte)'K'));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
            UnoUiDriver.CleanupDirectory(destination);
        }
    }

    [Test]
    public async Task Restore_InvalidFile_IsRejectedBeforeAnyWrite()
    {
        var bogus = Path.Combine(Path.GetTempPath(), $"pos-uno-bogus-{Guid.NewGuid():N}.bbbackup");
        await File.WriteAllTextAsync(bogus, "not-a-backup");

        try
        {
            await using var app = await UnoDesktopApp.StartAsync();
            await app.Ui.SetupLoginAndOpenShiftAsync();

            await app.Ui.NavigateAndAssertAsync("Sao lưu dữ liệu", "Khôi phục từ bản sao lưu");
            await app.Ui.SetEditValueAsync(2, bogus);
            await app.Ui.ClickByTextAsync("Kiểm tra file", exactMatch: true);

            var texts = await app.Ui.WaitForAnyTextAsync(["không hợp lệ", "Không đọc được", "không đúng"]);
            Assert.That(texts.Any(t => t.Contains("không hợp lệ", StringComparison.OrdinalIgnoreCase)
                                    || t.Contains("Không đọc được", StringComparison.OrdinalIgnoreCase)
                                    || t.Contains("không đúng", StringComparison.OrdinalIgnoreCase)), Is.True,
                "A corrupt package must be explained in Vietnamese, not with a raw archive exception.");

            // Nothing may be queued for restore from a file that failed validation.
            var pending = Path.Combine(Path.GetDirectoryName(app.DatabasePath)!, "restore.pending.json");
            Assert.That(File.Exists(pending), Is.False);
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(Path.GetDirectoryName(bogus));
        }
    }

    [Test]
    public async Task ReceiptPrint_FilePreviewAdapter_ProducesEscPosArtifact()
    {
        var root = await UnoUiDriver.PrepareSeededProfileAsync(async dbPath =>
        {
            await UnoTestSeeds.SeedAdminAsync(dbPath);
        });

        try
        {
            await using var app = await UnoDesktopApp.StartExistingAsync(root);
            await app.Ui.LoginAsync("admin", "123456");
            await app.Ui.OpenShiftIfPromptedAsync();

            await app.Ui.NavigateAndAssertAsync("Cài đặt", "Chính sách thuế VAT toàn cửa hàng");
            await app.Ui.ClickByTextAsync("Máy in & HĐĐT", exactMatch: true);
            if (!app.Ui.HasText("Đơn vị bán hàng & Máy in hóa đơn"))
            {
                await Task.Delay(400);
                await app.Ui.ClickByTextAsync("Máy in & HĐĐT", exactMatch: true);
            }
            await app.Ui.WaitForTextAsync("Đơn vị bán hàng & Máy in hóa đơn");
            await app.Ui.ClickByTextAsync("In thử bill", exactMatch: true);
            await app.Ui.WaitForTextAsync("file preview");

            var receiptFolder = Path.Combine(Path.GetDirectoryName(app.DatabasePath)!, "receipts");
            var artefacts = Directory.Exists(receiptFolder)
                ? Directory.GetFiles(receiptFolder, "TEST-PRINT*")
                : [];
            Assert.That(artefacts, Is.Not.Empty, "FilePreview printing must write an ESC/POS artefact for inspection.");
            var binary = artefacts.FirstOrDefault(p => p.EndsWith(".bin", StringComparison.OrdinalIgnoreCase));
            Assert.That(binary, Is.Not.Null, "Preview must include the raw ESC/POS byte stream, not only text.");
            var content = await File.ReadAllBytesAsync(binary!);
            Assert.That(content.Length, Is.GreaterThan(8));
            // ESC @ initialises the printer; a preview without it is not a usable ESC/POS stream.
            Assert.That(content[0], Is.EqualTo((byte)0x1B));
        }
        finally
        {
            UnoUiDriver.CleanupDirectory(root);
        }
    }
}
