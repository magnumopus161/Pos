namespace Pos.Core;

public enum DiningTableStatus
{
    Available,
    Occupied,
    AwaitingPayment,
    NeedsCleaning,
    Disabled,
}

public sealed record DiningArea(
    string Id,
    string Name,
    int SortOrder = 0,
    bool IsArchived = false)
{
    public static DiningArea Create(string name, int sortOrder = 0) => new(Guid.NewGuid().ToString("N"), NormalizeName(name), sortOrder);

    public static string NormalizeName(string value)
    {
        var name = (value ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Tên khu vực không được để trống.");
        if (name.Length > 80) throw new InvalidOperationException("Tên khu vực tối đa 80 ký tự.");
        return name;
    }
}

public sealed record DiningTable(
    string Id,
    string AreaId,
    string Name,
    DiningTableStatus Status = DiningTableStatus.Available,
    int Seats = 0,
    int SortOrder = 0,
    bool IsArchived = false,
    string? CurrentOrderCode = null,
    DateTimeOffset? UpdatedAt = null)
{
    public static DiningTable Create(string areaId, string name, int seats = 0, int sortOrder = 0) =>
        new(Guid.NewGuid().ToString("N"), RequireArea(areaId), NormalizeName(name), DiningTableStatus.Available, ValidateSeats(seats), sortOrder, UpdatedAt: DateTimeOffset.Now);

    public DiningTable Rename(string name) => this with { Name = NormalizeName(name), UpdatedAt = DateTimeOffset.Now };
    public DiningTable MoveToArea(string areaId) => this with { AreaId = RequireArea(areaId), UpdatedAt = DateTimeOffset.Now };
    public DiningTable WithSeats(int seats) => this with { Seats = ValidateSeats(seats), UpdatedAt = DateTimeOffset.Now };

    public static string NormalizeName(string value)
    {
        var name = (value ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(name)) throw new InvalidOperationException("Tên bàn không được để trống.");
        if (name.Length > 40) throw new InvalidOperationException("Tên bàn tối đa 40 ký tự.");
        return name;
    }

    private static string RequireArea(string areaId)
    {
        if (string.IsNullOrWhiteSpace(areaId)) throw new InvalidOperationException("Bàn phải thuộc một khu vực.");
        return areaId.Trim();
    }

    private static int ValidateSeats(int seats)
    {
        if (seats < 0 || seats > 100) throw new InvalidOperationException("Số ghế phải từ 0 đến 100.");
        return seats;
    }
}

public sealed record DiningTableSnapshot(
    string TableId,
    string TableName,
    string AreaId,
    string AreaName,
    string? ReservationId = null);

public enum DiningTableAuditAction
{
    StatusChanged,
    Transferred,
    Merged,
    Split,
}

public sealed record DiningTableAuditEvent(
    string Id,
    DiningTableAuditAction Action,
    DateTimeOffset OccurredAt,
    string ActorId,
    string? WorkSessionId = null,
    string? SourceTableId = null,
    string? SourceOrderCode = null,
    string? TargetTableId = null,
    string? TargetOrderCode = null,
    string Details = "")
{
    public static DiningTableAuditEvent Transfer(
        string actorId,
        string sourceTableId,
        string targetTableId,
        string? sourceOrderCode,
        string? targetOrderCode = null,
        string? workSessionId = null,
        string details = "") => new(
            Guid.NewGuid().ToString("N"),
            DiningTableAuditAction.Transferred,
            DateTimeOffset.Now,
            RequireActor(actorId),
            string.IsNullOrWhiteSpace(workSessionId) ? null : workSessionId.Trim(),
            RequireTable(sourceTableId),
            string.IsNullOrWhiteSpace(sourceOrderCode) ? null : sourceOrderCode.Trim(),
            RequireTable(targetTableId),
            string.IsNullOrWhiteSpace(targetOrderCode) ? null : targetOrderCode.Trim(),
            details.Trim());

    private static string RequireActor(string actorId)
    {
        if (string.IsNullOrWhiteSpace(actorId)) throw new InvalidOperationException("Thiếu người thực hiện thao tác bàn.");
        return actorId.Trim();
    }

    private static string RequireTable(string tableId)
    {
        if (string.IsNullOrWhiteSpace(tableId)) throw new InvalidOperationException("Thiếu bàn nguồn hoặc bàn đích.");
        return tableId.Trim();
    }
}

public interface IDiningTableStore
{
    Task<IReadOnlyList<DiningArea>> AreasAsync(bool includeArchived = false);
    Task<IReadOnlyList<DiningTable>> TablesAsync(bool includeArchived = false);
    Task SaveAreaAsync(DiningArea area);
    Task ArchiveAreaAsync(string areaId);
    Task RestoreAreaAsync(string areaId);
    Task DeleteAreaAsync(string areaId);
    Task SaveTableAsync(DiningTable table);
    Task ArchiveTableAsync(string tableId);
    Task RestoreTableAsync(string tableId);
    Task DeleteTableAsync(string tableId);
    Task SetTableStatusAsync(string tableId, DiningTableStatus status, string? currentOrderCode = null, DateTimeOffset? expectedRevision = null);
    Task TransferTableAsync(string sourceTableId, string targetTableId, string? currentOrderCode, string actorId, string? workSessionId = null);
    Task SwitchUncommittedCartTableAsync(string sourceTableId, DateTimeOffset sourceRevision, string targetTableId, DateTimeOffset targetRevision);
    Task<IReadOnlyList<DiningTableAuditEvent>> AuditEventsAsync(int limit = 100);
}
