using System.Security.Cryptography;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("users")]
internal sealed class UserRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Username { get; set; } = "";
    [Indexed(Unique = true)] public string NormalizedUsername { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int Role { get; set; }
    public string PasswordHash { get; set; } = "";
    public string Permissions { get; set; } = "";
    [Indexed] public bool IsActive { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("work_sessions")]
internal sealed class WorkSessionRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string UserId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int Role { get; set; }
    [Indexed] public string BusinessDate { get; set; } = "";
    [Indexed] public int Shift { get; set; }
    public long OpeningCash { get; set; }
    public string OpenedAt { get; set; } = "";
}

public sealed class SqliteUserStore(string databasePath) : IUserStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<UserRow>();
        _ready = true;
    }

    public async Task<int> CountAsync()
    {
        await ReadyAsync();
        return await _db.Table<UserRow>().CountAsync();
    }

    public async Task<IReadOnlyList<UserAccount>> AllAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<UserRow>().OrderBy(x => x.DisplayName).ToListAsync();
        return [.. rows.Select(FromRow)];
    }

    public async Task<UserAccount?> FindByUsernameAsync(string normalizedUsername)
    {
        await ReadyAsync();
        var row = await _db.Table<UserRow>()
            .FirstOrDefaultAsync(x => x.NormalizedUsername == normalizedUsername);
        return row is null ? null : FromRow(row);
    }

    public async Task<bool> TryCreateFirstAsync(UserAccount user)
    {
        await ReadyAsync();
        var created = false;
        await _db.RunInTransactionAsync(connection =>
        {
            if (connection.Table<UserRow>().Count() != 0) return;
            connection.Insert(ToRow(user));
            created = true;
        });
        return created;
    }

    public async Task SaveAsync(UserAccount user)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(ToRow(user));
    }

    private static UserRow ToRow(UserAccount user) => new()
    {
        Id = user.Id,
        Username = user.Username,
        NormalizedUsername = user.NormalizedUsername,
        DisplayName = user.DisplayName,
        Role = (int)user.Role,
        PasswordHash = user.PasswordHash,
        Permissions = string.Join(',', user.Permissions.Order()),
        IsActive = user.IsActive,
        CreatedAt = user.CreatedAt.ToString("O"),
        UpdatedAt = user.UpdatedAt.ToString("O"),
    };

    private static UserAccount FromRow(UserRow row)
    {
        var role = Enum.IsDefined(typeof(UserRole), row.Role)
            ? (UserRole)row.Role : UserRole.Cashier;
        var permissions = row.Permissions.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => Enum.TryParse<PosPermission>(x, out var value) ? (PosPermission?)value : null)
            .Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();
        return new UserAccount(
            row.Id, row.Username, row.NormalizedUsername, row.DisplayName, role,
            row.PasswordHash, permissions, row.IsActive,
            DateTimeOffset.Parse(row.CreatedAt), DateTimeOffset.Parse(row.UpdatedAt));
    }
}

public sealed class SqliteWorkSessionStore(string databasePath) : IWorkSessionStore, IWorkSessionReportStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<WorkSessionRow>();
        _ready = true;
    }

    public async Task SaveAsync(WorkSession session)
    {
        await ReadyAsync();
        await _db.InsertAsync(new WorkSessionRow
        {
            Id = session.Id,
            UserId = session.UserId,
            DisplayName = session.DisplayName,
            Role = (int)session.Role,
            BusinessDate = session.BusinessDate.ToString("yyyy-MM-dd"),
            Shift = (int)session.Shift,
            OpeningCash = session.OpeningCash,
            OpenedAt = session.OpenedAt.ToString("O"),
        });
    }

    public async Task<IReadOnlyList<WorkSessionReport>> ByBusinessDateAsync(DateOnly businessDate)
    {
        await ReadyAsync();
        var key = businessDate.ToString("yyyy-MM-dd");
        var rows = await _db.Table<WorkSessionRow>()
            .Where(x => x.BusinessDate == key)
            .OrderBy(x => x.OpenedAt)
            .ToListAsync();
        return [.. rows.Select(FromRow)];
    }

    private static WorkSessionReport FromRow(WorkSessionRow row)
    {
        var role = Enum.IsDefined(typeof(UserRole), row.Role) ? (UserRole)row.Role : UserRole.Cashier;
        var shift = Enum.IsDefined(typeof(WorkShift), row.Shift) ? (WorkShift)row.Shift : WorkShift.Morning;
        return new WorkSessionReport(
            row.Id,
            row.UserId,
            row.DisplayName,
            role,
            DateOnly.ParseExact(row.BusinessDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            shift,
            row.OpeningCash,
            DateTimeOffset.Parse(row.OpenedAt));
    }
}

public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Algorithm = "pbkdf2-sha256";
    private const int Iterations = 210_000;
    private const int SaltSize = 16;
    private const int HashSize = 32;

    public string Hash(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        return $"{Algorithm}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";
    }

    public bool Verify(string password, string encodedHash)
    {
        try
        {
            var parts = encodedHash.Split('$');
            if (parts.Length != 4 || parts[0] != Algorithm || !int.TryParse(parts[1], out var iterations))
                return false;
            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public bool NeedsRehash(string encodedHash)
    {
        var parts = encodedHash.Split('$');
        return parts.Length != 4 ||
            parts[0] != Algorithm ||
            !int.TryParse(parts[1], out var iterations) ||
            iterations != Iterations;
    }
}
