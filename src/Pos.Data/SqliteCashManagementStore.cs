using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("cash_movements")]
internal sealed class CashMovementRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public int Type { get; set; }
    public decimal Amount { get; set; }
    public string Category { get; set; } = "";
    public string Reason { get; set; } = "";
    [Indexed] public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    [Indexed] public string WorkSessionId { get; set; } = "";
    [Indexed] public string CreatedDate { get; set; } = "";
    [Indexed] public string CreatedAt { get; set; } = "";
    [Indexed] public string? OrderCode { get; set; }
    [Indexed(Unique = true)] public string? ReversesMovementId { get; set; }
    [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = "";
    public string? ApprovedById { get; set; }
    public string? ApprovedByName { get; set; }
}

[Table("financial_corrections")]
internal sealed class FinancialCorrectionRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    [Indexed] public int Type { get; set; }
    public decimal Amount { get; set; }
    public int RefundMethod { get; set; }
    public string LinesJson { get; set; } = "[]";
    public string Reason { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    [Indexed] public string WorkSessionId { get; set; } = "";
    [Indexed] public string CreatedDate { get; set; } = "";
    [Indexed] public string CreatedAt { get; set; } = "";
    public string? ApprovedById { get; set; }
    public string? ApprovedByName { get; set; }
    [Indexed(Unique = true)] public string IdempotencyKey { get; set; } = "";
    public bool RequiresInvoiceCorrection { get; set; }
}

[Table("einvoice_correction_queue")]
internal sealed class EInvoiceCorrectionQueueRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    [Indexed] public string FinancialCorrectionId { get; set; } = "";
    public string Operation { get; set; } = "";
    public string Status { get; set; } = "PendingLegalProcessing";
    public string Reason { get; set; } = "";
    public string Kind { get; set; } = "";
    public string ProviderTrackingCode { get; set; } = "";
    public string ProviderReference { get; set; } = "";
    public string InvoiceNumber { get; set; } = "";
    public string SafeError { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string CreatedAt { get; set; } = "";
}

