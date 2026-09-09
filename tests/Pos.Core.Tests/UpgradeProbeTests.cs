using Pos.Data;
using Pos.UpgradeProbe;
using SQLite;

namespace Pos.Core.Tests;

public sealed class UpgradeProbeTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pos-upgrade-probe-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Probe_preserves_app_created_database_and_verifies_backup_candidate_and_assets()
    {
        Directory.CreateDirectory(_root);
        var databasePath = Path.Combine(_root, "pos.db3");
        var appStore = new SqliteUserStore(databasePath);
        Assert.Equal(0, await appStore.CountAsync());
        using (var db = new SQLiteConnection(databasePath))
        {
            db.Execute("CREATE TABLE app_owned_proof (Value TEXT NOT NULL)");
            db.Execute("INSERT INTO app_owned_proof (Value) VALUES (?)", "old-app-data");
        }

        Assert.Equal(0, await UpgradeProbeRunner.ExecuteAsync("seed", _root));
        using (var db = new SQLiteConnection(databasePath, SQLiteOpenFlags.ReadOnly))
            Assert.Equal("old-app-data", db.ExecuteScalar<string>("SELECT Value FROM app_owned_proof"));

        var backupPath = Path.Combine(_root, "pre-migration.db3");
        using (var source = new SQLiteConnection(databasePath)) source.Backup(backupPath);
        Assert.Equal(0, await UpgradeProbeRunner.ExecuteAsync("verify-backup", backupPath));
        Assert.Equal(0, await UpgradeProbeRunner.ExecuteAsync("verify", _root));
    }

    [Fact]
    public async Task Probe_refuses_to_manufacture_or_replace_a_missing_old_app_database()
    {
        Directory.CreateDirectory(_root);
        await Assert.ThrowsAsync<InvalidDataException>(() => UpgradeProbeRunner.ExecuteAsync("seed", _root));
        Assert.False(File.Exists(Path.Combine(_root, "pos.db3")));
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); } catch (IOException) { }
    }
}
