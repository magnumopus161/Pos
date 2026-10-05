using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Pos.Core;

namespace Pos.Data;

/// <summary>
/// Local safety catch for supervised server retirement. The marker lives OUTSIDE the
/// backup data directory: restoring an old POS backup cannot silently remove it.
/// This is not a distributed lease; an operator with filesystem access can bypass it.
/// </summary>
public static class LocalHandoverFence
{
    public sealed record Receipt(string Id, DateTimeOffset FrozenAt, string TargetNote, string? BackupSha256 = null);

    public static string MarkerPath(string dataDirectory)
    {
        if (string.IsNullOrWhiteSpace(dataDirectory)) throw new ArgumentException("Data directory is required.", nameof(dataDirectory));
        var full = Path.GetFullPath(dataDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (string.IsNullOrEmpty(full) || Path.GetDirectoryName(full) is null)
            throw new ArgumentException("Data directory must have a parent.", nameof(dataDirectory));
        return full + ".handover-frozen";
    }

    public static void EnsureCanStart(string dataDirectory)
    {
        if (File.Exists(MarkerPath(dataDirectory)))
            throw new InvalidOperationException("Máy chủ POS cũ đã được khóa để bàn giao. Không khởi động/bán hàng trên bản dữ liệu này; chỉ quản trị viên được khôi phục sau khi xác nhận máy chủ mới đã dừng và đối soát dữ liệu.");
    }

    /// <summary>Requires the app to be stopped; independently acquires its exclusive local database lease.</summary>
    public static Receipt FreezeOffline(string dataDirectory, string targetNote)
    {
        if (string.IsNullOrWhiteSpace(targetNote) || targetNote.Length > 120 ||
            !File.Exists(Path.Combine(dataDirectory, "pos.db3")))
            throw new InvalidOperationException("Cần ghi đích bàn giao và có dữ liệu POS đã đóng trước khi khóa máy cũ.");
        using var lease = LocalDatabaseAuthorityLease.Acquire(dataDirectory);
        CheckSafeToFreeze(dataDirectory);
        return WriteReceipt(dataDirectory, targetNote, null);
    }

    /// <summary>
    /// Produces and validates a fresh backup while holding the exclusive writer lock, then
    /// freezes the source. The destination must be outside the POS data directory.
    /// The caller must retain the returned package path and verify it on the target.
    /// </summary>
    public static async Task<(Receipt Receipt, string BackupPath)> FreezeWithBackupAsync(
        string dataDirectory, string targetNote, string backupDirectory, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(targetNote) || targetNote.Length > 120 ||
            !File.Exists(Path.Combine(dataDirectory, "pos.db3")))
            throw new InvalidOperationException("Cần ghi đích bàn giao và có dữ liệu POS đã đóng trước khi khóa máy cũ.");
        var dataPath = Path.GetFullPath(dataDirectory);
        var backupPath = Path.GetFullPath(backupDirectory);
        var relative = Path.GetRelativePath(dataPath, backupPath);
        if (relative == "." || (!relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) &&
            relative != ".." && !Path.IsPathRooted(relative)))
            throw new InvalidOperationException("Backup bàn giao phải nằm ngoài thư mục POS.");
        using var lease = LocalDatabaseAuthorityLease.Acquire(dataDirectory);
        CheckSafeToFreeze(dataDirectory);
        cancellationToken.ThrowIfCancellationRequested();
        // Automatic backups deliberately bypass an in-app AuthSession here: this offline operation
        // requires filesystem access and an exclusive lease, not a running POS user session.
        var backup = new LocalDataProtectionService(dataDirectory, Path.Combine(dataDirectory, "pos.db3"), null);
        var package = await backup.CreateBackupAsync(backupPath, automatic: true, cancellationToken: cancellationToken);
        await using (var file = File.OpenRead(package))
        {
            var validation = await backup.ValidateAsync(file, cancellationToken);
            if (!validation.IsValid) throw new InvalidDataException(validation.Error);
        }
        await using var hashInput = File.OpenRead(package);
        var checksum = Convert.ToHexString(await SHA256.HashDataAsync(hashInput, cancellationToken));
        cancellationToken.ThrowIfCancellationRequested();
        return (WriteReceipt(dataDirectory, targetNote, checksum), package);
    }

    /// <summary>
    /// Imports a verified source snapshot into a NEW, stopped server profile. Directory.Move
    /// is the commit point; no current POS database or pending restore is ever overwritten.
    /// The receipt must be transferred independently and checked by the operator: it is not a signature.
    /// </summary>
    public static async Task<Receipt> ActivateFreshTargetAsync(string targetDirectory, string packagePath,
        string receiptPath, string expectedReceiptId, CancellationToken cancellationToken = default)
    {
        var target = Path.GetFullPath(targetDirectory);
        var package = Path.GetFullPath(packagePath);
        var receiptFile = Path.GetFullPath(receiptPath);
        using var lease = LocalDatabaseAuthorityLease.Acquire(target);
        if (Directory.Exists(target) || File.Exists(target) || File.Exists(MarkerPath(target)))
            throw new InvalidOperationException("Đích phải là profile POS mới chưa có dữ liệu hoặc khóa bàn giao; không ghi đè dữ liệu cũ.");
        var receipt = JsonSerializer.Deserialize<Receipt>(await File.ReadAllTextAsync(receiptFile, cancellationToken));
        if (receipt is null || receipt.Id != expectedReceiptId || receipt.Id.Length != 32 ||
            receipt.BackupSha256 is not { Length: 64 } || string.IsNullOrWhiteSpace(receipt.TargetNote))
            throw new InvalidDataException("Biên bản bàn giao hoặc mã xác nhận không hợp lệ.");
        byte[] expectedHash;
        try { expectedHash = Convert.FromHexString(receipt.BackupSha256); }
        catch (FormatException ex) { throw new InvalidDataException("Checksum biên bản không hợp lệ.", ex); }
        // Never re-open the operator's transfer file after checking its digest. A removable
        // drive/network path may be swapped between validation and extraction. Copy once into
        // private staging, then hold that snapshot exclusively until commit or cleanup.
        var staging = target + ".handover-staging-" + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(staging);
            var snapshotPath = Path.Combine(staging, "verified.bbbackup");
            using (var source = new FileStream(package, FileMode.Open, FileAccess.Read, FileShare.Read))
            await using (var destination = new FileStream(snapshotPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await source.CopyToAsync(destination, cancellationToken);
            using var snapshot = new FileStream(snapshotPath, FileMode.Open, FileAccess.Read,
                FileShare.None, 81920, FileOptions.SequentialScan);
            var actual = await SHA256.HashDataAsync(snapshot, cancellationToken);
            if (!CryptographicOperations.FixedTimeEquals(actual, expectedHash))
                throw new InvalidDataException("Backup không khớp SHA-256 trong biên bản; từ chối kích hoạt.");
            var service = new LocalDataProtectionService(target, Path.Combine(target, "pos.db3"), null);
            snapshot.Position = 0;
            var validation = await service.ValidateAsync(snapshot, cancellationToken);
            if (!validation.IsValid || validation.Manifest is null)
                throw new InvalidDataException(validation.Error ?? "Backup không hợp lệ.");
            var manifest = validation.Manifest;
            // Whitelist paths BEFORE extracting. Never unpack arbitrary zip members into a POS profile.
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in manifest.Files)
            {
                if (!names.Add(file.Path) || !SafeHandoverPath(file.Path))
                    throw new InvalidDataException("Backup chứa đường dẫn trùng hoặc không hợp lệ.");
            }
            snapshot.Position = 0;
            using (var archive = new ZipArchive(snapshot, ZipArchiveMode.Read, leaveOpen: true))
            {
                // Duplicate archive entries must not be resolved by GetEntry's first-match behavior.
                if (archive.Entries.Count != manifest.Files.Count + 1 ||
                    archive.Entries.Select(x => x.FullName).Distinct(StringComparer.Ordinal).Count() != archive.Entries.Count ||
                    archive.Entries.Any(x => x.FullName != "manifest.json" && !names.Contains(x.FullName)) ||
                    archive.Entries.Any(x => x.FullName != "manifest.json" && !manifest.Files.Any(f => f.Path == x.FullName && f.Length == x.Length)))
                    throw new InvalidDataException("Backup chứa file ngoài manifest hoặc tên trùng.");
                foreach (var file in manifest.Files.Where(x => x.Path != "data/backup-status.json"))
                {
                    var destination = Path.Combine(staging, file.Path.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    await using var source = archive.GetEntry(file.Path)!.Open();
                    await using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    await source.CopyToAsync(output, cancellationToken);
                    await output.FlushAsync(cancellationToken);
                }
            }
            LocalDataProtectionService.ValidateSqlite(Path.Combine(staging, "data", "pos.db3"));
            if (LocalDataProtectionService.HasUnresolvedPayment(Path.Combine(staging, "data", "pos.db3")))
                throw new InvalidDataException("Backup có thanh toán chưa rõ kết quả; không kích hoạt máy đích.");
            // The source's scheduled backup destination and last-success path are machine-specific.
            // The new server starts with automatic backup off until an operator configures it.
            await File.WriteAllTextAsync(Path.Combine(staging, "data", "backup-status.json"),
                JsonSerializer.Serialize(new BackupStatus(new BackupSchedule())), cancellationToken);
            await File.WriteAllTextAsync(Path.Combine(staging, "data", "handover-import.json"),
                JsonSerializer.Serialize(receipt), cancellationToken);
            // The archive excludes device-bound distribution state. A migrated shop must not
            // receive a fresh trial; the first status read is expired until a new signed licence
            // is imported. The pending marker is consumed by the first protected write.
            await File.WriteAllTextAsync(Path.Combine(staging, "data", ".distribution-state-initialized"),
                "v1", cancellationToken);
            await File.WriteAllTextAsync(Path.Combine(staging, "data", ".handover-entitlement-pending"),
                receipt.Id, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(target) || File.Exists(target))
                throw new InvalidOperationException("Profile đích xuất hiện trong khi chuẩn bị; từ chối ghi đè.");
            // Release the exclusively held snapshot before deleting the staging directory on Windows.
            snapshot.Dispose();
            Directory.Move(Path.Combine(staging, "data"), target);
            return receipt;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static bool SafeHandoverPath(string path)
    {
        if (path is "data/pos.db3" or "data/backup-status.json") return true;
        if (!path.StartsWith("data/user-assets/", StringComparison.Ordinal)) return false;
        var rest = path["data/user-assets/".Length..];
        return rest.Length > 0 && !rest.Split('/').Any(x => x is "" or "." or "..") &&
            !rest.Contains('\\') && !rest.Contains(':') && !rest.Any(char.IsControl);
    }

    private static void CheckSafeToFreeze(string dataDirectory)
    {
        if (File.Exists(MarkerPath(dataDirectory)))
            throw new InvalidOperationException("Máy chủ đã được khóa bàn giao.");
        if (File.Exists(Path.Combine(dataDirectory, "restore.pending.json")))
            throw new InvalidOperationException("Có khôi phục dữ liệu đang chờ; hoàn tất hoặc hủy theo quy trình trước khi bàn giao.");
        var databasePath = Path.Combine(dataDirectory, "pos.db3");
        LocalDataProtectionService.ValidateSqlite(databasePath);
        if (LocalDataProtectionService.HasUnresolvedPayment(databasePath))
            throw new InvalidOperationException("Còn phiên thanh toán chưa rõ kết quả; đối soát trước khi bàn giao máy chủ.");
    }

    private static Receipt WriteReceipt(string dataDirectory, string targetNote, string? backupSha256)
    {
        var receipt = new Receipt(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),
            DateTimeOffset.UtcNow, targetNote.Trim(), backupSha256);
        using var stream = new FileStream(MarkerPath(dataDirectory), FileMode.CreateNew, FileAccess.Write,
            FileShare.None, 4096, FileOptions.WriteThrough);
        JsonSerializer.Serialize(stream, receipt);
        stream.Flush(flushToDisk: true);
        return receipt;
    }

    /// <summary>Manual recovery only after confirming the replacement is shut down and its sales reconciled.</summary>
    public static void UnfreezeOffline(string dataDirectory, string receiptId, bool replacementStoppedAndReconciled)
    {
        if (!replacementStoppedAndReconciled || string.IsNullOrEmpty(receiptId))
            throw new InvalidOperationException("Chưa xác nhận máy chủ mới đã dừng và đã đối soát.");
        using var lease = LocalDatabaseAuthorityLease.Acquire(dataDirectory);
        var path = MarkerPath(dataDirectory);
        using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var receipt = JsonSerializer.Deserialize<Receipt>(stream);
            if (receipt?.Id != receiptId) throw new InvalidOperationException("Mã biên bản bàn giao không khớp.");
        }
        File.Delete(path);
    }
}
