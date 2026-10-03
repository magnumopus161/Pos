using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("dining_areas")]
internal sealed class DiningAreaRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    [Indexed] public int SortOrder { get; set; }
    [Indexed] public bool IsArchived { get; set; }
}

[Table("dining_table_audit_events")]
internal sealed class DiningTableAuditEventRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public int Action { get; set; }
    [Indexed] public string OccurredAt { get; set; } = "";
    [Indexed] public string ActorId { get; set; } = "";
    [Indexed] public string? WorkSessionId { get; set; }
    [Indexed] public string? SourceTableId { get; set; }
    [Indexed] public string? SourceOrderCode { get; set; }
    [Indexed] public string? TargetTableId { get; set; }
    [Indexed] public string? TargetOrderCode { get; set; }
    public string Details { get; set; } = "";
}

[Table("dining_tables")]
internal sealed class DiningTableRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string AreaId { get; set; } = "";
    public string Name { get; set; } = "";
    [Indexed] public int Status { get; set; }
    public int Seats { get; set; }
    [Indexed] public int SortOrder { get; set; }
    [Indexed] public bool IsArchived { get; set; }
    public string? CurrentOrderCode { get; set; }
    [Indexed] public string? ReservationId { get; set; }
    [Indexed] public string? ReservationActorId { get; set; }
    [Indexed] public string? ReservationShiftId { get; set; }
    public string UpdatedAt { get; set; } = "";
}

public sealed class SqliteDiningTableStore : IDiningTableStore
{
    private readonly SQLiteAsyncConnection _db;
    private bool _ready;