public sealed class SqliteCashLedgerStore(string databasePath) : ICashLedgerStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;
    private async Task ReadyAsync()
    {
        if (_ready) return;
        await EnsureSchemaAsync(_db);
        _ready = true;
    }

    internal static async Task EnsureSchemaAsync(SQLiteAsyncConnection db)
    {
        await db.CreateTableAsync<CashMovementRow>();
        foreach (var (column, definition) in new[] { ("ApprovedById", "TEXT NULL"), ("ApprovedByName", "TEXT NULL") })
        {
            try { await db.ExecuteAsync($"ALTER TABLE cash_movements ADD COLUMN {column} {definition}"); }
            catch (SQLiteException ex) when (ex.Message.Contains("duplicate column", StringComparison.OrdinalIgnoreCase)) { }
        }
    }

    public async Task<CashMovement> AddAsync(CashMovement movement, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var existing = await _db.Table<CashMovementRow>().Where(x => x.IdempotencyKey == movement.IdempotencyKey).FirstOrDefaultAsync();
        if (existing is not null) return FromRow(existing);
        await _db.InsertAsync(ToRow(movement));
        return movement;
    }

    public async Task<IReadOnlyList<CashMovement>> BySessionAsync(string workSessionId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<CashMovementRow>().Where(x => x.WorkSessionId == workSessionId).OrderByDescending(x => x.CreatedAt).ToListAsync();
        return rows.Select(FromRow).ToArray();
    }

    public async Task<IReadOnlyList<CashMovement>> SearchAsync(DateOnly? from = null, DateOnly? through = null, CashMovementType? type = null, string? workSessionId = null, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<CashMovementRow>().OrderByDescending(x => x.CreatedAt).Take(5000).ToListAsync();
        return rows.Where(x => from is null || string.CompareOrdinal(x.CreatedDate, from.Value.ToString("yyyy-MM-dd")) >= 0)
            .Where(x => through is null || string.CompareOrdinal(x.CreatedDate, through.Value.ToString("yyyy-MM-dd")) <= 0)
            .Where(x => type is null || x.Type == (int)type)
            .Where(x => string.IsNullOrWhiteSpace(workSessionId) || x.WorkSessionId == workSessionId)
            .Select(FromRow).ToArray();
    }

    public async Task<CashMovement?> FindAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<CashMovementRow>(id);
        return row is null ? null : FromRow(row);
    }

    internal static CashMovementRow ToRow(CashMovement x) => new()
    {
        Id = x.Id, Type = (int)x.Type, Amount = x.Amount, Category = x.Category, Reason = x.Reason,
        ActorId = x.ActorId, ActorName = x.ActorName, WorkSessionId = x.WorkSessionId,
        CreatedDate = DateOnly.FromDateTime(x.CreatedAt.LocalDateTime).ToString("yyyy-MM-dd"), CreatedAt = x.CreatedAt.ToString("O"),
        OrderCode = x.OrderCode, ReversesMovementId = x.ReversesMovementId, IdempotencyKey = x.IdempotencyKey,
        ApprovedById = x.ApprovedById, ApprovedByName = x.ApprovedByName
    };
    internal static CashMovement FromRow(CashMovementRow x) => new(x.Id, (CashMovementType)x.Type, x.Amount, x.Category,
        x.Reason, x.ActorId, x.ActorName, x.WorkSessionId, DateTimeOffset.Parse(x.CreatedAt), x.OrderCode, x.ReversesMovementId, x.IdempotencyKey,
        x.ApprovedById, x.ApprovedByName);

    internal static void RecordPayment(SQLiteConnection connection, Order order)
    {
        var cashLines = order.Payments.Count == 0
            ? order.Method == PaymentMethod.Cash ? [new PaymentLine("legacy", PaymentMethod.Cash, order.Total, order.Tendered, order.Change, PaymentLineStatus.Succeeded, PaymentConfirmationSource.Cash, order.PlacedAt, order.CashierId ?? "legacy")] : []
            : order.Payments.Where(x => x.Status == PaymentLineStatus.Succeeded && x.Method == PaymentMethod.Cash).ToArray();
        foreach (var line in cashLines)
        {
            InsertIgnore(connection, new CashMovement(Guid.NewGuid().ToString("N"), CashMovementType.CashSale, line.Tendered,
                "Bán hàng", $"Thu tiền mặt {order.Code}", order.CashierId ?? "system", order.CashierName,
                order.WorkSessionId ?? "", line.ConfirmedAt, order.Code, IdempotencyKey: $"cash-sale:{order.Code}:{line.Id}"));
            if (line.Change > 0)
                InsertIgnore(connection, new CashMovement(Guid.NewGuid().ToString("N"), CashMovementType.Change, line.Change,
                    "Tiền thừa", $"Trả tiền thừa {order.Code}", order.CashierId ?? "system", order.CashierName,
                    order.WorkSessionId ?? "", line.ConfirmedAt, order.Code, IdempotencyKey: $"cash-change:{order.Code}:{line.Id}"));
        }
    }

    internal static void InsertIgnore(SQLiteConnection connection, CashMovement movement)
    {
        if (connection.Table<CashMovementRow>().Any(x => x.IdempotencyKey == movement.IdempotencyKey)) return;
        connection.Insert(ToRow(movement));
    }
}

