using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("self_order_sessions")]
internal sealed class SelfOrderSessionRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string TableId { get; set; } = "";
    [Indexed(Unique = true)] public string TokenHash { get; set; } = "";
    public string IssuedAt { get; set; } = "";
    [Indexed] public string ExpiresAt { get; set; } = "";
    public int RoutingMode { get; set; }
    public string? RevokedAt { get; set; }
}

[Table("self_order_requests")]
internal sealed class SelfOrderRequestRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string SessionId { get; set; } = "";
    [Indexed] public string TableId { get; set; } = "";
    public string TableName { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    public string IntentSessionId { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    [Indexed(Unique = true)] public string IntentKey { get; set; } = "";
    public string CartJson { get; set; } = "";
    public decimal Subtotal { get; set; }
    public decimal DiscountTotal { get; set; }
    public decimal ServiceChargeTotal { get; set; }
    public decimal Tax { get; set; }
    public decimal Total { get; set; }
    [Indexed] public int Status { get; set; }
    [Indexed] public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string Source { get; set; } = "QR tại bàn";
    public string? ActorId { get; set; }
    public string? RejectionReason { get; set; }
    public string? OpenBillId { get; set; }
    public string RequestFingerprint { get; set; } = "";
}

[Table("self_order_audit")]
internal sealed class SelfOrderAuditRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string RequestId { get; set; } = "";
    public string Action { get; set; } = "";
    public string ActorId { get; set; } = "";
    [Indexed] public string OccurredAt { get; set; } = "";
    public string SafeDetails { get; set; } = "";
}

public sealed class SqliteSelfOrderStore : ISelfOrderStore
{
    private readonly SQLiteAsyncConnection _db;
    private bool _ready;

