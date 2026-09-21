using Pos.Core;
using SQLite;

namespace Pos.Data;

public sealed class SqlitePaymentConfigurationAuditStore(string databasePath) : IPaymentConfigurationAuditStore
{
    private readonly SQLiteAsyncConnection _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    public async Task AppendAsync(PaymentConfigurationAudit entry, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _db.CreateTableAsync<PaymentConfigurationAuditRow>();
        await _db.InsertAsync(new PaymentConfigurationAuditRow
        {
            Id = entry.Id,
            ActorId = entry.ActorId,
            ActorName = entry.ActorName,
            OccurredAt = entry.OccurredAt,
            Action = entry.Action,
            Provider = entry.Provider,
            CredentialsChanged = entry.CredentialsChanged,
        });
    }

    public async Task<IReadOnlyList<PaymentConfigurationAudit>> LatestAsync(
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await _db.CreateTableAsync<PaymentConfigurationAuditRow>();
        var rows = await _db.Table<PaymentConfigurationAuditRow>()
            .OrderByDescending(row => row.OccurredAt)
            .Take(Math.Clamp(limit, 1, 200))
            .ToListAsync();
        return rows.Select(row => new PaymentConfigurationAudit(
            row.Id, row.ActorId, row.ActorName, row.OccurredAt,
            row.Action, row.Provider, row.CredentialsChanged)).ToArray();
    }

    private sealed class PaymentConfigurationAuditRow
    {
        [PrimaryKey] public string Id { get; set; } = "";
        [Indexed] public string ActorId { get; set; } = "";
        public string ActorName { get; set; } = "";
        [Indexed] public DateTimeOffset OccurredAt { get; set; }
        public string Action { get; set; } = "";
        public string Provider { get; set; } = "";
        public bool CredentialsChanged { get; set; }
    }
}
