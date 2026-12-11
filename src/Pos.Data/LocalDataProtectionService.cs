using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

public sealed class LocalDataProtectionService(string dataDirectory, string databasePath, AuthSession? auth) : IDataProtectionService
{
    public const int CurrentFormatVersion = 1;
    public const int CurrentSchemaVersion = 1;
    private readonly string _statusPath = Path.Combine(dataDirectory, "backup-status.json");
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<BackupStatus> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        var status = await ReadStatusAsync(cancellationToken);
        return status with { RestorePending = File.Exists(PendingPath(dataDirectory)) };
    }

    public async Task SetScheduleAsync(BackupSchedule schedule, CancellationToken cancellationToken = default)
    {
        RequireManage();
        var current = await ReadStatusAsync(cancellationToken);
        await WriteStatusAsync(current with { Schedule = schedule.Validate() }, cancellationToken);
    }

    public async Task<string> CreateBackupAsync(string? destinationDirectory = null, bool automatic = false, CancellationToken cancellationToken = default)
    {
        if (!automatic) RequireManage();
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var status = await ReadStatusAsync(cancellationToken);
            var destination = ResolveDestination(destinationDirectory, status.Schedule.DestinationDirectory, "backups");
            Directory.CreateDirectory(destination);
            var now = DateTimeOffset.Now;
            var finalPath = UniquePackagePath(destination, $"pos-backup-{now:yyyyMMdd-HHmmss}", ".bbbackup");
            var tempPath = finalPath + ".partial";
            try
            {
                await CreatePackageAsync(tempPath, now, cancellationToken);
                File.Move(tempPath, finalPath, false);
                await WriteStatusAsync(status with { LastSuccessfulAt = now, LastBackupPath = finalPath, LastAttemptAt = now, LastError = null }, cancellationToken);
                return finalPath;
            }
            catch (Exception ex)
            {
                TryDelete(tempPath);
                await WriteStatusAsync(status with { LastAttemptAt = now, LastError = SafeError(ex) }, cancellationToken);
                throw;
            }
        }
        finally { _gate.Release(); }
    }

    public async Task<string?> CreateCloseShiftBackupIfConfiguredAsync(CancellationToken cancellationToken = default)
    {
        var status = await ReadStatusAsync(cancellationToken);
        if (!status.Schedule.Enabled || string.IsNullOrWhiteSpace(status.Schedule.DestinationDirectory)) return null;
        return await CreateBackupAsync(status.Schedule.DestinationDirectory, true, cancellationToken);
    }

    public async Task<BackupValidation> ValidateAsync(Stream package, CancellationToken cancellationToken = default)
    {
        try
        {
            using var archive = new ZipArchive(package, ZipArchiveMode.Read, true);
            var manifestEntry = archive.GetEntry("manifest.json") ?? throw new InvalidDataException("Backup thiếu manifest.");
            BackupManifest? manifest;
            await using (var stream = manifestEntry.Open())
                manifest = await JsonSerializer.DeserializeAsync<BackupManifest>(stream, cancellationToken: cancellationToken);
            if (manifest is null || manifest.FormatVersion != CurrentFormatVersion)
                throw new InvalidDataException("Phiên bản backup không tương thích.");
            if (manifest.SchemaVersion > CurrentSchemaVersion)
                throw new InvalidDataException("Database được tạo bởi phiên bản mới hơn ứng dụng hiện tại.");
            foreach (var file in manifest.Files)
            {
                var entry = archive.GetEntry(file.Path) ?? throw new InvalidDataException($"Backup thiếu file {file.Path}.");
                if (entry.Length != file.Length) throw new InvalidDataException($"Kích thước {file.Path} không khớp manifest.");
                await using var stream = entry.Open();
                if (!string.Equals(await Sha256Async(stream, cancellationToken), file.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"Checksum {file.Path} không hợp lệ.");
            }
            if (!manifest.Files.Any(x => x.Path == "data/pos.db3")) throw new InvalidDataException("Backup không có database.");
            return new(true, manifest);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new(false, null, SafeError(ex));
        }
    }

    public async Task<string> QueueRestoreAsync(Stream package, string confirmation, CancellationToken cancellationToken = default)
    {
        RequireManage();
        if (!string.Equals(confirmation.Trim(), "KHÔI PHỤC", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Nhập KHÔI PHỤC để xác nhận thay toàn bộ dữ liệu hiện tại.");
        if (HasUnresolvedPayment())
            throw new InvalidOperationException("Không thể khôi phục khi còn phiên thanh toán đang chờ hoặc chưa xác định. Hãy xử lý giao dịch trước.");
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var staging = Path.Combine(dataDirectory, ".restore-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            var packagePath = Path.Combine(staging, "restore.bbbackup");
            await using (var output = File.Create(packagePath)) await package.CopyToAsync(output, cancellationToken);
            await using (var input = File.OpenRead(packagePath))
            {
                var validation = await ValidateAsync(input, cancellationToken);
                if (!validation.IsValid) throw new InvalidDataException(validation.Error);
            }
            var safetyBackup = await CreateBackupWithoutGateAsync(Path.Combine(dataDirectory, "backups", "safety"), cancellationToken);
            ZipFile.ExtractToDirectory(packagePath, staging, true);
            var stagedDb = Path.Combine(staging, "data", "pos.db3");
            ValidateSqlite(stagedDb);
            var pending = new PendingRestore(staging, safetyBackup, await Sha256FileAsync(stagedDb, cancellationToken), DateTimeOffset.Now);
            await File.WriteAllTextAsync(PendingPath(dataDirectory), JsonSerializer.Serialize(pending), cancellationToken);
            return safetyBackup;
        }
        catch { throw; }
        finally { _gate.Release(); }
    }

    public async Task<string> ExportBusinessDataAsync(string? destinationDirectory = null, CancellationToken cancellationToken = default)
    {
        RequireManage();
        var destination = ResolveDestination(destinationDirectory, "", "exports");
        Directory.CreateDirectory(destination);
        var final = UniquePackagePath(destination, $"pos-export-{DateTimeOffset.Now:yyyyMMdd-HHmmss}", ".zip");
        var temp = final + ".partial";
        var snapshot = Path.Combine(Path.GetTempPath(), "pos-export-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            CreateDatabaseSnapshot(snapshot);
            using (var archive = ZipFile.Open(temp, ZipArchiveMode.Create))
            using (var db = new SQLiteConnection(snapshot, SQLiteOpenFlags.ReadOnly))
            {
                AddCsv(archive, "orders.csv", ["code", "placed_at", "status", "total", "cashier", "work_session"],
                    TableExists(db, "orders") ? db.Table<OrderRow>().ToList().Select(x => new[] { x.Code, x.PlacedAt, x.Status.ToString(CultureInfo.InvariantCulture), Invariant(x.Total), x.CashierName, x.WorkSessionId ?? "" }) : []);
                AddCsv(archive, "customers.csv", ["id", "name", "phone", "tier", "status"],
                    TableExists(db, "customers") ? db.Table<CustomerRow>().ToList().Select(x => new[] { x.Id, x.DisplayName, x.NormalizedPhone, x.TierName, x.Status.ToString(CultureInfo.InvariantCulture) }) : []);
                AddCsv(archive, "inventory-movements.csv", ["id", "ingredient_id", "type", "quantity_delta", "unit_cost", "reason", "reference", "created_at"],
                    TableExists(db, "inventory_movements") ? db.Table<InventoryMovementRow>().ToList().Select(x => new[] { x.Id, x.IngredientId, x.Type.ToString(CultureInfo.InvariantCulture), Invariant(x.QuantityDelta), Invariant(x.UnitCost), x.Reason, x.ReferenceId ?? "", x.CreatedAt }) : []);
                AddCsv(archive, "cash-ledger.csv", ["id", "type", "amount", "category", "reason", "actor", "approved_by", "work_session", "order", "created_at"],
                    TableExists(db, "cash_movements") ? db.Table<CashMovementRow>().ToList().Select(x => new[] { x.Id, x.Type.ToString(CultureInfo.InvariantCulture), Invariant(x.Amount), x.Category, x.Reason, x.ActorName, x.ApprovedByName ?? "", x.WorkSessionId, x.OrderCode ?? "", x.CreatedAt }) : []);
                AddCsv(archive, "financial-corrections.csv", ["id", "order", "type", "amount", "refund_method", "reason", "actor", "approved_by", "created_at"],
                    TableExists(db, "financial_corrections") ? db.Table<FinancialCorrectionRow>().ToList().Select(x => new[] { x.Id, x.OrderCode, x.Type.ToString(CultureInfo.InvariantCulture), Invariant(x.Amount), x.RefundMethod.ToString(CultureInfo.InvariantCulture), x.Reason, x.ActorName, x.ApprovedByName ?? "", x.CreatedAt }) : []);
                using var readme = archive.CreateEntry("README.txt").Open();
                readme.Write(Encoding.UTF8.GetBytes("Pos business data export\nEncoding: UTF-8\nAmounts: VND, invariant decimal format\n"));
            }
            File.Move(temp, final);
            return final;
        }
        finally { TryDelete(snapshot); TryDelete(temp); }
    }

    public async Task RunScheduledBackupIfDueAsync(CancellationToken cancellationToken = default)
    {
        var status = await ReadStatusAsync(cancellationToken);
        if (!status.Schedule.Enabled) return;
        if (status.LastSuccessfulAt is { } last && DateTimeOffset.Now - last < TimeSpan.FromHours(status.Schedule.IntervalHours)) return;
        try { await CreateBackupAsync(status.Schedule.DestinationDirectory, true, cancellationToken); }
        catch { /* persisted in status; UI presents actionable error */ }
    }

    public static void ApplyPendingRestore(string dataDirectory, string databasePath)
    {
        var pendingPath = PendingPath(dataDirectory);
        if (!File.Exists(pendingPath)) return;
        var pending = JsonSerializer.Deserialize<PendingRestore>(File.ReadAllText(pendingPath)) ?? throw new InvalidDataException("Restore pending không hợp lệ.");
        var source = Path.Combine(pending.StagingDirectory, "data", "pos.db3");
        if (!File.Exists(source) || !string.Equals(Sha256File(source), pending.DatabaseSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Database restore staging bị thay đổi hoặc hư hỏng.");
        ValidateSqlite(source);
        Directory.CreateDirectory(Path.GetDirectoryName(databasePath)!);
        var rollbackDb = databasePath + ".pre-restore";
        var targetAssets = Path.Combine(dataDirectory, "user-assets");
        var sourceAssets = Path.Combine(pending.StagingDirectory, "data", "user-assets");
        var rollbackAssets = Path.Combine(dataDirectory, ".user-assets-pre-restore");
        TryDelete(rollbackDb);
        if (Directory.Exists(rollbackAssets)) Directory.Delete(rollbackAssets, true);
        try
        {
            if (File.Exists(databasePath)) File.Replace(source, databasePath, rollbackDb, true);
            else File.Move(source, databasePath);
            if (Directory.Exists(targetAssets)) Directory.Move(targetAssets, rollbackAssets);
            if (Directory.Exists(sourceAssets)) Directory.Move(sourceAssets, targetAssets);
            var config = Path.Combine(pending.StagingDirectory, "data", "backup-status.json");
            if (File.Exists(config)) File.Copy(config, Path.Combine(dataDirectory, "backup-status.json"), true);
            File.Delete(pendingPath);
            Directory.Delete(pending.StagingDirectory, true);
            TryDelete(rollbackDb);
            if (Directory.Exists(rollbackAssets)) Directory.Delete(rollbackAssets, true);
        }
        catch
        {
            if (File.Exists(rollbackDb)) File.Replace(rollbackDb, databasePath, null, true);
            if (Directory.Exists(targetAssets)) Directory.Delete(targetAssets, true);
            if (Directory.Exists(rollbackAssets)) Directory.Move(rollbackAssets, targetAssets);
            throw;
        }
    }

    private async Task CreatePackageAsync(string outputPath, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tempDb = Path.Combine(Path.GetTempPath(), "pos-backup-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            CreateDatabaseSnapshot(tempDb);
            var files = new List<(string Source, string Entry)> { (tempDb, "data/pos.db3") };
            if (File.Exists(_statusPath)) files.Add((_statusPath, "data/backup-status.json"));
            var assetDir = Path.Combine(dataDirectory, "user-assets");
            if (Directory.Exists(assetDir)) files.AddRange(Directory.EnumerateFiles(assetDir, "*", SearchOption.AllDirectories)
                .Select(x => (x, "data/user-assets/" + Path.GetRelativePath(assetDir, x).Replace('\\', '/'))));
            var manifestFiles = new List<BackupFileEntry>();
            foreach (var file in files) manifestFiles.Add(new(file.Entry, new FileInfo(file.Source).Length, await Sha256FileAsync(file.Source, cancellationToken)));
            var storeIdentity = ReadStoreIdentityFromSnapshot(tempDb);
            var manifest = new BackupManifest(CurrentFormatVersion, CurrentSchemaVersion,
                typeof(LocalDataProtectionService).Assembly.GetName().Version?.ToString() ?? "0.0.0", now, manifestFiles, storeIdentity);
            using var archive = ZipFile.Open(outputPath, ZipArchiveMode.Create);
            foreach (var file in files) archive.CreateEntryFromFile(file.Source, file.Entry, CompressionLevel.Optimal);
            var entry = archive.CreateEntry("manifest.json", CompressionLevel.Optimal);
            await using var stream = entry.Open();
            await JsonSerializer.SerializeAsync(stream, manifest, cancellationToken: cancellationToken);
        }
        finally { TryDelete(tempDb); }
    }

    private async Task<string> CreateBackupWithoutGateAsync(string destination, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(destination);
        var path = Path.Combine(destination, $"safety-before-restore-{DateTimeOffset.Now:yyyyMMdd-HHmmss}.bbbackup");
        var temp = path + ".partial";
        await CreatePackageAsync(temp, DateTimeOffset.Now, cancellationToken);
        File.Move(temp, path);
        return path;
    }

    private static LocalStoreIdentity ReadStoreIdentityFromSnapshot(string snapshot)
    {
        try
        {
            using var db = new SQLiteConnection(snapshot, SQLiteOpenFlags.ReadOnly);
            if (!TableExists(db, "settings")) return new LocalStoreIdentity();
            var row = db.Find<SettingRow>("local-store-identity");
            return string.IsNullOrWhiteSpace(row?.StringValue)
                ? new LocalStoreIdentity()
                : (JsonSerializer.Deserialize<LocalStoreIdentity>(row.StringValue) ?? new LocalStoreIdentity()).Validate();
        }
        catch
        {
            return new LocalStoreIdentity();
        }
    }

    private void CreateDatabaseSnapshot(string destination)
    {
        if (!File.Exists(databasePath)) throw new InvalidOperationException("Database chưa tồn tại để sao lưu.");
        TryDelete(destination);
        using var source = new SQLiteConnection(databasePath, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.SharedCache);
        source.Backup(destination, "main");
        ValidateSqlite(destination);
    }
    internal static void ValidateSqlite(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length < 100) throw new InvalidDataException("Database backup không đọc được.");
        using var db = new SQLiteConnection(path, SQLiteOpenFlags.ReadOnly);
        var result = db.ExecuteScalar<string>("PRAGMA integrity_check");
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("SQLite integrity check thất bại.");
    }
    private async Task<BackupStatus> ReadStatusAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_statusPath)) return new(new BackupSchedule(DestinationDirectory: Path.Combine(dataDirectory, "backups")));
        try { return JsonSerializer.Deserialize<BackupStatus>(await File.ReadAllTextAsync(_statusPath, cancellationToken)) ?? new(new()); }
        catch (JsonException) { return new(new(), LastError: "Không đọc được cấu hình backup."); }
    }
    private async Task WriteStatusAsync(BackupStatus status, CancellationToken cancellationToken)
    {
        var temp = _statusPath + ".partial";
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(status), cancellationToken);
        File.Move(temp, _statusPath, true);
    }
    private string ResolveDestination(string? requested, string configured, string fallback) => Path.GetFullPath(
        !string.IsNullOrWhiteSpace(requested) ? requested.Trim() : !string.IsNullOrWhiteSpace(configured) ? configured : Path.Combine(dataDirectory, fallback));
    private static string UniquePackagePath(string directory, string name, string extension)
    {
        var path = Path.Combine(directory, name + extension);
        return File.Exists(path) ? Path.Combine(directory, $"{name}-{Guid.NewGuid():N}" + extension) : path;
    }
    private bool HasUnresolvedPayment() => HasUnresolvedPayment(databasePath);

    internal static bool HasUnresolvedPayment(string databasePath)
    {
        if (!File.Exists(databasePath)) return false;
        using var connection = new SQLiteConnection(databasePath, SQLiteOpenFlags.ReadOnly | SQLiteOpenFlags.SharedCache);
        var tableExists = connection.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'payment_sessions'") > 0;
        if (!tableExists) return false;
        return connection.Query<PaymentSessionRow>("SELECT * FROM payment_sessions")
            .Select(row => JsonSerializer.Deserialize<PaymentSession>(row.SessionJson))
            .Where(session => session is not null)
            .Any(session => session!.Status != PaymentSessionStatus.Paid &&
                (session.Status is PaymentSessionStatus.AwaitingPayment or PaymentSessionStatus.PartiallyPaid ||
                 session.Lines.Any(line => line.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown)));
    }

    private void RequireManage() { if (auth is null || !auth.HasPermission(PosPermission.DataBackupManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền sao lưu/khôi phục dữ liệu."); }
    private static string PendingPath(string directory) => Path.Combine(directory, "restore.pending.json");
    private static string SafeError(Exception ex) => ex switch
    {
        _ when ex.Message.Length > 0 && ex.Message.Length <= 300 && IsOperatorMessage(ex) => ex.Message,
        _ => "File .bbbackup không hợp lệ hoặc đã hỏng. Hãy chọn lại file sao lưu đúng định dạng."
    };

    /// <summary>Only our own Vietnamese validation messages may reach the operator verbatim.</summary>
    private static bool IsOperatorMessage(Exception ex)
        => ex is InvalidDataException or InvalidOperationException or IOException or UnauthorizedAccessException
           && !ex.GetType().Namespace!.StartsWith("System.IO.Compression", StringComparison.Ordinal)
           && ex.Message.Any(c => c > 0x7F);
    private static string Invariant(decimal value) => value.ToString("0.####", CultureInfo.InvariantCulture);
    private static string Csv(string? value) => $"\"{(value ?? "").Replace("\"", "\"\"")}\"";
    private static void AddCsv(ZipArchive archive, string name, string[] headers, IEnumerable<string[]> rows)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(true));
        writer.WriteLine(string.Join(',', headers.Select(Csv)));
        foreach (var row in rows) writer.WriteLine(string.Join(',', row.Select(Csv)));
    }
    private static bool TableExists(SQLiteConnection db, string table) => db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=?", table) > 0;
    private static async Task<string> Sha256FileAsync(string path, CancellationToken cancellationToken) { await using var stream = File.OpenRead(path); return await Sha256Async(stream, cancellationToken); }
    private static async Task<string> Sha256Async(Stream stream, CancellationToken cancellationToken) => Convert.ToHexString(await SHA256.HashDataAsync(stream, cancellationToken));
    private static string Sha256File(string path) { using var stream = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(stream)); }
    private static void TryDelete(string path) { try { if (File.Exists(path)) File.Delete(path); } catch { } }
    private sealed record PendingRestore(string StagingDirectory, string SafetyBackupPath, string DatabaseSha256, DateTimeOffset QueuedAt);
}