public sealed class SqliteFinancialCorrectionStore(string databasePath) : IFinancialCorrectionStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;
    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<OrderRow>();
        await _db.CreateTableAsync<FinancialCorrectionRow>();
        await SqliteCashLedgerStore.EnsureSchemaAsync(_db);
        await _db.CreateTableAsync<InventoryMovementRow>();
        await _db.CreateTableAsync<LoyaltyLedgerEntryRow>();
        await _db.CreateTableAsync<EInvoiceRequestRow>();
        await _db.CreateTableAsync<EInvoiceRecordRow>();
        await _db.CreateTableAsync<EInvoiceCorrectionQueueRow>();
        await _db.CreateTableAsync<DiscountAuditEventRow>();
        await _db.CreateTableAsync<CouponConsumptionRow>();
        await _db.CreateTableAsync<CouponReversalRow>();
        _ready = true;
    }

    public async Task<Order?> FindOrderAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<OrderRow>(orderCode);
        return row is null ? null : SqliteOrderStore.FromRow(row);
    }

    public async Task<IReadOnlyList<FinancialCorrection>> ByOrderAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<FinancialCorrectionRow>().Where(x => x.OrderCode == orderCode).OrderBy(x => x.CreatedAt).ToListAsync();
        return rows.Select(FromRow).ToArray();
    }

    public async Task<IReadOnlyList<FinancialCorrection>> SearchAsync(DateOnly? from = null, DateOnly? through = null, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<FinancialCorrectionRow>().OrderByDescending(x => x.CreatedAt).Take(5000).ToListAsync();
        return rows.Where(x => from is null || string.CompareOrdinal(x.CreatedDate, from.Value.ToString("yyyy-MM-dd")) >= 0)
            .Where(x => through is null || string.CompareOrdinal(x.CreatedDate, through.Value.ToString("yyyy-MM-dd")) <= 0)
            .Select(FromRow).ToArray();
    }

    public async Task<FinancialCorrection> ApplyAsync(FinancialCorrection correction, Order original, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var existing = connection.Table<FinancialCorrectionRow>().FirstOrDefault(x => x.IdempotencyKey == correction.IdempotencyKey);
            if (existing is not null) return;
            var corrected = correction with { RequiresInvoiceCorrection = HasIssuedInvoice(connection, original.Code) };
            connection.Insert(ToRow(corrected));
            if (corrected.RefundMethod == PaymentMethod.Cash)
                SqliteCashLedgerStore.InsertIgnore(connection, new CashMovement(Guid.NewGuid().ToString("N"), CashMovementType.CashRefund,
                    corrected.Amount, "Hoàn tiền", corrected.Reason, corrected.ActorId, corrected.ActorName, corrected.WorkSessionId,
                    corrected.CreatedAt, corrected.OrderCode, IdempotencyKey: $"cash-refund:{corrected.Id}"));
            ReverseInventory(connection, original, corrected);
            ReverseLoyalty(connection, original, corrected);
            if (connection.Table<FinancialCorrectionRow>().Where(x => x.OrderCode == original.Code).ToList().Sum(x => x.Amount) >= original.Total)
                ReverseCoupon(connection, corrected);
            connection.Insert(new DiscountAuditEventRow
            {
                Id = Guid.NewGuid().ToString("N"), Action = "FinancialCorrection", QuoteKey = corrected.IdempotencyKey,
                ActorId = corrected.ActorId, ActorRoleId = "", WorkSessionId = corrected.WorkSessionId,
                Timestamp = corrected.CreatedAt.ToString("O"), Reason = corrected.Reason, OrderCode = corrected.OrderCode,
                ApproverId = corrected.ApprovedById, BeforeAmount = original.Total, AfterAmount = original.Total - corrected.Amount,
                SafeReference = corrected.Id
            });
            foreach (var adjustment in original.Adjustments.Where(item => item.Amount > 0m))
            {
                var reversedAmount = corrected.Type is FinancialCorrectionType.FullRefund or FinancialCorrectionType.Void
                    ? adjustment.Amount
                    : decimal.Round(adjustment.Amount * corrected.Amount / original.Total, 0, MidpointRounding.AwayFromZero);
                if (reversedAmount <= 0m) continue;
                connection.Insert(new DiscountAuditEventRow
                {
                    Id = $"discount-correction:{corrected.Id}:{adjustment.Id}", Action = $"{adjustment.Source}Reverse",
                    QuoteKey = corrected.IdempotencyKey, ActorId = corrected.ActorId, ActorRoleId = "",
                    WorkSessionId = corrected.WorkSessionId, Timestamp = corrected.CreatedAt.ToString("O"),
                    Reason = corrected.Reason, OrderCode = corrected.OrderCode, ApproverId = corrected.ApprovedById,
                    Source = (int)adjustment.Source, RuleId = adjustment.RuleId, RuleVersion = adjustment.RuleVersion,
                    BeforeAmount = adjustment.Amount, AfterAmount = adjustment.Amount - reversedAmount,
                    SafeReference = adjustment.CouponCodeMasked ?? adjustment.Label
                });
            }
            if (corrected.RequiresInvoiceCorrection)
                connection.Insert(new EInvoiceCorrectionQueueRow
                {
                    Id = Guid.NewGuid().ToString("N"), OrderCode = original.Code, FinancialCorrectionId = corrected.Id,
                    Operation = corrected.Type == FinancialCorrectionType.Void ? "Cancel" : "AdjustOrReplace",
                    Reason = corrected.Reason, CreatedAt = corrected.CreatedAt.ToString("O"), UpdatedAt = corrected.CreatedAt.ToString("O")
                });
        });
        return (await _db.Table<FinancialCorrectionRow>().Where(x => x.IdempotencyKey == correction.IdempotencyKey).FirstAsync()) is { } saved ? FromRow(saved) : correction;
    }

    private static void ReverseInventory(SQLiteConnection connection, Order order, FinancialCorrection correction)
    {
        var selected = correction.Lines.ToDictionary(x => x.OrderLineIndex, x => x.Quantity);
        if (correction.Type is FinancialCorrectionType.FullRefund or FinancialCorrectionType.Void && selected.Count == 0)
            selected = order.Items.Select((x, i) => (i, x.Quantity)).ToDictionary(x => x.i, x => x.Quantity);
        var sales = connection.Table<InventoryMovementRow>().Where(x => x.ReferenceId == order.Code && x.Type == (int)InventoryMovementType.Sale).ToList();
        foreach (var sale in sales)
        {
            var lineIndex = ParseLineIndex(sale.IdempotencyKey);
            if (lineIndex is null || !selected.TryGetValue(lineIndex.Value, out var quantity) || order.Items[lineIndex.Value].Quantity <= 0) continue;
            var factor = quantity / (decimal)order.Items[lineIndex.Value].Quantity;
            var key = $"stock-correction:{correction.Id}:{sale.Id}";
            if (connection.Table<InventoryMovementRow>().Any(x => x.IdempotencyKey == key)) continue;
            connection.Insert(new InventoryMovementRow
            {
                Id = Guid.NewGuid().ToString("N"), IngredientId = sale.IngredientId, Type = (int)InventoryMovementType.Reversal,
                QuantityDelta = -sale.QuantityDelta * factor, UnitCost = sale.UnitCost, Reason = correction.Reason,
                ReferenceId = order.Code, ActorId = correction.ActorId, WorkSessionId = correction.WorkSessionId,
                IdempotencyKey = key, CreatedAt = correction.CreatedAt.ToString("O")
            });
        }
    }

    private static void ReverseLoyalty(SQLiteConnection connection, Order order, FinancialCorrection correction)
    {
        if (order.CustomerSnapshot is null || order.Total <= 0) return;
        var originals = connection.Table<LoyaltyLedgerEntryRow>().Where(x => x.OrderId == order.Code).ToList()
            .Where(x => (x.Type == (int)LoyaltyLedgerEntryType.Earn || x.Type == (int)LoyaltyLedgerEntryType.Reserve) && x.Points != 0)
            .ToList();
        var correctedTotal = connection.Table<FinancialCorrectionRow>().Where(x => x.OrderCode == order.Code).ToList().Sum(x => x.Amount);
        var full = correction.Type is FinancialCorrectionType.FullRefund or FinancialCorrectionType.Void || correctedTotal >= order.Total;
        var reversals = connection.Table<LoyaltyLedgerEntryRow>().Where(x => x.OrderId == order.Code && x.Type == (int)LoyaltyLedgerEntryType.Reverse).ToList();
        foreach (var original in originals)
        {
            var suffix = $":{original.Id}";
            var already = reversals.Where(x => x.IdempotencyKey.EndsWith(suffix, StringComparison.Ordinal)).Sum(x => x.Points);
            var cumulativeTarget = full ? -original.Points : -decimal.ToInt32(decimal.Round(original.Points * correctedTotal / order.Total, 0, MidpointRounding.AwayFromZero));
            var delta = cumulativeTarget - already;
            if (delta == 0) continue;
            connection.Insert(new LoyaltyLedgerEntryRow
            {
                Id = Guid.NewGuid().ToString("N"), CustomerId = order.CustomerSnapshot.Id, OrderId = order.Code,
                Type = (int)LoyaltyLedgerEntryType.Reverse, Points = delta, MonetaryValue = correction.Amount,
                IdempotencyKey = $"loyalty-correction:{correction.Id}:{original.Id}", ActorId = correction.ActorId,
                WorkSessionId = correction.WorkSessionId, Reason = correction.Reason, CreatedAt = correction.CreatedAt.ToString("O")
            });
        }
    }

    private static void ReverseCoupon(SQLiteConnection connection, FinancialCorrection correction)
    {
        foreach (var consumption in connection.Table<CouponConsumptionRow>().Where(x => x.OrderCode == correction.OrderCode).ToList())
        {
            if (connection.Table<CouponReversalRow>().Any(x => x.ConsumptionId == consumption.Id)) continue;
            connection.Insert(new CouponReversalRow
            {
                Id = Guid.NewGuid().ToString("N"), ConsumptionId = consumption.Id, OrderCode = correction.OrderCode,
                FinancialCorrectionId = correction.Id, Reason = correction.Reason, CreatedAt = correction.CreatedAt.ToString("O")
            });
        }
    }

    private static bool HasIssuedInvoice(SQLiteConnection connection, string orderCode)
    {
        var requestIds = connection.Table<EInvoiceRequestRow>().Where(x => x.OrderCode == orderCode).ToList().Select(x => x.Id).ToHashSet();
        return connection.Table<EInvoiceRecordRow>().ToList().Any(x => requestIds.Contains(x.RequestId));
    }
    private static int? ParseLineIndex(string key)
    {
        var marker = ":line:"; var index = key.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0) return null;
        var value = key[(index + marker.Length)..].Split(':')[0];
        return int.TryParse(value, out var parsed) ? parsed : null;
    }
    private static FinancialCorrectionRow ToRow(FinancialCorrection x) => new()
    {
        Id = x.Id, OrderCode = x.OrderCode, Type = (int)x.Type, Amount = x.Amount, RefundMethod = (int)x.RefundMethod,
        LinesJson = JsonSerializer.Serialize(x.Lines), Reason = x.Reason, ActorId = x.ActorId, ActorName = x.ActorName,
        WorkSessionId = x.WorkSessionId, CreatedDate = DateOnly.FromDateTime(x.CreatedAt.LocalDateTime).ToString("yyyy-MM-dd"),
        CreatedAt = x.CreatedAt.ToString("O"), ApprovedById = x.ApprovedById, ApprovedByName = x.ApprovedByName,
        IdempotencyKey = x.IdempotencyKey, RequiresInvoiceCorrection = x.RequiresInvoiceCorrection
    };
    private static FinancialCorrection FromRow(FinancialCorrectionRow x) => new(x.Id, x.OrderCode, (FinancialCorrectionType)x.Type,
        x.Amount, PaymentMethods.Normalize((PaymentMethod)x.RefundMethod), JsonSerializer.Deserialize<List<FinancialCorrectionLine>>(x.LinesJson) ?? [],
        x.Reason, x.ActorId, x.ActorName, x.WorkSessionId, DateTimeOffset.Parse(x.CreatedAt), x.ApprovedById, x.ApprovedByName,
        x.IdempotencyKey, x.RequiresInvoiceCorrection);
}
