using Pos.Data;
using SQLite;
using System.Text.Json;
using System.Diagnostics;

namespace Pos.Core.Tests;

public sealed class LocalHandoverFenceTests
{
    [Fact]
    public void Freeze_blocks_old_server_after_restore_until_explicit_reconciled_release()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-handover-" + Guid.NewGuid().ToString("N"));
        var data = Path.Combine(root, "POS");
        try
        {
            Directory.CreateDirectory(data);
            CreateDatabase(data);
            var receipt = LocalHandoverFence.FreezeOffline(data, "new-server-test");
            Assert.True(File.Exists(LocalHandoverFence.MarkerPath(data)));
            Assert.False(File.Exists(Path.Combine(data, ".handover-frozen"))); // not in app backup
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.EnsureCanStart(data));
            Directory.Delete(data, recursive: true);
            Directory.CreateDirectory(data);
            File.WriteAllText(Path.Combine(data, "pos.db3"), "restored old backup");
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.EnsureCanStart(data));
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.UnfreezeOffline(data, receipt.Id, false));
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.UnfreezeOffline(data, "wrong", true));
            LocalHandoverFence.UnfreezeOffline(data, receipt.Id, true);
            LocalHandoverFence.EnsureCanStart(data);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Freeze_and_unfreeze_refuse_while_live_server_holds_local_authority()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-handover-" + Guid.NewGuid().ToString("N"));
        var data = Path.Combine(root, "POS");
        try
        {
            Directory.CreateDirectory(data);
            CreateDatabase(data);
            using (LocalDatabaseAuthorityLease.Acquire(data))
                Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.FreezeOffline(data, "target"));
            var receipt = LocalHandoverFence.FreezeOffline(data, "target");
            using (LocalDatabaseAuthorityLease.Acquire(data))
                Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.UnfreezeOffline(data, receipt.Id, true));
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.EnsureCanStart(data));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void Freeze_refuses_corrupt_database_pending_restore_and_unresolved_payment()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-handover-" + Guid.NewGuid().ToString("N"));
        var data = Path.Combine(root, "POS");
        try
        {
            Directory.CreateDirectory(data);
            var dbPath = Path.Combine(data, "pos.db3");
            File.WriteAllText(dbPath, "not SQLite");
            Assert.ThrowsAny<Exception>(() => LocalHandoverFence.FreezeOffline(data, "target"));
            Assert.False(File.Exists(LocalHandoverFence.MarkerPath(data)));
            File.Delete(dbPath);
            CreateDatabase(data);
            var restore = Path.Combine(data, "restore.pending.json");
            File.WriteAllText(restore, "pending");
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.FreezeOffline(data, "target"));
            File.Delete(restore);
            using (var db = new SQLiteConnection(dbPath))
            {
                db.Execute("CREATE TABLE payment_sessions (Id TEXT PRIMARY KEY, OrderCode TEXT, Status INTEGER, SessionJson TEXT, UpdatedAt TEXT)");
                var session = PaymentSession.Create("ORDER", 1000, "cashier", "Cashier", "shift");
                db.Execute("INSERT INTO payment_sessions VALUES (?, ?, ?, ?, ?)", session.Id, session.OrderCode,
                    (int)session.Status, JsonSerializer.Serialize(session), session.UpdatedAt.ToString("O"));
            }
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.FreezeOffline(data, "target"));
            Assert.False(File.Exists(LocalHandoverFence.MarkerPath(data)));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task Offline_backup_is_fresh_verified_outside_data_and_bound_to_retirement_receipt()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-handover-" + Guid.NewGuid().ToString("N"));
        var data = Path.Combine(root, "POS");
        var destination = Path.Combine(root, "transfer");
        try
        {
            Directory.CreateDirectory(data);
            CreateDatabase(data);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
                await new LocalDataProtectionService(data, Path.Combine(data, "pos.db3"), null)
                    .CreateBackupAsync(destination, automatic: false));
            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await LocalHandoverFence.FreezeWithBackupAsync(data, "new-host", Path.Combine(data, "backups")));
            Assert.False(File.Exists(LocalHandoverFence.MarkerPath(data)));
            using (LocalDatabaseAuthorityLease.Acquire(data))
                await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                    await LocalHandoverFence.FreezeWithBackupAsync(data, "new-host", destination));
            Assert.False(Directory.Exists(destination));
            Assert.False(File.Exists(LocalHandoverFence.MarkerPath(data)));
            var (receipt, package) = await LocalHandoverFence.FreezeWithBackupAsync(data, "new-host", destination);
            Assert.StartsWith(destination, package, StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(package));
            await using (var hashInput = File.OpenRead(package))
                Assert.Equal(Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(hashInput)), receipt.BackupSha256);
            Assert.True(File.Exists(LocalHandoverFence.MarkerPath(data)));
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.EnsureCanStart(data));
            Assert.Equal(receipt, JsonSerializer.Deserialize<LocalHandoverFence.Receipt>(File.ReadAllText(LocalHandoverFence.MarkerPath(data))));
            var extracted = Path.Combine(root, "replacement-staging");
            System.IO.Compression.ZipFile.ExtractToDirectory(package, extracted);
            using (var restored = new SQLiteConnection(Path.Combine(extracted, "data", "pos.db3"), SQLiteOpenFlags.ReadOnly))
            {
                Assert.Equal("ok", restored.ExecuteScalar<string>("PRAGMA integrity_check"));
                Assert.Equal(1, restored.ExecuteScalar<int>("SELECT COUNT(*) FROM proof"));
            }
            Assert.False(File.Exists(LocalHandoverFence.MarkerPath(Path.Combine(extracted, "data"))));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task Operator_cli_creates_verified_backup_and_fences_source_only_after_explicit_confirmation()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-handover-cli-" + Guid.NewGuid().ToString("N"));
        var data = Path.Combine(root, "POS");
        var destination = Path.Combine(root, "external-backup");
        try
        {
            Directory.CreateDirectory(data);
            CreateDatabase(data);
            Assert.Equal(2, await InvokeToolAsync(data, destination, "no"));
            Assert.False(File.Exists(LocalHandoverFence.MarkerPath(data)));
            Assert.False(Directory.Exists(destination));
            Assert.Equal(0, await InvokeToolAsync(data, destination, "RETIRE OLD SERVER"));
            var receipt = JsonSerializer.Deserialize<LocalHandoverFence.Receipt>(File.ReadAllText(LocalHandoverFence.MarkerPath(data)));
            Assert.NotNull(receipt);
            var package = Assert.Single(Directory.GetFiles(destination, "*.bbbackup"));
            await using var stream = File.OpenRead(package);
            Assert.Equal(Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream)), receipt.BackupSha256);
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.EnsureCanStart(data));
            var target = Path.Combine(root, "replacement-POS");
            var receiptPath = LocalHandoverFence.MarkerPath(data);
            Assert.Equal(2, await InvokeActivateAsync(target, package, receiptPath, receipt.Id, "cancel"));
            Assert.False(Directory.Exists(target));
            Assert.Equal(0, await InvokeActivateAsync(target, package, receiptPath, receipt.Id, "ACTIVATE REPLACEMENT"));
            using var restored = new SQLiteConnection(Path.Combine(target, "pos.db3"), SQLiteOpenFlags.ReadOnly);
            Assert.Equal("source-record", restored.ExecuteScalar<string>("SELECT Value FROM proof"));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task Fresh_target_import_requires_matching_receipt_and_never_overwrites_an_existing_profile()
    {
        var root = Path.Combine(Path.GetTempPath(), "pos-handover-target-" + Guid.NewGuid().ToString("N"));
        var source = Path.Combine(root, "source");
        var target = Path.Combine(root, "target");
        try
        {
            Directory.CreateDirectory(source);
            CreateDatabase(source);
            var assets = Path.Combine(source, "user-assets");
            Directory.CreateDirectory(assets);
            await File.WriteAllTextAsync(Path.Combine(assets, "note.txt"), "source-asset");
            await File.WriteAllTextAsync(Path.Combine(source, "backup-status.json"),
                JsonSerializer.Serialize(new BackupStatus(new BackupSchedule(true, 1, "source-only-backups"))));
            var (receipt, package) = await LocalHandoverFence.FreezeWithBackupAsync(source, "replacement", Path.Combine(root, "transfer"));
            var receiptPath = LocalHandoverFence.MarkerPath(source);
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                LocalHandoverFence.ActivateFreshTargetAsync(target, package, receiptPath, "wrong"));
            Assert.False(Directory.Exists(target));
            using (LocalDatabaseAuthorityLease.Acquire(target))
                await Assert.ThrowsAsync<InvalidOperationException>(() =>
                    LocalHandoverFence.ActivateFreshTargetAsync(target, package, receiptPath, receipt.Id));
            Assert.False(Directory.Exists(target));
            var altered = Path.Combine(root, "altered.bbbackup");
            File.Copy(package, altered);
            await using (var output = File.Open(altered, FileMode.Append)) await output.WriteAsync("tampered"u8.ToArray());
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                LocalHandoverFence.ActivateFreshTargetAsync(target, altered, receiptPath, receipt.Id));
            Assert.False(Directory.Exists(target));
            Assert.Empty(Directory.GetDirectories(root, "target.handover-staging-*"));
            var malicious = Path.Combine(root, "malicious.bbbackup");
            File.Copy(package, malicious);
            using (var zip = System.IO.Compression.ZipFile.Open(malicious, System.IO.Compression.ZipArchiveMode.Update))
                zip.CreateEntry("data/user-assets/../../escape.txt");
            var maliciousReceipt = Path.Combine(root, "malicious-receipt.json");
            await using (var input = File.OpenRead(malicious))
                await File.WriteAllTextAsync(maliciousReceipt, JsonSerializer.Serialize(receipt with
                { BackupSha256 = Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(input)) }));
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                LocalHandoverFence.ActivateFreshTargetAsync(target, malicious, maliciousReceipt, receipt.Id));
            Assert.False(File.Exists(Path.Combine(root, "escape.txt")));
            Assert.False(Directory.Exists(target));
            Assert.Empty(Directory.GetDirectories(root, "target.handover-staging-*"));
            Assert.Equal(receipt, await LocalHandoverFence.ActivateFreshTargetAsync(target, package, receiptPath, receipt.Id));
            using (var db = new SQLiteConnection(Path.Combine(target, "pos.db3"), SQLiteOpenFlags.ReadOnly))
                Assert.Equal("source-record", db.ExecuteScalar<string>("SELECT Value FROM proof"));
            Assert.Equal("source-asset", await File.ReadAllTextAsync(Path.Combine(target, "user-assets", "note.txt")));
            Assert.False(JsonSerializer.Deserialize<BackupStatus>(await File.ReadAllTextAsync(Path.Combine(target, "backup-status.json")))!.Schedule.Enabled);
            Assert.Equal(receipt, JsonSerializer.Deserialize<LocalHandoverFence.Receipt>(await File.ReadAllTextAsync(Path.Combine(target, "handover-import.json"))));
        Assert.True(File.Exists(Path.Combine(target, ".distribution-state-initialized")));
        Assert.Equal(receipt.Id, await File.ReadAllTextAsync(Path.Combine(target, ".handover-entitlement-pending")));
        Assert.False(File.Exists(Path.Combine(target, "distribution-state.json"))); // no source key/entitlement copied
            Assert.Throws<InvalidOperationException>(() => LocalHandoverFence.EnsureCanStart(source));
            LocalHandoverFence.EnsureCanStart(target);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                LocalHandoverFence.ActivateFreshTargetAsync(target, package, receiptPath, receipt.Id));
            Assert.True(File.Exists(Path.Combine(target, "pos.db3")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static async Task<int> InvokeActivateAsync(string target, string package, string receipt, string id, string confirmation)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in new[] { typeof(HandoverToolAssemblyMarker).Assembly.Location, "activate", "--data", target,
            "--backup", package, "--receipt", receipt, "--id", id })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        await process.StandardInput.WriteLineAsync(confirmation);
        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await process.WaitForExitAsync(timeout.Token);
        _ = await process.StandardOutput.ReadToEndAsync(timeout.Token);
        _ = await process.StandardError.ReadToEndAsync(timeout.Token);
        return process.ExitCode;
    }

    private static async Task<int> InvokeToolAsync(string data, string backup, string confirmation)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in new[] { typeof(HandoverToolAssemblyMarker).Assembly.Location, "freeze", "--data", data,
            "--backup-out", backup, "--target", "test-replacement" })
            start.ArgumentList.Add(argument);
        using var process = Process.Start(start)!;
        await process.StandardInput.WriteLineAsync(confirmation);
        process.StandardInput.Close();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        await process.WaitForExitAsync(timeout.Token);
        // Drain after exit: CLI output is deliberately small and contains no credentials.
        _ = await process.StandardOutput.ReadToEndAsync(timeout.Token);
        _ = await process.StandardError.ReadToEndAsync(timeout.Token);
        return process.ExitCode;
    }

    private static void CreateDatabase(string data)
    {
        using var db = new SQLiteConnection(Path.Combine(data, "pos.db3"));
        db.Execute("CREATE TABLE proof (Value TEXT NOT NULL)");
        db.Execute("INSERT INTO proof VALUES (?)", "source-record");
    }
}
