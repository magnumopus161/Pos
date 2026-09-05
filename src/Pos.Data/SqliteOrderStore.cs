using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

/// <summary>Một dòng trong bảng orders. Chỉ tồn tại ở tầng này — Pos.Core không biết SQLite.</summary>
[Table("orders")]
internal sealed class OrderRow
{
    [PrimaryKey] public string Code { get; set; } = "";

    /// <summary>ISO-8601 kèm offset. Chuỗi sắp xếp được, và không mất múi giờ như DateTime.</summary>
    [Indexed] public string PlacedAt { get; set; } = "";

    /// <summary>Khoá lọc theo ngày, tách riêng để không phải so chuỗi ngày trong SQL.</summary>
    [Indexed] public string PlacedDate { get; set; } = "";

    public string ItemsJson { get; set; } = "[]";

    public decimal Subtotal { get; set; }
    public decimal VatRate { get; set; } = Vat.DefaultRate;
    public decimal Tax { get; set; }
    public decimal Total { get; set; }

    public int Method { get; set; }
    public decimal Tendered { get; set; }
    public decimal Change { get; set; }
    public int Status { get; set; }

    public string Customer { get; set; } = "";
    public string Note { get; set; } = "";
    [Indexed] public string? CashierId { get; set; }
    public string CashierName { get; set; } = "";
    [Indexed] public string? WorkSessionId { get; set; }
    public string? RoleId { get; set; }
    public string RoleName { get; set; } = "";
}

public sealed class SqliteOrderStore : IOrderStore
{
    private readonly SQLiteAsyncConnection _db;
    private readonly SemaphoreSlim _codeLock = new(1, 1);

    public SqliteOrderStore(string databasePath)
    {
        _db = new SQLiteAsyncConnection(databasePath,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
    }

    private bool _ready;

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<OrderRow>();
        _ready = true;
    }

    /// <summary>
    /// Mã đơn theo ngày: ORD-260829-001. Đếm lại từ 1 mỗi ngày nên nhân viên
    /// đọc được số đơn trong ca mà không cần tra bảng.
    /// </summary>
    public async Task<string> NextCodeAsync()
    {
        await ReadyAsync();
        await _codeLock.WaitAsync();
        try
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            var key = today.ToString("yyMMdd");
            var count = await CountByDateAsync(today);
            return $"ORD-{key}-{count + 1:D3}";
        }
        finally
        {
            _codeLock.Release();
        }
    }

    public async Task SaveAsync(Order order)
    {
        await ReadyAsync();
        await _db.InsertAsync(ToRow(order));
    }

    public async Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date)
    {
        await ReadyAsync();
        var key = date.ToString("yyyy-MM-dd");
        var rows = await _db.Table<OrderRow>()
                            .Where(r => r.PlacedDate == key)
                            .OrderByDescending(r => r.PlacedAt)
                            .ToListAsync();
        return [.. rows.Select(FromRow)];
    }

    public async Task<int> CountByDateAsync(DateOnly date)
    {
        await ReadyAsync();
        var key = date.ToString("yyyy-MM-dd");
        return await _db.Table<OrderRow>().Where(r => r.PlacedDate == key).CountAsync();
    }

    private static OrderRow ToRow(Order o) => new()
    {
        Code = o.Code,
        PlacedAt = o.PlacedAt.ToString("O"),
        PlacedDate = o.PlacedAt.ToString("yyyy-MM-dd"),
        ItemsJson = JsonSerializer.Serialize(o.Items),
        Subtotal = o.Subtotal,
        VatRate = o.VatRate,
        Tax = o.Tax,
        Total = o.Total,
        Method = (int)o.Method,
        Tendered = o.Tendered,
        Change = o.Change,
        Status = (int)o.Status,
        Customer = o.Customer,
        Note = o.Note,
        CashierId = o.CashierId,
        CashierName = o.CashierName,
        WorkSessionId = o.WorkSessionId,
        RoleId = o.RoleId,
        RoleName = o.RoleName,
    };

    private static Order FromRow(OrderRow r) => new(
        r.Code,
        DateTimeOffset.Parse(r.PlacedAt),
        JsonSerializer.Deserialize<List<OrderItem>>(r.ItemsJson) ?? [],
        r.Subtotal, StoredVatRate(r), r.Tax, r.Total,
        (PaymentMethod)r.Method, r.Tendered, r.Change,
        (OrderStatus)r.Status, r.Customer, r.Note,
        r.CashierId, r.CashierName, r.WorkSessionId, r.RoleId, r.RoleName);

    private static decimal StoredVatRate(OrderRow row) =>
        row.VatRate == 0m && row.Tax > 0m && row.Subtotal > 0m
            ? row.Tax / row.Subtotal
            : row.VatRate;
}
