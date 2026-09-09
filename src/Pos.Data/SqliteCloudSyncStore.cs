using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("cloud_sync_outbox")]
internal sealed class CloudOutboxRow
{
    [PrimaryKey] public string EventId { get; set; } = "";
    [Indexed] public string StoreId { get; set; } = "";
    [Indexed] public long Sequence { get; set; }
    public string OccurredAt { get; set; } = "";
    public int SchemaVersion { get; set; }
    public string PayloadJson { get; set; } = "";
    public int AttemptCount { get; set; }
    [Indexed] public string NextAttemptAt { get; set; } = "";
    [Indexed] public string DeliveredAt { get; set; } = "";
    public string LastAttemptAt { get; set; } = "";
    public string LastErrorCode { get; set; } = "";
}

public sealed class SqliteCloudSyncStore(string databasePath) : ICloudSyncOutbox
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _ready;

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _gate.WaitAsync();
        try
        {
            if (_ready) return;
            await _db.CreateTableAsync<CloudOutboxRow>();
            _ready = true;
        }
        finally { _gate.Release(); }
    }

    public async Task<CloudOutboxItem> EnqueueAsync(string storeId, CloudDashboardSnapshot snapshot, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        cancellationToken.ThrowIfCancellationRequested();
        snapshot.Validate();
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var rows = await _db.Table<CloudOutboxRow>().OrderByDescending(x => x.Sequence).ToListAsync();
            foreach (var obsolete in rows.Where(x => x.DeliveredAt.Length == 0 && x.StoreId != storeId))
                await _db.DeleteAsync(obsolete);
            rows = [.. rows.Where(x => x.DeliveredAt.Length > 0 || x.StoreId == storeId)];
            var pending = rows.FirstOrDefault(x => x.DeliveredAt.Length == 0 && x.StoreId == storeId);
            if (pending is not null)
            {
                // Aggregate snapshots are superseding state, not financial events. Keep one durable
                // pending event while offline so a long outage cannot grow the database without bound.
                pending.OccurredAt = snapshot.CapturedAt.ToUniversalTime().ToString("O");
                pending.SchemaVersion = snapshot.SchemaVersion;
                pending.PayloadJson = JsonSerializer.Serialize(snapshot);
                await _db.UpdateAsync(pending);
                return ToItem(pending);
            }
            var envelope = new CloudSyncEnvelope(storeId, Guid.NewGuid().ToString("N"), (rows.FirstOrDefault()?.Sequence ?? 0) + 1,
                snapshot.CapturedAt, snapshot.SchemaVersion, snapshot);
            var row = new CloudOutboxRow
            {
                EventId = envelope.EventId, StoreId = storeId, Sequence = envelope.Sequence,
                OccurredAt = envelope.OccurredAt.ToUniversalTime().ToString("O"), SchemaVersion = envelope.SchemaVersion,
                PayloadJson = JsonSerializer.Serialize(snapshot), NextAttemptAt = envelope.OccurredAt.ToUniversalTime().ToString("O")
            };
            await _db.InsertAsync(row);
            return ToItem(row);
        }
        finally { _gate.Release(); }
    }

    public async Task<IReadOnlyList<CloudOutboxItem>> PendingAsync(DateTimeOffset now, int limit = 20, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        cancellationToken.ThrowIfCancellationRequested();
        var rows = await _db.Table<CloudOutboxRow>().Where(x => x.DeliveredAt == "").OrderBy(x => x.Sequence).ToListAsync();
        return [.. rows.Where(x => Parse(x.NextAttemptAt) is not { } next || next <= now).Take(Math.Clamp(limit, 1, 100)).Select(ToItem)];
    }

    public async Task MarkDeliveredAsync(string eventId, DateTimeOffset deliveredAt, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested();
        var row = await _db.FindAsync<CloudOutboxRow>(eventId) ?? throw new InvalidOperationException("Cloud outbox event không tồn tại.");
        if (row.DeliveredAt.Length > 0) return;
        row.DeliveredAt = deliveredAt.ToUniversalTime().ToString("O"); row.LastAttemptAt = row.DeliveredAt; row.LastErrorCode = "";
        await _db.UpdateAsync(row);
        var cutoff = deliveredAt.AddDays(-7);
        var deliveredRows = await _db.Table<CloudOutboxRow>().Where(x => x.DeliveredAt != "").ToListAsync();
        foreach (var expired in deliveredRows.Where(x => Parse(x.DeliveredAt) is { } at && at < cutoff))
            await _db.DeleteAsync(expired);
    }

    public async Task MarkFailedAsync(string eventId, string errorCode, DateTimeOffset attemptedAt, CancellationToken cancellationToken = default)
    {
        await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested();
        var row = await _db.FindAsync<CloudOutboxRow>(eventId) ?? throw new InvalidOperationException("Cloud outbox event không tồn tại.");
        row.AttemptCount++;
        row.LastAttemptAt = attemptedAt.ToUniversalTime().ToString("O");
        row.LastErrorCode = string.IsNullOrWhiteSpace(errorCode) ? "SYNC_FAILED" : errorCode[..Math.Min(40, errorCode.Length)];
        var delay = Math.Min(300, 5 * Math.Pow(2, Math.Min(row.AttemptCount - 1, 6)));
        row.NextAttemptAt = attemptedAt.AddSeconds(delay).ToUniversalTime().ToString("O");
        await _db.UpdateAsync(row);
    }

    public async Task<CloudSyncStatus> StatusAsync(bool enabled, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (!enabled) return CloudSyncStatus.Disabled;
        await ReadyAsync(); cancellationToken.ThrowIfCancellationRequested();
        var rows = await _db.Table<CloudOutboxRow>().OrderByDescending(x => x.Sequence).ToListAsync();
        var pending = rows.Where(x => x.DeliveredAt.Length == 0).ToList();
        var lastSuccess = rows.Select(x => Parse(x.DeliveredAt)).Where(x => x.HasValue).Max();
        var lastAttempt = rows.Select(x => Parse(x.LastAttemptAt)).Where(x => x.HasValue).Max();
        var next = pending.Select(x => Parse(x.NextAttemptAt)).Where(x => x.HasValue).Min();
        var state = pending.Count == 0 ? "Synced" : pending.Any(x => x.LastErrorCode.Length > 0) ? "Retrying" : "Pending";
        var message = state switch { "Synced" => "Đã đồng bộ.", "Retrying" => "Đang chờ thử lại nền.", _ => "Đang chờ đồng bộ." };
        return new(true, pending.Count, lastSuccess, lastAttempt, next, state, message);
    }

    private static CloudOutboxItem ToItem(CloudOutboxRow row)
    {
        var snapshot = JsonSerializer.Deserialize<CloudDashboardSnapshot>(row.PayloadJson) ?? throw new InvalidOperationException("Cloud outbox bị hỏng.");
        return new(new(row.StoreId, row.EventId, row.Sequence, DateTimeOffset.Parse(row.OccurredAt), row.SchemaVersion, snapshot),
            row.AttemptCount, Parse(row.NextAttemptAt), Parse(row.DeliveredAt), row.LastErrorCode);
    }
    private static DateTimeOffset? Parse(string value) => DateTimeOffset.TryParse(value, out var parsed) ? parsed : null;
}

