using System.Security.Cryptography;
using SQLite;

namespace Pos.Portal.Web;

[Table("portal_accounts")]
public sealed class PortalAccount
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Salt { get; set; } = "";
    public string VerificationHash { get; set; } = "";
    public string VerificationExpiresAt { get; set; } = "";
    public string? VerifiedAt { get; set; }
    public int FailedLogins { get; set; }
    public string LockedUntil { get; set; } = "";
    public string MagicRequestedAt { get; set; } = "";
    [Ignore] public bool IsVerified => !string.IsNullOrWhiteSpace(VerifiedAt);
}

/// <summary>Isolated account persistence. Verification secrets must be delivered through a trusted
/// mail provider before these methods are exposed as public account endpoints.</summary>
public sealed class PortalAccountStore(PortalOptions options)
{
    readonly SemaphoreSlim _gate = new(1, 1);
    SQLiteAsyncConnection? _connection;

    async Task<SQLiteAsyncConnection> ConnectionAsync()
    {
        if (_connection is not null) return _connection;
        await _gate.WaitAsync();
        try
        {
            if (_connection is null)
            {
                Directory.CreateDirectory(options.ResolveDataDirectory());
                var db = new SQLiteAsyncConnection(options.OrdersDatabasePath);
                await db.CreateTableAsync<PortalAccount>();
                _connection = db;
            }
        }
        finally { _gate.Release(); }
        return _connection;
    }

