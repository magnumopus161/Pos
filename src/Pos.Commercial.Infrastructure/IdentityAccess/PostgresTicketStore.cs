using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Pos.Commercial.Infrastructure.Persistence;

namespace Pos.Commercial.Infrastructure.IdentityAccess;

public sealed class PostgresTicketStore(
    IDbContextFactory<CommercialDbContext> contextFactory,
    IDataProtectionProvider protectionProvider) : ITicketStore
{
    private readonly IDataProtector _protector = protectionProvider.CreateProtector(
        "BeansAndBills.Commercial.ServerSessionTicket.v1");

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        await UpsertAsync(key, ticket);
        return key;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) => UpsertAsync(key, ticket);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        if (!IsValidKey(key)) return null;
        await using var db = await contextFactory.CreateDbContextAsync();
        var hash = Hash(key);
        var row = await db.ServerSessions.SingleOrDefaultAsync(x => x.KeyHash == hash);
        if (row is null || row.RevokedAt is not null || row.ExpiresAt <= DateTimeOffset.UtcNow) return null;

        try
        {
            var serialized = _protector.Unprotect(row.ProtectedTicket);
            row.LastSeenAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync();
            return TicketSerializer.Default.Deserialize(serialized);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public async Task RemoveAsync(string key)
    {
        if (!IsValidKey(key)) return;
        await using var db = await contextFactory.CreateDbContextAsync();
        var row = await db.ServerSessions.SingleOrDefaultAsync(x => x.KeyHash == Hash(key));
        if (row is null) return;
        row.RevokedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    private async Task UpsertAsync(string key, AuthenticationTicket ticket)
    {
        if (!IsValidKey(key)) throw new ArgumentException("Invalid opaque session key.", nameof(key));
        await using var db = await contextFactory.CreateDbContextAsync();
        var hash = Hash(key);
        var row = await db.ServerSessions.SingleOrDefaultAsync(x => x.KeyHash == hash);
        var now = DateTimeOffset.UtcNow;
        var protectedTicket = _protector.Protect(TicketSerializer.Default.Serialize(ticket));
        var expires = ticket.Properties.ExpiresUtc ?? now.AddHours(8);
        if (row is null)
        {
            db.ServerSessions.Add(new()
            {
                KeyHash = hash,
                ProtectedTicket = protectedTicket,
                ExpiresAt = expires,
                LastSeenAt = now
            });
        }
        else
        {
            row.ProtectedTicket = protectedTicket;
            row.ExpiresAt = expires;
            row.LastSeenAt = now;
            row.RevokedAt = null;
        }
        await db.SaveChangesAsync();
    }

    private static bool IsValidKey(string key) => key.Length == 64 && key.All(Uri.IsHexDigit);
    private static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(key))).ToLowerInvariant();
}
