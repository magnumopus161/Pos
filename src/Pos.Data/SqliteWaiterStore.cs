using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("waiter_pairing_codes")]
internal sealed class WaiterPairingRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string CodeHash { get; set; } = "";
    public string IssuedBy { get; set; } = "";
    public string IssuedAt { get; set; } = "";
    [Indexed] public string ExpiresAt { get; set; } = "";
    public string? UsedAt { get; set; }
}

[Table("waiter_devices")]
internal sealed class WaiterDeviceRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    [Indexed] public string UserId { get; set; } = "";
    public string UserDisplayName { get; set; } = "";
    [Indexed(Unique = true)] public string TokenHash { get; set; } = "";
    public string PairedAt { get; set; } = "";
    [Indexed] public string ExpiresAt { get; set; } = "";
    public string LastSeenAt { get; set; } = "";
    public string? RevokedAt { get; set; }
}

[Table("waiter_bill_commands")]
internal sealed class WaiterBillCommandRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string DeviceId { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    [Indexed(Unique = true)] public string IntentKey { get; set; } = "";
    public string Fingerprint { get; set; } = "";
    public string ResultJson { get; set; } = "";
    public string CreatedAt { get; set; } = "";
}

[Table("waiter_audit")]
internal sealed class WaiterAuditRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string DeviceId { get; set; } = "";
    [Indexed] public string ActorId { get; set; } = "";
    public string Action { get; set; } = "";
    [Indexed] public string OccurredAt { get; set; } = "";
    public string? BillId { get; set; }
    public int? Revision { get; set; }
    public string SafeDetails { get; set; } = "";
}

public sealed class SqliteWaiterStore(string databasePath) : IWaiterDeviceStore
{
    private readonly SQLiteAsyncConnection _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    private async Task ReadyAsync()
    {
        await _db.CreateTableAsync<WaiterPairingRow>();
        await _db.CreateTableAsync<WaiterDeviceRow>();
        await _db.CreateTableAsync<WaiterBillCommandRow>();
        await _db.CreateTableAsync<WaiterAuditRow>();
        await _db.CreateTableAsync<OpenBillRow>();
        await _db.CreateTableAsync<OpenBillAuditRow>();
        await SqliteLanBillEventJournal.PrepareAsync(_db);
        await _db.CreateTableAsync<PaymentSessionRow>();
        await _db.CreateTableAsync<OrderRow>();
        await _db.CreateTableAsync<DiningTableRow>();
    }

    public async Task SavePairingAsync(WaiterPairingCode pairing, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.InsertAsync(new WaiterPairingRow { Id = pairing.Id, CodeHash = pairing.CodeHash,
            IssuedBy = pairing.IssuedBy, IssuedAt = pairing.IssuedAt.ToString("O"),
            ExpiresAt = DateTimeOffset.MaxValue.ToString("O"), UsedAt = pairing.UsedAt?.ToString("O") });
    }

