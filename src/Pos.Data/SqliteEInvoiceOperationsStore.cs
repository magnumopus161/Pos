using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

public sealed class SqliteEInvoiceOperationsStore(string databasePath) : IEInvoiceOperationsStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<OrderRow>();
        await _db.CreateTableAsync<ReceiptSnapshotRow>();
        await _db.CreateTableAsync<EInvoiceRequestRow>();
        await _db.CreateTableAsync<EInvoiceRecordRow>();
        await _db.CreateTableAsync<FinancialCorrectionRow>();
        await _db.CreateTableAsync<EInvoiceCorrectionQueueRow>();
        await _db.CreateTableAsync<PosAuditRow>();
        _ready = true;
    }

    public async Task<IReadOnlyList<EInvoiceReconciliationItem>> ReconciliationAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var allOrders = await _db.Table<OrderRow>().Where(row => row.Status == (int)OrderStatus.Paid).OrderByDescending(row => row.PlacedAt).ToListAsync();
        var fromKey = from.ToString("yyyy-MM-dd");
        var throughKey = through.ToString("yyyy-MM-dd");
        var orderRows = allOrders.Where(row => string.CompareOrdinal(row.PlacedDate, fromKey) >= 0 && string.CompareOrdinal(row.PlacedDate, throughKey) <= 0).ToArray();
        var requests = await _db.Table<EInvoiceRequestRow>().ToListAsync();
        var records = await _db.Table<EInvoiceRecordRow>().ToListAsync();
        var corrections = await _db.Table<EInvoiceCorrectionQueueRow>().ToListAsync();
        var audits = await _db.Table<PosAuditRow>().Where(value => value.Action == "InvoiceDeclined").ToListAsync();
        return orderRows.Select(order =>
        {
            var request = requests.Where(value => value.OrderCode == order.Code).OrderByDescending(value => value.UpdatedAt).FirstOrDefault();
            var record = request is null ? null : records.FirstOrDefault(value => value.RequestId == request.Id);
            var openCorrections = corrections.Count(value => value.OrderCode == order.Code && value.Status != nameof(EInvoiceCorrectionState.Completed));
            return new EInvoiceReconciliationItem(order.Code, order.Total, DateTimeOffset.Parse(order.PlacedAt),
                request is null ? null : (EInvoiceState)request.State, request?.ProviderTrackingCode ?? "", record?.InvoiceNumber ?? "",
                request?.SafeError ?? "", openCorrections, audits.Any(value => value.OrderCode == order.Code));
        }).ToArray();
    }

    public async Task<Order?> FindOrderAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<OrderRow>(orderCode);
        return row is null ? null : SqliteOrderStore.FromRow(row);
    }

    public async Task<ReceiptSnapshot?> FindSnapshotAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<ReceiptSnapshotRow>(orderCode);
        return row is null ? null : JsonSerializer.Deserialize<ReceiptSnapshot>(row.Json);
    }

    public async Task<EInvoiceRecord?> FindIssuedInvoiceAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var request = await _db.Table<EInvoiceRequestRow>().Where(value => value.OrderCode == orderCode && value.State == (int)EInvoiceState.Issued).OrderByDescending(value => value.UpdatedAt).FirstOrDefaultAsync();
        if (request is null) return null;
        var record = await _db.FindAsync<EInvoiceRecordRow>(request.Id);
        return record is null ? null : new EInvoiceRecord(record.RequestId, record.ProviderReference, record.InvoiceNumber,
            record.TemplateCode, record.Serial, DateTimeOffset.Parse(record.IssuedAt), record.LookupUrl, record.LookupQrPayload, record.TaxAuthorityStatus, record.PdfUrl, record.XmlUrl);
    }

    public async Task<IReadOnlyList<EInvoiceCorrectionWork>> CorrectionsAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<EInvoiceCorrectionQueueRow>().OrderByDescending(value => value.CreatedAt).ToListAsync();
        var financial = await _db.Table<FinancialCorrectionRow>().ToListAsync();
        var requests = await _db.Table<EInvoiceRequestRow>().ToListAsync();
        return rows.Select(row => Map(row, financial.FirstOrDefault(value => value.Id == row.FinancialCorrectionId), requests.FirstOrDefault(value => value.OrderCode == row.OrderCode))).ToArray();
    }

    public async Task<EInvoiceCorrectionWork?> FindCorrectionAsync(string id, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<EInvoiceCorrectionQueueRow>(id);
        if (row is null) return null;
        var financial = await _db.FindAsync<FinancialCorrectionRow>(row.FinancialCorrectionId);
        var request = await _db.Table<EInvoiceRequestRow>().Where(value => value.OrderCode == row.OrderCode).OrderByDescending(value => value.UpdatedAt).FirstOrDefaultAsync();
        return Map(row, financial, request);
    }

    public async Task<EInvoiceCorrectionWork> SaveCorrectionAsync(EInvoiceCorrectionWork work, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var existing = await _db.FindAsync<EInvoiceCorrectionQueueRow>(work.Id) ?? throw new InvalidOperationException("Yêu cầu xử lý hóa đơn không còn tồn tại.");
        existing.Kind = work.Kind?.ToString() ?? "";
        existing.Status = work.State.ToString();
        existing.ProviderTrackingCode = work.ProviderTrackingCode;
        existing.ProviderReference = work.ProviderReference;
        existing.InvoiceNumber = work.InvoiceNumber;
        existing.SafeError = work.SafeError;
        existing.UpdatedAt = work.UpdatedAt.ToString("O");
        await _db.UpdateAsync(existing);
        return work;
    }

    public async Task AddAuditAsync(PosAuditEntry entry, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(new PosAuditRow
        {
            Id = entry.Id, OrderCode = entry.OrderCode, ActorId = entry.ActorId, WorkSessionId = entry.WorkSessionId,
            Action = entry.Action, Reason = entry.Reason, Timestamp = entry.Timestamp.ToString("O"), Reference = entry.Reference, SafeResult = entry.SafeResult
        });
    }

    private static EInvoiceCorrectionWork Map(EInvoiceCorrectionQueueRow row, FinancialCorrectionRow? financial, EInvoiceRequestRow? request)
    {
        var buyer = request is null ? new BuyerInfo() : JsonSerializer.Deserialize<BuyerInfo>(request.BuyerJson) ?? new BuyerInfo();
        var kind = Enum.TryParse<EInvoiceCorrectionKind>(row.Kind, out var parsedKind) ? parsedKind : (EInvoiceCorrectionKind?)null;
        var state = Enum.TryParse<EInvoiceCorrectionState>(row.Status, out var parsedState) ? parsedState : EInvoiceCorrectionState.PendingChoice;
        var created = DateTimeOffset.TryParse(row.CreatedAt, out var createdAt) ? createdAt : DateTimeOffset.MinValue;
        var updated = DateTimeOffset.TryParse(row.UpdatedAt, out var updatedAt) ? updatedAt : created;
        return new(row.Id, row.OrderCode, row.FinancialCorrectionId, financial?.Amount ?? 0m, row.Reason, buyer, kind, state,
            row.ProviderTrackingCode, row.ProviderReference, row.InvoiceNumber, row.SafeError, created, updated);
    }
}
