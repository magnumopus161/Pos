using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Pos.Commercial.Contracts;
using Pos.Commercial.Infrastructure.IdentityAccess;
using Pos.Commercial.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Pos.Commercial.IntegrationTests;

public sealed class PostgresFixture : IAsyncLifetime
{
    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18.0-alpine").Build();
    public string ConnectionString => _container.GetConnectionString();
    public DbContextOptions<CommercialDbContext> Options { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _container.StartAsync();
        Options = new DbContextOptionsBuilder<CommercialDbContext>()
            .UseNpgsql(ConnectionString, x => x.MigrationsAssembly(typeof(CommercialDbContext).Assembly.FullName)).Options;
        await using var db = new CommercialDbContext(Options);
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => _container.DisposeAsync().AsTask();
    public IDbContextFactory<CommercialDbContext> Factory() => new TestFactory(Options);
    private sealed class TestFactory(DbContextOptions<CommercialDbContext> options) : IDbContextFactory<CommercialDbContext>
    { public CommercialDbContext CreateDbContext() => new(options); }
}

public sealed class PostgresIdentityAccessTests(PostgresFixture fixture) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Migration_creates_only_story_schemas_and_append_only_audit()
    {
        await using var db = new CommercialDbContext(fixture.Options);
        var schemas = await db.Database.SqlQueryRaw<string>("SELECT schema_name AS \"Value\" FROM information_schema.schemata WHERE schema_name IN ('identity_access','platform','organizations','commerce') ORDER BY schema_name").ToArrayAsync();
        Assert.Equal(["identity_access", "platform"], schemas);
        var rlsTables = await db.Database.SqlQueryRaw<string>("""
            SELECT n.nspname || '.' || c.relname AS "Value"
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE n.nspname IN ('identity_access','platform') AND c.relkind = 'r' AND c.relrowsecurity AND c.relforcerowsecurity
            ORDER BY 1
            """).ToArrayAsync();
        Assert.Equal([
            "identity_access.customer_accounts",
            "identity_access.provider_identity_links",
            "identity_access.server_sessions",
            "platform.security_events"
        ], rlsTables);

        db.SecurityEvents.Add(new() { EventId = Guid.CreateVersion7(), EventType = "test", CorrelationId = "cid", OccurredAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        var row = await db.SecurityEvents.SingleAsync(x => x.EventType == "test");
        row.EventType = "changed";
        await Assert.ThrowsAnyAsync<Exception>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Repeated_verified_callback_creates_one_account_link_and_event()
    {
        var store = new PostgresIdentityAccessStore(fixture.Factory());
        var first = await store.LinkVerifiedIdentityAsync("https://issuer.example", "subject-a", "A@EXAMPLE.VN", "a@example.vn", new("first"));
        var retry = await store.LinkVerifiedIdentityAsync("https://issuer.example", "subject-a", "A@EXAMPLE.VN", "a@example.vn", new("retry"));
        await using var db = new CommercialDbContext(fixture.Options);
        Assert.True(first.Created);
        Assert.False(retry.Created);
        Assert.Equal(first.AccountId, retry.AccountId);
        Assert.Equal(1, await db.CustomerAccounts.CountAsync(x => x.Id == first.AccountId.Value));
        Assert.Equal(1, await db.FederatedIdentityLinks.CountAsync(x => x.AccountId == first.AccountId.Value));
        Assert.Equal(1, await db.SecurityEvents.CountAsync(x => x.AccountId == first.AccountId.Value));
    }

    [Fact]
    public async Task Opaque_session_persists_protected_ticket_and_can_be_reloaded()
    {
        var keyDirectory = Directory.CreateTempSubdirectory("commercial-dp-");
        try
        {
            var provider = DataProtectionProvider.Create(keyDirectory);
            var firstStore = new PostgresTicketStore(fixture.Factory(), provider);
            var identity = new ClaimsIdentity([new("bb_account_id", Guid.CreateVersion7().ToString())], "oidc");
            var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), new AuthenticationProperties
            { ExpiresUtc = DateTimeOffset.UtcNow.AddHours(1) }, "commercial-session");

            var opaqueKey = await firstStore.StoreAsync(ticket);
            var restored = await new PostgresTicketStore(fixture.Factory(), provider).RetrieveAsync(opaqueKey);

            Assert.NotNull(restored);
            Assert.DoesNotContain("bb_account_id", opaqueKey);
            await using var db = new CommercialDbContext(fixture.Options);
            var row = await db.ServerSessions.SingleAsync(x => x.KeyHash != "");
            Assert.NotEqual(opaqueKey, row.KeyHash);
            Assert.DoesNotContain(identity.Claims.Single().Value, Convert.ToBase64String(row.ProtectedTicket));
        }
        finally { keyDirectory.Delete(true); }
    }
}