    public async Task<WaiterDevice> PairAsync(string codeHash, WaiterDevice device, WaiterAudit audit, DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var code = connection.Table<WaiterPairingRow>().FirstOrDefault(x => x.CodeHash == codeHash);
            if (code is null || code.UsedAt is not null)
                throw new UnauthorizedAccessException("Thông tin đăng nhập hoặc mã ghép nối không hợp lệ.");
            code.UsedAt = now.ToString("O");
            connection.Update(code);
            connection.Insert(ToRow(device));
            connection.Insert(ToRow(audit));
        });
        return device;
    }

    public async Task<WaiterPairingCode?> FindPairingByCodeHashAsync(string codeHash, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.Table<WaiterPairingRow>().Where(x => x.CodeHash == codeHash).FirstOrDefaultAsync();
        return row is null ? null : ToPairing(row);
    }

    public async Task<WaiterDevice?> FindByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.Table<WaiterDeviceRow>().Where(x => x.TokenHash == tokenHash).FirstOrDefaultAsync();
        return row is null ? null : ToDevice(row);
    }

    public async Task<IReadOnlyList<WaiterDevice>> DevicesAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        return (await _db.Table<WaiterDeviceRow>().OrderByDescending(x => x.PairedAt).ToListAsync()).Select(ToDevice).ToList();
    }

    public async Task RevokeAsync(string deviceId, WaiterAudit audit, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<WaiterDeviceRow>(deviceId) ?? throw new InvalidOperationException("Không tìm thấy thiết bị.");
            if (row.RevokedAt is null) { row.RevokedAt = audit.OccurredAt.ToString("O"); connection.Update(row); }
            connection.InsertOrReplace(ToRow(audit));
        });
    }

    public async Task TouchAsync(string deviceId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<WaiterDeviceRow>(deviceId);
        if (row is null || row.RevokedAt is not null) return;
        row.LastSeenAt = now.ToString("O");
        await _db.UpdateAsync(row);
    }

    public async Task<IReadOnlyList<WaiterAudit>> AuditAsync(int limit = 100, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        return (await _db.Table<WaiterAuditRow>().OrderByDescending(x => x.OccurredAt).Take(Math.Clamp(limit, 1, 500)).ToListAsync())
            .Select(ToAudit).ToList();
    }

    public async Task<WaiterBillResult?> FindBillResultAsync(string deviceId, string idempotencyKey, string fingerprint,
        CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var intent = deviceId + ":" + idempotencyKey;
        var row = await _db.Table<WaiterBillCommandRow>().Where(x => x.IntentKey == intent).FirstOrDefaultAsync();
        if (row is null) return null;
        if (!string.Equals(row.Fingerprint, fingerprint, StringComparison.Ordinal))
            throw new InvalidOperationException("Mã chống gửi trùng đã được dùng cho nội dung khác.");
        return JsonSerializer.Deserialize<WaiterBillResult>(row.ResultJson)
            ?? throw new InvalidOperationException("Kết quả thao tác đã lưu không hợp lệ.");
    }

    public async Task<WaiterBillResult> SaveBillIdempotentlyAsync(OpenBill bill, WaiterDevice device, string workSessionId,
        string idempotencyKey, string fingerprint, bool sendToKitchen, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        WaiterBillResult? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var intent = device.Id + ":" + idempotencyKey;
            var previous = connection.Table<WaiterBillCommandRow>().FirstOrDefault(x => x.IntentKey == intent);
            if (previous is not null)
            {
                if (!string.Equals(previous.Fingerprint, fingerprint, StringComparison.Ordinal))
                    throw new InvalidOperationException("Mã chống gửi trùng đã được dùng cho nội dung khác.");
                result = JsonSerializer.Deserialize<WaiterBillResult>(previous.ResultJson)
                    ?? throw new InvalidOperationException("Kết quả thao tác đã lưu không hợp lệ.");
                return;
            }
            SqliteOpenBillStore.GuardFinancial(connection, bill.OrderCode);
            var current = connection.Find<OpenBillRow>(bill.Id);
            if (current is null)
            {
                if (bill.Revision != 0) throw Conflict();
            }
            else if (current.Revision != bill.Revision || current.State != (int)OpenBillState.Open
                || current.OrderCode != bill.OrderCode ||
                !SqliteOpenBillStore.TableStillOwned(connection,
                    SqliteOpenBillStore.FromRow(current).RestoreCart().DiningTable, current.OrderCode))
                throw Conflict();
            var saved = bill with { Revision = checked(bill.Revision + 1) };
            if (current is null) connection.Insert(SqliteOpenBillStore.ToRow(saved));
            else connection.Update(SqliteOpenBillStore.ToRow(saved));
            SqliteOpenBillStore.SyncTable(connection, current is null ? null : SqliteOpenBillStore.FromRow(current).RestoreCart().DiningTable,
                saved.RestoreCart().DiningTable, saved.OrderCode);
            SqliteOpenBillStore.WriteAudit(connection, saved, device.UserId, workSessionId);
            var audit = new WaiterAudit("waiter-audit-" + Guid.NewGuid().ToString("N"), device.Id, device.UserId,
                current is null ? "BillCreate" : "BillUpdate", DateTimeOffset.UtcNow, saved.Id, saved.Revision,
                "Đã lưu bill từ thiết bị phục vụ.");
            connection.Insert(ToRow(audit));
            result = new(saved.Id, saved.OrderCode, saved.Revision, saved.RestoreCart().Total, false);
            connection.Insert(new WaiterBillCommandRow { Id = "waiter-command-" + Guid.NewGuid().ToString("N"),
                DeviceId = device.Id, IdempotencyKey = idempotencyKey, IntentKey = intent, Fingerprint = fingerprint,
                ResultJson = JsonSerializer.Serialize(result), CreatedAt = DateTimeOffset.UtcNow.ToString("O") });
        });
        return result!;
    }

    public async Task<WaiterBillResult> MarkKitchenSentAsync(string deviceId, string idempotencyKey, WaiterAudit audit,
        CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        WaiterBillResult? result = null;
        var intent = deviceId + ":" + idempotencyKey;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Table<WaiterBillCommandRow>().FirstOrDefault(x => x.IntentKey == intent)
                ?? throw new InvalidOperationException("Không tìm thấy thao tác phục vụ.");
            result = (JsonSerializer.Deserialize<WaiterBillResult>(row.ResultJson)
                ?? throw new InvalidOperationException("Kết quả thao tác đã lưu không hợp lệ.")) with { SentToKitchen = true };
            row.ResultJson = JsonSerializer.Serialize(result);
            connection.Update(row);
            connection.InsertOrReplace(ToRow(audit));
        });
        return result!;
    }

    public async Task AppendAuditAsync(WaiterAudit audit, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(ToRow(audit));
    }

    private static WaiterPairingCode ToPairing(WaiterPairingRow x) => new(x.Id, x.CodeHash, x.IssuedBy,
        DateTimeOffset.Parse(x.IssuedAt), string.IsNullOrWhiteSpace(x.UsedAt) ? null : DateTimeOffset.Parse(x.UsedAt));
    private static WaiterDeviceRow ToRow(WaiterDevice x) => new() { Id = x.Id, Name = x.Name, UserId = x.UserId,
        UserDisplayName = x.UserDisplayName, TokenHash = x.TokenHash, PairedAt = x.PairedAt.ToString("O"),
        ExpiresAt = DateTimeOffset.MaxValue.ToString("O"), LastSeenAt = x.LastSeenAt.ToString("O"), RevokedAt = x.RevokedAt?.ToString("O") };
    private static WaiterDevice ToDevice(WaiterDeviceRow x) => new(x.Id, x.Name, x.UserId, x.UserDisplayName, x.TokenHash,
        DateTimeOffset.Parse(x.PairedAt), DateTimeOffset.Parse(x.LastSeenAt),
        string.IsNullOrWhiteSpace(x.RevokedAt) ? null : DateTimeOffset.Parse(x.RevokedAt));
    private static WaiterAuditRow ToRow(WaiterAudit x) => new() { Id = x.Id, DeviceId = x.DeviceId, ActorId = x.ActorId,
        Action = x.Action, OccurredAt = x.OccurredAt.ToString("O"), BillId = x.BillId, Revision = x.Revision, SafeDetails = x.SafeDetails };
    private static WaiterAudit ToAudit(WaiterAuditRow x) => new(x.Id, x.DeviceId, x.ActorId, x.Action,
        DateTimeOffset.Parse(x.OccurredAt), x.BillId, x.Revision, x.SafeDetails);
    private static InvalidOperationException Conflict() => new("Bill đã thay đổi hoặc bị khóa thanh toán. Hãy tải lại.");
}
