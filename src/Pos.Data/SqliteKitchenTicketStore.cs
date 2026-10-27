using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("kitchen_stations")]
internal sealed class KitchenStationRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string Name { get; set; } = "";
    public string CategoryNamesJson { get; set; } = "[]";
    public bool IsDefault { get; set; }
    public bool IsArchived { get; set; }
}

[Table("kitchen_tickets")]
internal sealed class KitchenTicketRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    public string? TableName { get; set; }
    [Indexed] public string StationId { get; set; } = "";
    public string StationName { get; set; } = "";
    [Indexed] public int Kind { get; set; }
    public string LinesJson { get; set; } = "[]";
    [Indexed] public string SentAt { get; set; } = "";
    [Indexed] public string ActorId { get; set; } = "";
    [Indexed] public string? WorkSessionId { get; set; }
    public int PrintAttemptCount { get; set; }
    public int PrintState { get; set; }
    public string SafeError { get; set; } = "";
    /// <summary>Additive (2026-10-26): "takeaway" | "dinein" | "delivery"; NULL for legacy rows.</summary>
    public string? ServiceMode { get; set; }
}

[Table("kitchen_line_progress")]
internal sealed class KitchenLineProgressRow
{
    [PrimaryKey, AutoIncrement] public int Id { get; set; }
    [Indexed] public string TicketId { get; set; } = "";
    public string LineId { get; set; } = "";
    public int Status { get; set; }
    public string ActorId { get; set; } = "";
    public string? WorkSessionId { get; set; }
    public string OccurredAt { get; set; } = "";
}

public sealed class SqliteKitchenTicketStore(string databasePath) : IKitchenTicketStore
{
    private readonly SQLiteAsyncConnection _db = CreateConnection(databasePath);
    private bool _ready;

    private static SQLiteAsyncConnection CreateConnection(string path) => new(path, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<KitchenStationRow>();
        await _db.CreateTableAsync<KitchenTicketRow>();
        await _db.CreateTableAsync<KitchenBillBaselineRow>();
        await _db.CreateTableAsync<KitchenLineProgressRow>();
        if (await _db.Table<KitchenStationRow>().Where(row => !row.IsArchived).CountAsync() == 0)
        {
            await _db.InsertAsync(ToRow(new KitchenStation("station-default", "Quầy mặc định", [], true)));
        }
        _ready = true;
    }

    public async Task<IReadOnlyList<KitchenStation>> StationsAsync(bool includeArchived = false)
    {
        await ReadyAsync();
        var query = _db.Table<KitchenStationRow>();
        if (!includeArchived) query = query.Where(row => !row.IsArchived);
        var rows = await query.OrderBy(row => row.Name).ToListAsync();
        return rows.Select(ToStation).ToList();
    }