    public async Task<(PortalAccount Account, string VerificationToken)> RegisterAsync(string email, string password)
    {
        var normalized = (email ?? "").Trim().ToLowerInvariant();
        if (normalized.Length > 254 || !normalized.Contains('@') || normalized.StartsWith('@') || !normalized[(normalized.IndexOf('@') + 1)..].Contains('.'))
            throw new ArgumentException("Email không hợp lệ.");
        if (string.IsNullOrWhiteSpace(password) || password.Length < 12 || password.Length > 256)
            throw new ArgumentException("Mật khẩu phải có 12–256 ký tự.");
        var salt = RandomNumberGenerator.GetBytes(32);
        var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        var account = new PortalAccount
        {
            Id = Guid.NewGuid().ToString("N"), Email = normalized, Salt = Convert.ToBase64String(salt),
            PasswordHash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, 310_000, HashAlgorithmName.SHA256, 32)),
            VerificationHash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token))),
            VerificationExpiresAt = DateTimeOffset.UtcNow.AddHours(1).ToString("O"),
        };
        var db = await ConnectionAsync();
        await db.InsertAsync(account); // unique email: no account overwrite or token regeneration
        return (account, token);
    }

    // Passwordless links are single-use and replace any earlier link for this address.
    // A failed SMTP delivery can be retried after the cooldown; no secret is returned to the browser.
    public async Task<(PortalAccount Account, string Token)?> RequestMagicLinkAsync(string email, bool allowCreate)
    {
        var normalized = (email ?? "").Trim().ToLowerInvariant();
        if (normalized.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(normalized, out var address)
            || !string.Equals(address.Address, normalized, StringComparison.OrdinalIgnoreCase))
            return null;
        var db = await ConnectionAsync();
        await _gate.WaitAsync();
        try
        {
            var account = await db.Table<PortalAccount>().Where(a => a.Email == normalized).FirstOrDefaultAsync();
            if (account is null && !allowCreate) return null;
            if (account is null)
            {
                account = new PortalAccount { Id = Guid.NewGuid().ToString("N"), Email = normalized };
                await db.ExecuteAsync("INSERT OR IGNORE INTO portal_accounts (Id, Email, PasswordHash, Salt, VerificationHash, VerificationExpiresAt, FailedLogins, LockedUntil, MagicRequestedAt) VALUES (?, ?, '', '', '', '', 0, '', '')", account.Id, normalized);
                account = await db.Table<PortalAccount>().Where(a => a.Email == normalized).FirstOrDefaultAsync();
            }
            if (account is null) return null;
            var now = DateTimeOffset.UtcNow;
            if (DateTimeOffset.TryParse(account.MagicRequestedAt, out var last) && last.AddMinutes(1) > now)
                return null;
            var token = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
            var hash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
            // Compare-and-swap prevents simultaneous requests from sending a link already superseded.
            var changed = await db.ExecuteAsync("UPDATE portal_accounts SET VerificationHash = ?, VerificationExpiresAt = ?, MagicRequestedAt = ? WHERE Id = ? AND MagicRequestedAt = ?",
                hash, now.AddMinutes(15).ToString("O"), now.ToString("O"), account.Id, account.MagicRequestedAt);
            return changed == 1 ? (account, token) : null;
        }
        finally { _gate.Release(); }
    }

    public async Task<PortalAccount?> ConsumeMagicLinkAsync(string accountId, string token)
    {
        if (string.IsNullOrWhiteSpace(accountId) || string.IsNullOrWhiteSpace(token) || token.Length != 64) return null;
        var db = await ConnectionAsync();
        var hash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        var now = DateTimeOffset.UtcNow.ToString("O");
        var changed = await db.ExecuteAsync("UPDATE portal_accounts SET VerifiedAt = COALESCE(VerifiedAt, ?), VerificationHash = '' WHERE Id = ? AND VerificationExpiresAt > ? AND VerificationHash = ?",
            now, accountId, now, hash);
        return changed == 1 ? await FindVerifiedAsync(accountId) : null;
    }

    public async Task<bool> VerifyAsync(string accountId, string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length != 64) return false;
        var db = await ConnectionAsync();
        var hash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token)));
        return await db.ExecuteAsync(
            "UPDATE portal_accounts SET VerifiedAt = ?, VerificationHash = '' WHERE Id = ? AND VerifiedAt IS NULL AND VerificationExpiresAt > ? AND VerificationHash = ?",
            DateTimeOffset.UtcNow.ToString("O"), accountId, DateTimeOffset.UtcNow.ToString("O"), hash) == 1;
    }

    public async Task<PortalAccount?> AuthenticateAsync(string email, string password)
    {
        var db = await ConnectionAsync();
        var normalized = (email ?? "").Trim().ToLowerInvariant();
        var account = await db.Table<PortalAccount>().Where(a => a.Email == normalized).FirstOrDefaultAsync();
        // Keep the unknown-account path expensive too, to limit account enumeration via timing.
        var salt = account is null ? new byte[32] : Convert.FromBase64String(account.Salt);
        var hash = Rfc2898DeriveBytes.Pbkdf2(password ?? "", salt, 310_000, HashAlgorithmName.SHA256, 32);
        if (account is null || !account.IsVerified || (DateTimeOffset.TryParse(account.LockedUntil, out var lockedUntil) && lockedUntil > DateTimeOffset.UtcNow))
            return null;
        if (!CryptographicOperations.FixedTimeEquals(hash, Convert.FromBase64String(account.PasswordHash)))
        {
            await db.ExecuteAsync("""
                UPDATE portal_accounts SET FailedLogins = FailedLogins + 1,
                    LockedUntil = CASE WHEN FailedLogins + 1 >= 5 THEN ? ELSE LockedUntil END
                WHERE Id = ?
                """, DateTimeOffset.UtcNow.AddMinutes(15).ToString("O"), account.Id);
            return null;
        }
        await db.ExecuteAsync("UPDATE portal_accounts SET FailedLogins = 0, LockedUntil = '' WHERE Id = ?", account.Id);
        return account;
    }

    public async Task<PortalAccount?> FindVerifiedAsync(string accountId)
    {
        var db = await ConnectionAsync();
        var account = await db.Table<PortalAccount>().Where(a => a.Id == accountId).FirstOrDefaultAsync();
        return account is { IsVerified: true } ? account : null;
    }
}
