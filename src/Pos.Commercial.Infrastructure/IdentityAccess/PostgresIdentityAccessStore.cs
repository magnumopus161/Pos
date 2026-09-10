using System.Data;
using Microsoft.EntityFrameworkCore;
using Pos.Commercial.Contracts;
using Pos.Commercial.Infrastructure.Persistence;
using Pos.Commercial.Modules.IdentityAccess;

namespace Pos.Commercial.Infrastructure.IdentityAccess;

public sealed class PostgresIdentityAccessStore(IDbContextFactory<CommercialDbContext> contextFactory)
    : IIdentityAccessStore
{
    public async Task<RegisterVerifiedIdentityResult> LinkVerifiedIdentityAsync(
        string issuer,
        string subject,
        string normalizedEmail,
        string displayEmail,
        CorrelationId correlationId,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

        var existing = await db.FederatedIdentityLinks.AsNoTracking()
            .SingleOrDefaultAsync(x => x.Issuer == issuer && x.Subject == subject, cancellationToken);
        if (existing is not null)
            return new(new(existing.AccountId), false);

        var now = DateTimeOffset.UtcNow;
        var account = await db.CustomerAccounts.SingleOrDefaultAsync(
            x => x.NormalizedEmail == normalizedEmail, cancellationToken);
        var created = account is null;
        account ??= new CustomerAccountRow
        {
            Id = Guid.CreateVersion7(),
            NormalizedEmail = normalizedEmail,
            DisplayEmail = displayEmail,
            EmailVerifiedAt = now,
            CreatedAt = now
        };
        if (created) db.CustomerAccounts.Add(account);

        db.FederatedIdentityLinks.Add(new()
        {
            Id = Guid.CreateVersion7(),
            Issuer = issuer,
            Subject = subject,
            AccountId = account.Id,
            LinkedAt = now
        });
        db.SecurityEvents.Add(new()
        {
            EventId = Guid.CreateVersion7(),
            AccountId = account.Id,
            EventType = created ? "customer_account.registered" : "customer_account.identity_linked",
            CorrelationId = correlationId.Value,
            OccurredAt = now
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await tx.CommitAsync(cancellationToken);
            return new(new(account.Id), created);
        }
        catch (DbUpdateException)
        {
            await tx.RollbackAsync(cancellationToken);
            await using var retryDb = await contextFactory.CreateDbContextAsync(cancellationToken);
            var raced = await retryDb.FederatedIdentityLinks.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Issuer == issuer && x.Subject == subject, cancellationToken);
            if (raced is null) throw;
            return new(new(raced.AccountId), false);
        }
    }
}