    public async Task SaveStationAsync(KitchenStation station)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(ToRow(station));
    }

    public async Task ArchiveStationAsync(string stationId)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<KitchenStationRow>(stationId) ?? throw new InvalidOperationException("Không tìm thấy quầy nhận món.");
        row.IsArchived = true;
        row.IsDefault = false;
        await _db.UpdateAsync(row);
    }

    public Task SaveTicketAsync(KitchenTicket ticket) => SaveTicketsAsync([ticket]);

    public async Task SaveTicketsAsync(IReadOnlyList<KitchenTicket> tickets)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            foreach (var ticket in tickets)
            {
                if (ticket.Lines.Count == 0 || ticket.Lines.Any(line => line.Quantity <= 0)
                    || string.IsNullOrWhiteSpace(ticket.ActorId))
                    throw new InvalidOperationException("Ticket cần món, số lượng dương và người gửi.");
                var row = ToRow(ticket);
                var existing = connection.Find<KitchenTicketRow>(ticket.Id);
                if (existing is not null)
                {
                    if (JsonSerializer.Serialize(existing) != JsonSerializer.Serialize(row))
                        throw new InvalidOperationException("Không được ghi đè lịch sử phiếu; hãy tạo phiếu bổ sung/hủy/in lại.");
                    continue;
                }
                connection.Insert(row);
            }
        });
    }

    public async Task SetLineProgressAsync(string ticketId, string lineId, PreparationLineStatus status, string actorId, string? workSessionId = null)
    {
        if (string.IsNullOrWhiteSpace(actorId)) throw new InvalidOperationException("Thiếu người thực hiện.");
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var ticket = connection.Find<KitchenTicketRow>(ticketId) ?? throw new InvalidOperationException("Không tìm thấy phiếu.");
            if ((KitchenTicketKind)ticket.Kind is KitchenTicketKind.Cancel or KitchenTicketKind.Reprint or KitchenTicketKind.Routing)
                throw new InvalidOperationException("Phiếu hủy/in lại không tạo lượt chế biến mới.");
            var line = ToTicket(ticket).Lines.SingleOrDefault(value => value.Id == lineId)
                ?? throw new InvalidOperationException("Không tìm thấy dòng món.");
            var latest = connection.Table<KitchenLineProgressRow>().Where(row => row.TicketId == ticketId && row.LineId == lineId)
                .OrderByDescending(row => row.Id).FirstOrDefault();
            var current = latest is null ? line.Status : (PreparationLineStatus)latest.Status;
            if (current == status) return;
            if (!((current == PreparationLineStatus.Sent && status == PreparationLineStatus.InProgress)
                || (current == PreparationLineStatus.InProgress && status == PreparationLineStatus.Ready)
                || (current == PreparationLineStatus.Ready && status == PreparationLineStatus.Served)))
                throw new InvalidOperationException("Trạng thái chế biến không hợp lệ hoặc đã thay đổi; hãy tải lại.");
            connection.Insert(new KitchenLineProgressRow { TicketId = ticketId, LineId = lineId, Status = (int)status,
                ActorId = actorId, WorkSessionId = workSessionId, OccurredAt = DateTimeOffset.Now.ToString("O") });
        });
    }

    public async Task<IReadOnlyList<KitchenLineProgress>> ProgressAsync(string ticketId)
    {
        await ReadyAsync();
        var rows = await _db.Table<KitchenLineProgressRow>().Where(row => row.TicketId == ticketId).OrderBy(row => row.Id).ToListAsync();
        return rows.Select(row => new KitchenLineProgress(row.TicketId, row.LineId, (PreparationLineStatus)row.Status,
            row.ActorId, row.WorkSessionId, DateTimeOffset.Parse(row.OccurredAt))).ToArray();
    }

    public async Task<IReadOnlyList<KitchenTicket>> TicketsByOrderAsync(string orderCode)
    {
        await ReadyAsync();
        IReadOnlyList<KitchenTicket> result = [];
        await _db.RunInTransactionAsync(connection => result = KitchenBillRouting.Effective(connection, orderCode.Trim()));
        return result;
    }

    public async Task<IReadOnlyList<KitchenTicket>> RecentTicketsAsync(int limit = 100)
    {
        await ReadyAsync();
        var take = Math.Clamp(limit, 1, 500);
        var rows = await _db.Table<KitchenTicketRow>().OrderByDescending(row => row.SentAt).Take(take).ToListAsync();
        return rows.Select(ToTicket).ToList();
    }

    private static KitchenStation ToStation(KitchenStationRow row) => new(
        row.Id,
        row.Name,
        Deserialize<List<string>>(row.CategoryNamesJson) ?? [],
        row.IsDefault,
        row.IsArchived);

    internal static KitchenTicket ToTicket(KitchenTicketRow row) => new(
        row.Id,
        row.OrderCode,
        row.TableName,
        row.StationId,
        row.StationName,
        (KitchenTicketKind)row.Kind,
        Deserialize<List<KitchenTicketLine>>(row.LinesJson) ?? [],
        DateTimeOffset.Parse(row.SentAt),
        row.ActorId,
        row.WorkSessionId,
        row.PrintAttemptCount,
        (PrintJobState)row.PrintState,
        row.SafeError,
        row.ServiceMode is "takeaway" or "dinein" or "delivery" ? row.ServiceMode : null);

    private static KitchenStationRow ToRow(KitchenStation station) => new()
    {
        Id = station.Id,
        Name = KitchenStation.NormalizeName(station.Name),
        CategoryNamesJson = JsonSerializer.Serialize(KitchenStation.NormalizeCategories(station.CategoryNames)),
        IsDefault = station.IsDefault,
        IsArchived = station.IsArchived,
    };

    internal static KitchenTicketRow ToRow(KitchenTicket ticket) => new()
    {
        Id = ticket.Id,
        OrderCode = ticket.OrderCode.Trim(),
        TableName = string.IsNullOrWhiteSpace(ticket.TableName) ? null : ticket.TableName.Trim(),
        StationId = ticket.StationId,
        StationName = ticket.StationName,
        Kind = (int)ticket.Kind,
        LinesJson = JsonSerializer.Serialize(ticket.Lines),
        SentAt = ticket.SentAt.ToString("O"),
        ActorId = ticket.ActorId,
        WorkSessionId = ticket.WorkSessionId,
        PrintAttemptCount = ticket.PrintAttemptCount,
        PrintState = (int)ticket.PrintState,
        SafeError = ticket.SafeError,
        ServiceMode = ticket.ServiceMode,
    };

    private static T? Deserialize<T>(string json)
    {
        try { return JsonSerializer.Deserialize<T>(json); }
        catch (JsonException) { return default; }
    }
}
