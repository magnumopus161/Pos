using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.UpgradeProbe;

public static class UpgradeProbeRunner
{
    private const string ProbeId = "upgrade-probe-user";
    private const string NormalizedUsername = "UPGRADE_PROBE";
    private const string ProofContents = "retain-upgrade-data";

    public static async Task<int> ExecuteAsync(string command, string targetArgument)
    {
        if (command is not ("seed" or "verify" or "verify-backup")) return 64;
        var target = Path.GetFullPath(targetArgument);
        var databasePath = command == "verify-backup" ? target : Path.Combine(target, "pos.db3");

        if (command == "seed")
        {
            Seed(target, databasePath);
            return 0;
        }

        VerifyDatabase(databasePath);
        if (command == "verify-backup")
        {
            Console.WriteLine("Pre-migration backup retained the sentinel and passed integrity_check.");
            return 0;
        }

        var proof = Path.Combine(target, "user-assets", "upgrade-proof.txt");
        if (!File.Exists(proof) || await File.ReadAllTextAsync(proof) != ProofContents)
            throw new InvalidDataException("User assets were not retained.");
        var users = new SqliteUserStore(databasePath);
        var user = await users.FindByUsernameAsync(NormalizedUsername);
        if (user is null || user.Id != ProbeId || !user.IsActive || user.RoleId != AccessPolicy.AdministratorRoleId)
            throw new InvalidDataException("Prior-app administrator sentinel was not retained after candidate migrations.");
        Console.WriteLine("Candidate migration and retained-data verification passed.");
        return 0;
    }

    private static void Seed(string dataDirectory, string databasePath)
    {
        if (!File.Exists(databasePath))
            throw new InvalidDataException("The installed prior app did not create its database.");
        using var db = new SQLiteConnection(databasePath);
        EnsureIntegrity(db);
        if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='users'") != 1)
            throw new InvalidDataException("The installed prior app did not initialize its authentication schema.");
        if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM users") != 0)
            throw new InvalidDataException("The upgrade profile is not clean.");
        var at = DateTimeOffset.UtcNow.ToString("O");
        var nonReusablePassword = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var passwordHash = new Pbkdf2PasswordHasher().Hash(nonReusablePassword);
        db.Execute("""
            INSERT INTO users (Id,Username,NormalizedUsername,DisplayName,Role,RoleId,PasswordHash,Permissions,IsActive,CreatedAt,UpdatedAt)
            VALUES (?,?,?,?,?,?,?,?,?,?,?)
            """, ProbeId, "upgrade_probe", NormalizedUsername, "Upgrade Probe", (int)UserRole.Administrator,
            AccessPolicy.AdministratorRoleId, passwordHash, "", true, at, at);
        Directory.CreateDirectory(Path.Combine(dataDirectory, "user-assets"));
        File.WriteAllText(Path.Combine(dataDirectory, "user-assets", "upgrade-proof.txt"), ProofContents);
        EnsureSentinel(db);
        Console.WriteLine("Sentinel added to the database created by the installed prior app.");
    }

    private static void VerifyDatabase(string databasePath)
    {
        if (!File.Exists(databasePath)) throw new InvalidDataException("Database was not retained.");
        using var db = new SQLiteConnection(databasePath, SQLiteOpenFlags.ReadOnly);
        EnsureIntegrity(db);
        EnsureSentinel(db);
    }

    private static void EnsureIntegrity(SQLiteConnection db)
    {
        if (!string.Equals(db.ExecuteScalar<string>("PRAGMA integrity_check"), "ok", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Database failed integrity_check.");
    }

    private static void EnsureSentinel(SQLiteConnection db)
    {
        var count = db.ExecuteScalar<int>(
            "SELECT COUNT(*) FROM users WHERE Id=? AND NormalizedUsername=? AND DisplayName=? AND IsActive=1 AND RoleId=?",
            ProbeId, NormalizedUsername, "Upgrade Probe", AccessPolicy.AdministratorRoleId);
        if (count != 1) throw new InvalidDataException("Prior-app sentinel was not retained exactly once.");
    }
}
