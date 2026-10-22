using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Pos.Core;

/// <summary>
/// In-memory, server-owned LAN session foundation. Not a network listener or an
/// authorization substitute for business-specific licence, revision and transaction checks.
/// Tokens expire on server restart and must only ever be sent over authenticated TLS.
/// </summary>
public sealed class LanSessionRegistry(
    IUserStore users, IWorkSessionStore shifts, IPasswordHasher passwords,
    ILoginThrottle? throttle = null, Func<DateTimeOffset>? utcNow = null)
{
    private const int MaximumSessions = 64;
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);
    private readonly ConcurrentDictionary<string, Session> _sessions = new(StringComparer.Ordinal);
    private readonly object _issuanceGate = new();
    private readonly ILoginThrottle _throttle = throttle ?? new LocalLoginThrottle();
    private readonly Func<DateTimeOffset> _now = utcNow ?? (() => DateTimeOffset.UtcNow);

    public async Task<string?> LoginAsync(string username, string password)
    {
        // Do not accept unbounded user input or return a token for an inactive account.
        if (string.IsNullOrWhiteSpace(username) || username.Length > AccessPolicy.MaxUsernameLength ||
            string.IsNullOrEmpty(password) || password.Length > 4096) return null;
        var normalized = AccessPolicy.NormalizeUsername(username);
        if (_throttle.GetState(normalized).IsLocked) return null;
        var user = await users.FindByUsernameAsync(normalized);
        if (user is null || !passwords.Verify(password, user.PasswordHash))
        {
            _throttle.RecordFailure(normalized);
            return null;
        }
        _throttle.Reset(normalized);
        if (!user.IsActive || !user.RoleIsActive) return null;
        lock (_issuanceGate)
        {
            PruneExpired();
            if (_sessions.Count >= MaximumSessions) return null;
            var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            _sessions[Fingerprint(token)] = new Session(user.Id, Fingerprint(user.PasswordHash), _now().Add(Lifetime));
            return token;
        }
    }

    /// <summary>Returns a fresh redacted session snapshot without requiring a business permission or open shift.</summary>
    public async Task<LanSessionSnapshot?> CurrentAsync(string? token)
    {
        if (token is null || token.Length != 43 || !IsBase64Url(token) ||
            !_sessions.TryGetValue(Fingerprint(token), out var session)) return null;
        if (session.ExpiresAt <= _now())
        {
            Revoke(token);
            return null;
        }
        var user = await users.FindByIdAsync(session.UserId);
        if (user is null || !user.IsActive || !user.RoleIsActive ||
            !CryptographicOperations.FixedTimeEquals(
                Convert.FromHexString(session.CredentialsFingerprint), Convert.FromHexString(Fingerprint(user.PasswordHash))))
        {
            Revoke(token);
            return null;
        }
        var shift = await shifts.FindOpenForUserAsync(user.Id);
        return new LanSessionSnapshot(user.Id, user.DisplayName, user.RoleId, user.RoleName,
            user.Permissions.OrderBy(PermissionClaimCatalog.Key).ToArray(),
            shift?.Id, shift?.Status == WorkSessionStatus.Open, session.ExpiresAt);
    }

    /// <summary>
    /// Full Server-side account and open shift of a bearer, read fresh for one shared-service request.
    /// Null when the bearer is missing, expired, revoked or its account/role/password changed.
    /// </summary>
    public async Task<PosRequestActor?> RequestActorAsync(string? token)
    {
        var current = await CurrentAsync(token);
        if (current is null) return null;
        var user = await users.FindByIdAsync(current.UserId);
        if (user is null || !user.IsActive || !user.RoleIsActive) return null;
        var shift = current.HasOpenShift ? await shifts.FindOpenForUserAsync(user.Id) : null;
        return new PosRequestActor(user, shift);
    }

    /// <summary>Returns a fresh actor from persistent stores; never borrows the server UI's AuthSession.</summary>
    public async Task<LanActor?> AuthorizeAsync(string? token, PosPermission permission, bool requireOpenShift = true)
    {
        var current = await CurrentAsync(token);
        if (current is null) return null;
        if (!current.Permissions.Contains(permission))
        {
            Revoke(token);
            return null;
        }
        if (requireOpenShift && !current.HasOpenShift) return null;
        return new LanActor(current.UserId, current.DisplayName, current.WorkSessionId);
    }

    public void Revoke(string? token)
    {
        if (token is not null && token.Length == 43 && IsBase64Url(token))
            _sessions.TryRemove(Fingerprint(token), out _);
    }

    private void PruneExpired()
    {
        var now = _now();
        foreach (var pair in _sessions)
            if (pair.Value.ExpiresAt <= now) _sessions.TryRemove(pair.Key, out _);
    }

    private static bool IsBase64Url(string token) => token.All(c =>
        c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');
    private static string Fingerprint(string token) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(token)));

    private sealed record Session(string UserId, string CredentialsFingerprint, DateTimeOffset ExpiresAt);
}

public sealed record LanActor(string UserId, string DisplayName, string? WorkSessionId);

public sealed record LanSessionSnapshot(
    string UserId,
    string DisplayName,
    string RoleId,
    string RoleName,
    IReadOnlyList<PosPermission> Permissions,
    string? WorkSessionId,
    bool HasOpenShift,
    DateTimeOffset ExpiresAt);