    public SqliteSelfOrderStore(string databasePath) => _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<SelfOrderSessionRow>();
        await _db.CreateTableAsync<SelfOrderRequestRow>();
        await _db.CreateTableAsync<SelfOrderAuditRow>();
        _ready = true;
    }

    public async Task SaveSessionAsync(SelfOrderSession session, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            if (session.RevokedAt is null)
            {
                var active = connection.Table<SelfOrderSessionRow>().Where(row => row.TableId == session.TableId && row.RevokedAt == null).ToList();
                foreach (var row in active.Where(row => row.Id != session.Id))
                {
                    row.RevokedAt = session.IssuedAt.ToString("O");
                    connection.Update(row);
                }
            }
            connection.InsertOrReplace(ToRow(session));
        });
    }

    public async Task<SelfOrderSession?> FindSessionByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.Table<SelfOrderSessionRow>().Where(item => item.TokenHash == tokenHash).FirstOrDefaultAsync();
        return row is null ? null : ToSession(row);
    }

    public async Task<IReadOnlyList<SelfOrderSession>> SessionsAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        return (await _db.Table<SelfOrderSessionRow>().OrderByDescending(row => row.IssuedAt).ToListAsync()).Select(ToSession).ToList();
    }

    public async Task<SelfOrderRequest> InsertRequestIdempotentlyAsync(SelfOrderRequest request, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        SelfOrderRequestRow? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var intentKey = request.SessionId + ":" + request.IdempotencyKey;
            result = connection.Table<SelfOrderRequestRow>().FirstOrDefault(row => row.IntentKey == intentKey);
            if (result is not null)
            {
                if (!string.Equals(result.RequestFingerprint, request.RequestFingerprint, StringComparison.Ordinal))
                    throw new InvalidOperationException("Mã chống gửi trùng đã được dùng cho nội dung khác.");
                return;
            }
            var row = ToRow(request);
            connection.Insert(row);
            result = row;
        });
        return ToRequest(result!);
    }

    public async Task<SelfOrderRequest?> FindRequestByIdempotencyAsync(string sessionId, string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var intentKey = sessionId + ":" + idempotencyKey;
        var row = await _db.Table<SelfOrderRequestRow>().Where(item => item.IntentKey == intentKey).FirstOrDefaultAsync();
        return row is null ? null : ToRequest(row);
    }

    public async Task<SelfOrderRequest?> FindRequestAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<SelfOrderRequestRow>(id);
        return row is null ? null : ToRequest(row);
    }

    public async Task<IReadOnlyList<SelfOrderRequest>> RequestsAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<SelfOrderRequestRow>().OrderByDescending(row => row.CreatedAt).Take(Math.Clamp(limit, 1, 500)).ToListAsync();
        return rows.Select(ToRequest).ToList();
    }

    public async Task<bool> TryTransitionAsync(string id, SelfOrderRequestStatus expected, SelfOrderRequest updated,
        SelfOrderAudit audit, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var changed = false;
        await _db.RunInTransactionAsync(connection =>
        {
            var current = connection.Find<SelfOrderRequestRow>(id);
            if (current is null || current.Status != (int)expected) return;
            connection.Update(ToRow(updated));
            connection.Insert(ToRow(audit));
            changed = true;
        });
        return changed;
    }

    public async Task<IReadOnlyList<SelfOrderAudit>> AuditAsync(string requestId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<SelfOrderAuditRow>().Where(row => row.RequestId == requestId)
            .OrderBy(row => row.OccurredAt).ToListAsync();
        return rows.Select(row => new SelfOrderAudit(row.Id, row.RequestId, row.Action, row.ActorId,
            DateTimeOffset.Parse(row.OccurredAt), row.SafeDetails)).ToList();
    }

    private static SelfOrderSessionRow ToRow(SelfOrderSession value) => new()
    {
        Id = value.Id, TableId = value.TableId, TokenHash = value.TokenHash,
        IssuedAt = value.IssuedAt.ToString("O"), ExpiresAt = value.ExpiresAt.ToString("O"),
        RoutingMode = (int)value.RoutingMode, RevokedAt = value.RevokedAt?.ToString("O")
    };

    private static SelfOrderSession ToSession(SelfOrderSessionRow row) => new(row.Id, row.TableId, row.TokenHash,
        DateTimeOffset.Parse(row.IssuedAt), DateTimeOffset.Parse(row.ExpiresAt), (SelfOrderRoutingMode)row.RoutingMode,
        string.IsNullOrWhiteSpace(row.RevokedAt) ? null : DateTimeOffset.Parse(row.RevokedAt));

    private static SelfOrderRequestRow ToRow(SelfOrderRequest value) => new()
    {
        Id = value.Id, SessionId = value.SessionId, TableId = value.TableId, TableName = value.TableName,
        OrderCode = value.OrderCode, IntentSessionId = value.SessionId, IdempotencyKey = value.IdempotencyKey,
        IntentKey = value.SessionId + ":" + value.IdempotencyKey,
        CartJson = value.CartJson, Subtotal = value.Subtotal, DiscountTotal = value.DiscountTotal,
        ServiceChargeTotal = value.ServiceChargeTotal, Tax = value.Tax, Total = value.Total,
        Status = (int)value.Status, CreatedAt = value.CreatedAt.ToString("O"), UpdatedAt = value.UpdatedAt.ToString("O"),
        Source = value.Source, ActorId = value.ActorId, RejectionReason = value.RejectionReason, OpenBillId = value.OpenBillId,
        RequestFingerprint = value.RequestFingerprint
    };

    private static SelfOrderRequest ToRequest(SelfOrderRequestRow row) => new(row.Id, row.SessionId, row.TableId,
        row.TableName, row.OrderCode, row.IdempotencyKey, row.CartJson, row.Subtotal, row.DiscountTotal,
        row.ServiceChargeTotal, row.Tax, row.Total, (SelfOrderRequestStatus)row.Status,
        DateTimeOffset.Parse(row.CreatedAt), DateTimeOffset.Parse(row.UpdatedAt), row.Source, row.ActorId,
        row.RejectionReason, row.OpenBillId, row.RequestFingerprint);

    private static SelfOrderAuditRow ToRow(SelfOrderAudit value) => new()
    {
        Id = value.Id, RequestId = value.RequestId, Action = value.Action, ActorId = value.ActorId,
        OccurredAt = value.OccurredAt.ToString("O"), SafeDetails = value.SafeDetails
    };
}