[Table("cloud_projection_events")]
internal sealed class CloudProjectionEventRow
{
    [PrimaryKey] public string EventId { get; set; } = "";
    [Indexed] public string StoreId { get; set; } = "";
    public long Sequence { get; set; }
    public string ReceivedAt { get; set; } = "";
}

[Table("cloud_dashboard_projections")]
internal sealed class CloudProjectionRow
{
    [PrimaryKey] public string StoreId { get; set; } = "";
    public string EventId { get; set; } = "";
    public long Sequence { get; set; }
    public string PayloadJson { get; set; } = "";
    public string ReceivedAt { get; set; } = "";
}

[Table("cloud_ingest_nonces")]
internal sealed class CloudNonceRow
{
    [PrimaryKey] public string Key { get; set; } = "";
    [Indexed] public string ExpiresAt { get; set; } = "";
}

public sealed record CloudProjection(CloudDashboardSnapshot Snapshot, long Sequence, DateTimeOffset ReceivedAt);
public sealed record CloudIngestResult(bool Duplicate, bool Applied);

public sealed class SqliteCloudProjectionStore(string databasePath)
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _ready;
    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _gate.WaitAsync();
        try
        {
            if (_ready) return;
            await _db.CreateTableAsync<CloudProjectionEventRow>();
            await _db.CreateTableAsync<CloudProjectionRow>();
            await _db.CreateTableAsync<CloudNonceRow>();
            _ready = true;
        }
        finally { _gate.Release(); }
    }

    public async Task<bool> TryUseNonceAsync(string storeId, string nonce, DateTimeOffset expiresAt)
    {
        await ReadyAsync();
        var now = expiresAt.AddMinutes(-5);
        var rows = await _db.Table<CloudNonceRow>().ToListAsync();
        foreach (var expired in rows.Where(x => Parse(x.ExpiresAt) is { } at && at < now))
            await _db.DeleteAsync(expired);
        var key = storeId + ":" + nonce;
        try { await _db.InsertAsync(new CloudNonceRow { Key = key, ExpiresAt = expiresAt.ToUniversalTime().ToString("O") }); return true; }
        catch (SQLiteException) { return false; }
    }

    public async Task<CloudIngestResult> ApplyAsync(CloudSyncEnvelope envelope, DateTimeOffset receivedAt)
    {
        await ReadyAsync();
        envelope.Payload.Validate();
        await _gate.WaitAsync();
        try
        {
            var result = new CloudIngestResult(false, false);
            await _db.RunInTransactionAsync(connection =>
            {
                if (connection.Find<CloudProjectionEventRow>(envelope.EventId) is not null)
                {
                    result = new(true, false);
                    return;
                }
                var current = connection.Find<CloudProjectionRow>(envelope.StoreId);
                var applied = current is null || envelope.Sequence > current.Sequence;
                connection.Insert(new CloudProjectionEventRow { EventId = envelope.EventId, StoreId = envelope.StoreId, Sequence = envelope.Sequence, ReceivedAt = receivedAt.ToUniversalTime().ToString("O") });
                if (applied)
                    connection.InsertOrReplace(new CloudProjectionRow { StoreId = envelope.StoreId, EventId = envelope.EventId, Sequence = envelope.Sequence, PayloadJson = JsonSerializer.Serialize(envelope.Payload), ReceivedAt = receivedAt.ToUniversalTime().ToString("O") });
                result = new(false, applied);
            });
            var cutoff = receivedAt.AddMinutes(-10);
            var nonceRows = await _db.Table<CloudNonceRow>().ToListAsync();
            foreach (var expired in nonceRows.Where(x => Parse(x.ExpiresAt) is { } at && at < cutoff))
                await _db.DeleteAsync(expired);
            return result;
        }
        finally { _gate.Release(); }
    }

    public async Task<CloudProjection?> FindAsync(string storeId)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<CloudProjectionRow>(storeId);
        if (row is null) return null;
        return new(JsonSerializer.Deserialize<CloudDashboardSnapshot>(row.PayloadJson)!, row.Sequence, DateTimeOffset.Parse(row.ReceivedAt));
    }

    public async Task<IReadOnlyList<string>> StoreIdsAsync()
    {
        await ReadyAsync();
        return [.. (await _db.Table<CloudProjectionRow>().OrderBy(x => x.StoreId).ToListAsync()).Select(x => x.StoreId)];
    }

    private static DateTimeOffset? Parse(string value) => DateTimeOffset.TryParse(value, out var parsed) ? parsed : null;
}
