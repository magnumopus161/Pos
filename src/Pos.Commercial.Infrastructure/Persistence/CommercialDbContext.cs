using Microsoft.EntityFrameworkCore;

namespace Pos.Commercial.Infrastructure.Persistence;

public sealed class CommercialDbContext(DbContextOptions<CommercialDbContext> options) : DbContext(options)
{
    public DbSet<CustomerAccountRow> CustomerAccounts => Set<CustomerAccountRow>();
    public DbSet<FederatedIdentityLinkRow> FederatedIdentityLinks => Set<FederatedIdentityLinkRow>();
    public DbSet<ServerSessionRow> ServerSessions => Set<ServerSessionRow>();
    public DbSet<SecurityEventRow> SecurityEvents => Set<SecurityEventRow>();
    public DbSet<DataProtectionKeyRow> DataProtectionKeys => Set<DataProtectionKeyRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CustomerAccountRow>(entity =>
        {
            entity.ToTable("customer_accounts", "identity_access");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.NormalizedEmail).HasMaxLength(320);
            entity.Property(x => x.DisplayEmail).HasMaxLength(320);
            entity.HasIndex(x => x.NormalizedEmail).IsUnique();
        });
        modelBuilder.Entity<FederatedIdentityLinkRow>(entity =>
        {
            entity.ToTable("provider_identity_links", "identity_access");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Issuer).HasMaxLength(512);
            entity.Property(x => x.Subject).HasMaxLength(512);
            entity.HasIndex(x => new { x.Issuer, x.Subject }).IsUnique();
            entity.HasOne<CustomerAccountRow>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<ServerSessionRow>(entity =>
        {
            entity.ToTable("server_sessions", "identity_access");
            entity.HasKey(x => x.KeyHash);
            entity.Property(x => x.KeyHash).HasMaxLength(64);
        });
        modelBuilder.Entity<SecurityEventRow>(entity =>
        {
            entity.ToTable("security_events", "platform");
            entity.HasKey(x => x.EventId);
            entity.Property(x => x.EventType).HasMaxLength(128);
            entity.Property(x => x.CorrelationId).HasMaxLength(64);
        });
        modelBuilder.Entity<DataProtectionKeyRow>(entity =>
        {
            entity.ToTable("data_protection_keys", "platform");
            entity.HasKey(x => x.FriendlyName);
            entity.Property(x => x.FriendlyName).HasMaxLength(256);
        });

        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        foreach (var property in entity.GetProperties())
            property.SetColumnName(ToSnakeCase(property.Name));
    }

    private static string ToSnakeCase(string value) =>
        string.Concat(value.Select((character, index) =>
            char.IsUpper(character) && index > 0 ? "_" + char.ToLowerInvariant(character) : char.ToLowerInvariant(character).ToString()));
}

public sealed class CustomerAccountRow
{
    public Guid Id { get; set; }
    public required string NormalizedEmail { get; set; }
    public required string DisplayEmail { get; set; }
    public DateTimeOffset EmailVerifiedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public sealed class FederatedIdentityLinkRow
{
    public Guid Id { get; set; }
    public required string Issuer { get; set; }
    public required string Subject { get; set; }
    public Guid AccountId { get; set; }
    public DateTimeOffset LinkedAt { get; set; }
}

public sealed class ServerSessionRow
{
    public required string KeyHash { get; set; }
    public required byte[] ProtectedTicket { get; set; }
    public DateTimeOffset ExpiresAt { get; set; }
    public DateTimeOffset LastSeenAt { get; set; }
    public DateTimeOffset? RevokedAt { get; set; }
}

public sealed class SecurityEventRow
{
    public Guid EventId { get; set; }
    public Guid? AccountId { get; set; }
    public required string EventType { get; set; }
    public required string CorrelationId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class DataProtectionKeyRow
{
    public required string FriendlyName { get; set; }
    public required string Xml { get; set; }
}
