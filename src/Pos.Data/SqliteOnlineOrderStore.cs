using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("online_catalog_mappings")]
internal sealed class OnlineCatalogMappingRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed("UX_online_mapping", 1, Unique = true)] public string ChannelCode { get; set; } = "";
    [Indexed("UX_online_mapping", 2, Unique = true)] public int Kind { get; set; }
    [Indexed("UX_online_mapping", 3, Unique = true)] public string ExternalKey { get; set; } = "";
    public string InternalId { get; set; } = "";
    public string ExternalLabel { get; set; } = "";
    public bool IsActive { get; set; }
    public string UpdatedAt { get; set; } = "";
}

[Table("online_orders")]
internal sealed class OnlineOrderRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed("UX_online_external", 1, Unique = true)] public string ChannelCode { get; set; } = "";
    [Indexed("UX_online_external", 2, Unique = true)] public string ExternalOrderId { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    [Indexed] public int Status { get; set; }
    public string PayloadJson { get; set; } = "";
    public string CartJson { get; set; } = "";
    public decimal PosTotal { get; set; }
    public string PaymentJson { get; set; } = "";
    public string IssuesJson { get; set; } = "[]";
    public int Version { get; set; }
    public string ReceivedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string CancelReason { get; set; } = "";
}

[Table("online_order_audit")]
internal sealed class OnlineOrderAuditRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string OnlineOrderId { get; set; } = "";
    public string Action { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string OccurredAt { get; set; } = "";
    public string SafeDetails { get; set; } = "";
}

public sealed class SqliteOnlineOrderStore : IOnlineOrderStore
{
    private readonly SQLiteAsyncConnection _db;
    private bool _ready;
    public SqliteOnlineOrderStore(string databasePath) => _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<OnlineCatalogMappingRow>();
        await _db.CreateTableAsync<OnlineOrderRow>();
        await _db.CreateTableAsync<OnlineOrderAuditRow>();
        _ready = true;
    }

    public async Task SaveMappingAsync(ExternalCatalogMapping mapping, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested();
        await _db.InsertOrReplaceAsync(new OnlineCatalogMappingRow { Id = mapping.Id, ChannelCode = mapping.ChannelCode,
            Kind = (int)mapping.Kind, ExternalKey = mapping.ExternalKey, InternalId = mapping.InternalId,
            ExternalLabel = mapping.ExternalLabel, IsActive = mapping.IsActive, UpdatedAt = mapping.UpdatedAt.ToString("O") });
    }

    public async Task<IReadOnlyList<ExternalCatalogMapping>> MappingsAsync(string? channelCode = null, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested();
        var rows = await _db.Table<OnlineCatalogMappingRow>().ToListAsync();
        return rows.Where(x => channelCode is null || x.ChannelCode == channelCode.Trim().ToUpperInvariant())
            .OrderBy(x => x.ChannelCode).ThenBy(x => x.Kind).ThenBy(x => x.ExternalKey)
            .Select(x => new ExternalCatalogMapping(x.Id, x.ChannelCode, (CatalogMappingKind)x.Kind, x.ExternalKey,
                x.InternalId, x.ExternalLabel, x.IsActive, DateTimeOffset.Parse(x.UpdatedAt))).ToList();
    }

    public async Task<OnlineOrder> InsertIdempotentlyAsync(OnlineOrder order, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested();
        try { await _db.InsertAsync(ToRow(order)); return order; }
        catch (SQLiteException ex) when (ex.Result == SQLite3.Result.Constraint)
        {
            var existing = (await _db.Table<OnlineOrderRow>().Where(x => x.ChannelCode == order.ChannelCode && x.ExternalOrderId == order.ExternalOrderId).ToListAsync()).Single();
            if (!string.Equals(existing.Fingerprint, order.Fingerprint, StringComparison.Ordinal))
                throw new InvalidOperationException("Mã đơn ngoài đã tồn tại với nội dung khác.");
            return FromRow(existing);
        }
    }

    public async Task<OnlineOrder?> FindAsync(string id, CancellationToken cancellationToken = default)
    { await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested(); var row = await _db.FindAsync<OnlineOrderRow>(id); return row is null ? null : FromRow(row); }

    public async Task<IReadOnlyList<OnlineOrder>> OrdersAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested();
        var rows = await _db.Table<OnlineOrderRow>().OrderByDescending(x => x.ReceivedAt).Take(Math.Clamp(limit, 1, 500)).ToListAsync();
        return rows.Select(FromRow).ToList();
    }

    public async Task<bool> TryUpdateAsync(OnlineOrder order, int expectedVersion, OnlineOrderAudit audit, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested(); var changed = false;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<OnlineOrderRow>(order.Id);
            if (row is null || row.Version != expectedVersion) return;
            connection.Update(ToRow(order));
            connection.Insert(new OnlineOrderAuditRow { Id = audit.Id, OnlineOrderId = audit.OnlineOrderId,
                Action = audit.Action, ActorId = audit.ActorId, OccurredAt = audit.OccurredAt.ToString("O"), SafeDetails = audit.SafeDetails });
            changed = true;
        });
        return changed;
    }

    public async Task<IReadOnlyList<OnlineOrderAudit>> AuditAsync(string orderId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested();
        var rows = await _db.Table<OnlineOrderAuditRow>().Where(x => x.OnlineOrderId == orderId).OrderByDescending(x => x.OccurredAt).ToListAsync();
        return rows.Select(x => new OnlineOrderAudit(x.Id, x.OnlineOrderId, x.Action, x.ActorId,
            DateTimeOffset.Parse(x.OccurredAt), x.SafeDetails)).ToList();
    }

    private static OnlineOrderRow ToRow(OnlineOrder x) => new() { Id = x.Id, ChannelCode = x.ChannelCode,
        ExternalOrderId = x.ExternalOrderId, Fingerprint = x.Fingerprint, OrderCode = x.OrderCode,
        Status = (int)x.Status, PayloadJson = x.SubmissionJson, CartJson = x.CartJson, PosTotal = x.PosTotal,
        PaymentJson = JsonSerializer.Serialize(x.Payment), IssuesJson = JsonSerializer.Serialize(x.Issues), Version = x.Version,
        ReceivedAt = x.ReceivedAt.ToString("O"), UpdatedAt = x.UpdatedAt.ToString("O"), ActorId = x.ActorId, CancelReason = x.CancelReason };
    private static OnlineOrder FromRow(OnlineOrderRow x) => new(x.Id, x.ChannelCode, x.ExternalOrderId, x.Fingerprint,
        x.OrderCode, (OnlineOrderStatus)x.Status, x.PayloadJson, x.CartJson, x.PosTotal,
        JsonSerializer.Deserialize<OnlinePaymentSnapshot>(x.PaymentJson)!,
        JsonSerializer.Deserialize<List<OnlineOrderIssue>>(x.IssuesJson) ?? [], x.Version,
        DateTimeOffset.Parse(x.ReceivedAt), DateTimeOffset.Parse(x.UpdatedAt), x.ActorId, x.CancelReason);
}
