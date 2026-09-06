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

    public async Task SaveTicketAsync(KitchenTicket ticket)
    {
        await ReadyAsync();
        if (ticket.Lines.Count == 0) throw new InvalidOperationException("Ticket không có món.");
        await _db.InsertOrReplaceAsync(ToRow(ticket));
    }

    public async Task<IReadOnlyList<KitchenTicket>> TicketsByOrderAsync(string orderCode)
    {
        await ReadyAsync();
        var normalized = orderCode.Trim();
        var rows = await _db.Table<KitchenTicketRow>().Where(row => row.OrderCode == normalized).OrderByDescending(row => row.SentAt).ToListAsync();
        return rows.Select(ToTicket).ToList();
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

    private static KitchenTicket ToTicket(KitchenTicketRow row) => new(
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
        row.SafeError);

    private static KitchenStationRow ToRow(KitchenStation station) => new()
    {
        Id = station.Id,
        Name = KitchenStation.NormalizeName(station.Name),
        CategoryNamesJson = JsonSerializer.Serialize(KitchenStation.NormalizeCategories(station.CategoryNames)),
        IsDefault = station.IsDefault,
        IsArchived = station.IsArchived,
    };

    private static KitchenTicketRow ToRow(KitchenTicket ticket) => new()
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
    };

    private static T? Deserialize<T>(string json)
    {
        try { return JsonSerializer.Deserialize<T>(json); }
        catch (JsonException) { return default; }
    }
}