    public SqliteDiningTableStore(string databasePath)
    {
        _db = new SQLiteAsyncConnection(databasePath,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<DiningAreaRow>();
        await _db.CreateTableAsync<DiningTableRow>();
        await _db.CreateTableAsync<DiningTableAuditEventRow>();
        await PrepareReservationColumnsAsync(_db);
        await SqliteLanWorkspaceStore.PrepareAsync(_db);
        _ready = true;
    }

    public async Task<IReadOnlyList<DiningArea>> AreasAsync(bool includeArchived = false)
    {
        await ReadyAsync();
        var rows = await _db.Table<DiningAreaRow>().ToListAsync();
        return rows.Where(row => includeArchived || !row.IsArchived)
            .OrderBy(row => row.SortOrder).ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(ToArea).ToList();
    }

    public async Task<IReadOnlyList<DiningTable>> TablesAsync(bool includeArchived = false)
    {
        await ReadyAsync();
        var rows = await _db.Table<DiningTableRow>().ToListAsync();
        return rows.Where(row => includeArchived || !row.IsArchived)
            .OrderBy(row => row.SortOrder).ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(ToTable).ToList();
    }

    public async Task SaveAreaAsync(DiningArea area)
    {
        await ReadyAsync();
        var normalizedName = NormalizeName(area.Name);
        await _db.RunInTransactionAsync(connection =>
        {
            var duplicate = connection.Table<DiningAreaRow>().ToList()
                .Any(row => row.Id != area.Id && NormalizeName(row.Name) == normalizedName);
            if (duplicate) throw new InvalidOperationException("Tên khu vực đã tồn tại.");
            var row = ToRow(area);
            connection.InsertOrReplace(row);
            SqliteLanWorkspaceStore.Append(connection, "area", row.Id, row.Name, "area.upserted");
        });
    }

    public async Task ArchiveAreaAsync(string areaId)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var area = connection.Find<DiningAreaRow>(areaId);
            if (area is null) return;
            var activeTables = connection.Table<DiningTableRow>().Where(row => row.AreaId == areaId && !row.IsArchived).Count();
            if (activeTables > 0) throw new InvalidOperationException("Không thể lưu trữ khu vực còn bàn đang hoạt động.");
            area.IsArchived = true;
            connection.Update(area);
            SqliteLanWorkspaceStore.Append(connection, "area", area.Id, area.Name, "area.archived");
        });
    }

    public async Task RestoreAreaAsync(string areaId)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var area = connection.Find<DiningAreaRow>(areaId);
            if (area is null) throw new InvalidOperationException("Không tìm thấy khu vực.");
            area.IsArchived = false;
            connection.Update(area);
            SqliteLanWorkspaceStore.Append(connection, "area", area.Id, area.Name, "area.upserted");
        });
    }

    public async Task DeleteAreaAsync(string areaId)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var area = connection.Find<DiningAreaRow>(areaId);
            if (area is null) return;
            if (!area.IsArchived) throw new InvalidOperationException("Chỉ xóa được khu vực đã lưu trữ.");
            var referencedTables = connection.Table<DiningTableRow>().Where(row => row.AreaId == areaId).Count();
            if (referencedTables > 0) throw new InvalidOperationException("Không thể xóa khu vực còn bàn. Hãy xóa hoặc chuyển các bàn trước.");
            connection.Delete(area);
            SqliteLanWorkspaceStore.Append(connection, "area", area.Id, "deleted", "area.archived");
        });
    }

    public async Task SaveTableAsync(DiningTable table)
    {
        await ReadyAsync();
        var normalizedName = NormalizeName(table.Name);
        await _db.RunInTransactionAsync(connection =>
        {
            var area = connection.Find<DiningAreaRow>(table.AreaId);
            if (area is null || area.IsArchived) throw new InvalidOperationException("Khu vực của bàn không tồn tại hoặc đã lưu trữ.");
            if (connection.Table<DiningTableRow>().ToList().Any(row => row.Id != table.Id && row.AreaId == table.AreaId && NormalizeName(row.Name) == normalizedName))
                throw new InvalidOperationException("Tên bàn đã tồn tại trong khu vực.");
            var existing = connection.Find<DiningTableRow>(table.Id);
            if (existing is null)
            {
                var inserted = ToRow(table with { UpdatedAt = DateTimeOffset.UtcNow });
                connection.Insert(inserted);
                SqliteLanWorkspaceStore.Append(connection, "table", inserted.Id, inserted.UpdatedAt, "table.upserted");
                return;
            }
            if (table.UpdatedAt is null || existing.UpdatedAt != table.UpdatedAt.Value.ToString("O") ||
                existing.IsArchived != table.IsArchived || existing.CurrentOrderCode != table.CurrentOrderCode)
                throw new InvalidOperationException("Bàn đã thay đổi. Tải lại danh sách bàn.");
            if (table.Status == DiningTableStatus.Available && !string.IsNullOrWhiteSpace(existing.CurrentOrderCode))
                throw new InvalidOperationException("Bàn còn mã đơn. Hãy xác minh thanh toán trước khi dọn bàn.");
            var updated = ToRow(table with { UpdatedAt = NextRevision(existing.UpdatedAt) });
            updated.ReservationId = existing.ReservationId;
            updated.ReservationActorId = existing.ReservationActorId;
            updated.ReservationShiftId = existing.ReservationShiftId;
            connection.Update(updated);
            SqliteLanWorkspaceStore.Append(connection, "table", updated.Id, updated.UpdatedAt, "table.upserted");
        });
    }

    public async Task ArchiveTableAsync(string tableId)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var table = connection.Find<DiningTableRow>(tableId);
            if (table is null) return;
            if ((DiningTableStatus)table.Status is DiningTableStatus.Occupied or DiningTableStatus.AwaitingPayment ||
                !string.IsNullOrWhiteSpace(table.CurrentOrderCode))
                throw new InvalidOperationException("Không thể lưu trữ bàn còn đơn đang phục vụ hoặc chờ dọn.");
            table.IsArchived = true;
            table.Status = (int)DiningTableStatus.Disabled;
            table.CurrentOrderCode = null;
            table.UpdatedAt = NextRevision(table.UpdatedAt).ToString("O");
            connection.Update(table);
            SqliteLanWorkspaceStore.Append(connection, "table", table.Id, table.UpdatedAt, "table.archived");
        });
    }

    public async Task RestoreTableAsync(string tableId)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var table = connection.Find<DiningTableRow>(tableId) ?? throw new InvalidOperationException("Không tìm thấy bàn.");
            if (!table.IsArchived) throw new InvalidOperationException("Bàn không còn ở trạng thái lưu trữ.");
            if (!string.IsNullOrWhiteSpace(table.CurrentOrderCode)) throw new InvalidOperationException("Không thể khôi phục bàn còn mã đơn.");
            var area = connection.Find<DiningAreaRow>(table.AreaId);
            if (area is null || area.IsArchived) throw new InvalidOperationException("Hãy khôi phục khu vực của bàn trước.");
            table.IsArchived = false;
            table.Status = (int)DiningTableStatus.Available;
            table.UpdatedAt = NextRevision(table.UpdatedAt).ToString("O");
            connection.Update(table);
            SqliteLanWorkspaceStore.Append(connection, "table", table.Id, table.UpdatedAt, "table.upserted");
        });
    }

    public async Task DeleteTableAsync(string tableId)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var table = connection.Find<DiningTableRow>(tableId);
            if (table is null) return;
            if (!table.IsArchived) throw new InvalidOperationException("Chỉ xóa được bàn đã lưu trữ.");
            if (!string.IsNullOrWhiteSpace(table.CurrentOrderCode)) throw new InvalidOperationException("Không thể xóa bàn còn đơn đang phục vụ.");
            connection.Delete(table);
            SqliteLanWorkspaceStore.Append(connection, "table", table.Id, table.UpdatedAt, "table.archived");
        });
    }

    public async Task SetTableStatusAsync(string tableId, DiningTableStatus status, string? currentOrderCode = null, DateTimeOffset? expectedRevision = null)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var table = connection.Find<DiningTableRow>(tableId) ?? throw new InvalidOperationException("Không tìm thấy bàn.");
            if (table.IsArchived) throw new InvalidOperationException("Bàn đã lưu trữ.");
            if (expectedRevision is not null && table.UpdatedAt != expectedRevision.Value.ToString("O"))
                throw new InvalidOperationException("Bàn đã thay đổi. Tải lại danh sách bàn.");
            var requestedCode = string.IsNullOrWhiteSpace(currentOrderCode) ? null : currentOrderCode.Trim();
            if (!string.IsNullOrWhiteSpace(table.ReservationId))
                throw new InvalidOperationException("Bàn đang được giữ bởi một giỏ chưa lưu. Hãy hoàn tất hoặc hủy giỏ đó trước.");
            if (!string.IsNullOrWhiteSpace(table.CurrentOrderCode) &&
                (status == DiningTableStatus.Available || requestedCode != table.CurrentOrderCode))
                throw new InvalidOperationException("Bàn còn mã đơn. Hãy xác minh đơn và tải lại danh sách bàn trước khi đổi trạng thái.");
            table.Status = (int)status;
            table.CurrentOrderCode = requestedCode;
            table.UpdatedAt = NextRevision(table.UpdatedAt).ToString("O");
            connection.Update(table);
            SqliteLanWorkspaceStore.Append(connection, "table", table.Id, table.UpdatedAt, "table.status_changed");
        });
    }

    public async Task SwitchUncommittedCartTableAsync(string sourceTableId, DateTimeOffset sourceRevision, string targetTableId, DateTimeOffset targetRevision)
    {
        await ReadyAsync();
        if (string.Equals(sourceTableId, targetTableId, StringComparison.Ordinal))
            throw new InvalidOperationException("Bàn nguồn và bàn đích phải khác nhau.");
        await _db.RunInTransactionAsync(connection =>
        {
            var source = connection.Find<DiningTableRow>(sourceTableId) ?? throw new InvalidOperationException("Không tìm thấy bàn nguồn.");
            var target = connection.Find<DiningTableRow>(targetTableId) ?? throw new InvalidOperationException("Không tìm thấy bàn đích.");
            if (source.IsArchived || target.IsArchived ||
                source.UpdatedAt != sourceRevision.ToString("O") || target.UpdatedAt != targetRevision.ToString("O"))
                throw new InvalidOperationException("Bàn đã thay đổi. Tải lại danh sách bàn.");
            if ((DiningTableStatus)source.Status != DiningTableStatus.Occupied ||
                (DiningTableStatus)target.Status != DiningTableStatus.Available ||
                !string.IsNullOrWhiteSpace(source.CurrentOrderCode) || !string.IsNullOrWhiteSpace(target.CurrentOrderCode))
                throw new InvalidOperationException("Bàn còn đơn hoặc không còn trống. Tải lại danh sách bàn.");
            source.Status = (int)DiningTableStatus.Available;
            target.Status = (int)DiningTableStatus.Occupied;
            source.UpdatedAt = NextRevision(source.UpdatedAt).ToString("O");
            target.UpdatedAt = NextRevision(target.UpdatedAt).ToString("O");
            connection.Update(source);
            connection.Update(target);
            SqliteLanWorkspaceStore.Append(connection, "table", source.Id, source.UpdatedAt, "table.status_changed");
            SqliteLanWorkspaceStore.Append(connection, "table", target.Id, target.UpdatedAt, "table.status_changed");
        });
    }

    public async Task TransferTableAsync(string sourceTableId, string targetTableId, string? currentOrderCode, string actorId, string? workSessionId = null)
    {
        await ReadyAsync();
        if (string.Equals(sourceTableId, targetTableId, StringComparison.Ordinal))
            throw new InvalidOperationException("Bàn nguồn và bàn đích phải khác nhau.");

        var sourceOrderCode = string.IsNullOrWhiteSpace(currentOrderCode) ? null : currentOrderCode.Trim();
        var audit = DiningTableAuditEvent.Transfer(actorId, sourceTableId, targetTableId, sourceOrderCode, workSessionId: workSessionId);
        await _db.RunInTransactionAsync(connection =>
        {
            var source = connection.Find<DiningTableRow>(sourceTableId) ?? throw new InvalidOperationException("Không tìm thấy bàn nguồn.");
            var target = connection.Find<DiningTableRow>(targetTableId) ?? throw new InvalidOperationException("Không tìm thấy bàn đích.");
            if (source.IsArchived || target.IsArchived) throw new InvalidOperationException("Không thể chuyển bàn đã lưu trữ.");
            if ((DiningTableStatus)source.Status is DiningTableStatus.Available or DiningTableStatus.Disabled or DiningTableStatus.NeedsCleaning)
                throw new InvalidOperationException("Bàn nguồn chưa có đơn đang phục vụ để chuyển.");
            if ((DiningTableStatus)target.Status is not DiningTableStatus.Available)
                throw new InvalidOperationException("Bàn đích phải đang trống. Gộp bàn sẽ được xử lý bằng thao tác riêng.");

            if (string.IsNullOrWhiteSpace(source.CurrentOrderCode) ||
                (sourceOrderCode is not null && sourceOrderCode != source.CurrentOrderCode))
                throw new InvalidOperationException("Mã đơn bàn nguồn đã thay đổi. Tải lại danh sách bàn.");
            if (!string.IsNullOrWhiteSpace(target.CurrentOrderCode))
                throw new InvalidOperationException("Bàn đích còn mã đơn. Tải lại danh sách bàn.");
            var movedStatus = (DiningTableStatus)source.Status;
            var movedOrderCode = source.CurrentOrderCode;
            source.Status = (int)DiningTableStatus.Available;
            source.CurrentOrderCode = null;
            source.UpdatedAt = NextRevision(source.UpdatedAt).ToString("O");
            target.Status = (int)movedStatus;
            target.CurrentOrderCode = movedOrderCode;
            target.UpdatedAt = NextRevision(target.UpdatedAt).ToString("O");
            connection.Update(source);
            connection.Update(target);
            SqliteLanWorkspaceStore.Append(connection, "table", source.Id, source.UpdatedAt, "table.status_changed");
            SqliteLanWorkspaceStore.Append(connection, "table", target.Id, target.UpdatedAt, "table.status_changed");
            connection.Insert(ToRow(audit with { SourceOrderCode = movedOrderCode }));
        });
    }

    public async Task<IReadOnlyList<DiningTableAuditEvent>> AuditEventsAsync(int limit = 100)
    {
        await ReadyAsync();
        var take = Math.Clamp(limit, 1, 500);
        var rows = await _db.Table<DiningTableAuditEventRow>().OrderByDescending(row => row.OccurredAt).Take(take).ToListAsync();
        return rows.Select(ToAudit).ToList();
    }

    private static DiningArea ToArea(DiningAreaRow row) => new(row.Id, row.Name, row.SortOrder, row.IsArchived);

    private static DiningTable ToTable(DiningTableRow row) => new(
        row.Id, row.AreaId, row.Name, (DiningTableStatus)row.Status, row.Seats, row.SortOrder,
        row.IsArchived, row.CurrentOrderCode,
        string.IsNullOrWhiteSpace(row.UpdatedAt) ? null : DateTimeOffset.Parse(row.UpdatedAt));

    private static DiningTableAuditEvent ToAudit(DiningTableAuditEventRow row) => new(
        row.Id,
        (DiningTableAuditAction)row.Action,
        DateTimeOffset.Parse(row.OccurredAt),
        row.ActorId,
        row.WorkSessionId,
        row.SourceTableId,
        row.SourceOrderCode,
        row.TargetTableId,
        row.TargetOrderCode,
        row.Details);

    internal static DateTimeOffset NextRevision(string previous)
    {
        var now = DateTimeOffset.UtcNow;
        if (DateTimeOffset.TryParse(previous, out var earlier) && now <= earlier)
            return earlier.ToUniversalTime().AddTicks(1);
        return now;
    }

    internal static async Task PrepareReservationColumnsAsync(SQLiteAsyncConnection db)
    {
        foreach (var (column, definition) in new[]
        {
            ("ReservationId", "TEXT NULL"),
            ("ReservationActorId", "TEXT NULL"),
            ("ReservationShiftId", "TEXT NULL"),
        })
        {
            try { await db.ExecuteAsync($"ALTER TABLE dining_tables ADD COLUMN {column} {definition}"); }
            catch (SQLiteException ex) when (ex.Message.Contains("duplicate column", StringComparison.OrdinalIgnoreCase)) { }
        }
    }

    private static string NormalizeName(string value) =>
        string.Join(' ', value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();

    private static DiningAreaRow ToRow(DiningArea area) => new()
    {
        Id = area.Id,
        Name = DiningArea.NormalizeName(area.Name),
        SortOrder = area.SortOrder,
        IsArchived = area.IsArchived,
    };

    private static DiningTableRow ToRow(DiningTable table) => new()
    {
        Id = table.Id,
        AreaId = table.AreaId,
        Name = DiningTable.NormalizeName(table.Name),
        Status = (int)table.Status,
        Seats = table.Seats,
        SortOrder = table.SortOrder,
        IsArchived = table.IsArchived,
        CurrentOrderCode = table.CurrentOrderCode,
        ReservationId = null,
        ReservationActorId = null,
        ReservationShiftId = null,
        UpdatedAt = (table.UpdatedAt ?? DateTimeOffset.Now).ToString("O"),
    };

    private static DiningTableAuditEventRow ToRow(DiningTableAuditEvent audit) => new()
    {
        Id = audit.Id,
        Action = (int)audit.Action,
        OccurredAt = audit.OccurredAt.ToString("O"),
        ActorId = audit.ActorId,
        WorkSessionId = audit.WorkSessionId,
        SourceTableId = audit.SourceTableId,
        SourceOrderCode = audit.SourceOrderCode,
        TargetTableId = audit.TargetTableId,
        TargetOrderCode = audit.TargetOrderCode,
        Details = audit.Details,
    };
}
