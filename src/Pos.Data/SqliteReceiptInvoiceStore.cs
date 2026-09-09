using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("receipt_snapshots")]
internal sealed class ReceiptSnapshotRow
{
    [PrimaryKey] public string OrderCode { get; set; } = "";
    public string Json { get; set; } = "";
}

[Table("print_jobs")]
internal sealed class PrintJobRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    [Unique] public string IdempotencyKey { get; set; } = "";
    public int Reason { get; set; }
    public int State { get; set; }
    public int Attempts { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string? OriginalJobId { get; set; }
    public string SafeError { get; set; } = "";
    public int ReprintCount { get; set; }
}

[Table("einvoice_requests")]
internal sealed class EInvoiceRequestRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    [Unique] public string IdempotencyKey { get; set; } = "";
    public int State { get; set; }
    public string BuyerJson { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string SafeError { get; set; } = "";
    public string ProviderTrackingCode { get; set; } = "";
}

[Table("einvoice_records")]
internal sealed class EInvoiceRecordRow
{
    [PrimaryKey] public string RequestId { get; set; } = "";
    public string ProviderReference { get; set; } = "";
    public string InvoiceNumber { get; set; } = "";
    public string TemplateCode { get; set; } = "";
    public string Serial { get; set; } = "";
    public string IssuedAt { get; set; } = "";
    public string LookupUrl { get; set; } = "";
    public string LookupQrPayload { get; set; } = "";
    public string TaxAuthorityStatus { get; set; } = "";
    public string PdfUrl { get; set; } = "";
    public string XmlUrl { get; set; } = "";
}

[Table("einvoice_deliveries")]
internal sealed class EInvoiceDeliveryRow
{
    [PrimaryKey] public string RequestId { get; set; } = "";
    public int Channel { get; set; }
    public string MaskedDestination { get; set; } = "";
    public int State { get; set; }
    public int Attempts { get; set; }
    public string UpdatedAt { get; set; } = "";
    public string SafeError { get; set; } = "";
}

[Table("pos_audit")]
internal sealed class PosAuditRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string OrderCode { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string WorkSessionId { get; set; } = "";
    public string Action { get; set; } = "";
    public string Reason { get; set; } = "";
    public string Timestamp { get; set; } = "";
    public string Reference { get; set; } = "";
    public string SafeResult { get; set; } = "";
}

public sealed class SqliteReceiptInvoiceStore : IReceiptCompletionStore
{
    private readonly SQLiteAsyncConnection _db;
    private bool _ready;

    public SqliteReceiptInvoiceStore(string databasePath) => _db = SqliteSettingsStore.CreateConnection(databasePath);

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<ReceiptSnapshotRow>();
        await _db.CreateTableAsync<PrintJobRow>();
        await _db.CreateTableAsync<EInvoiceRequestRow>();
        await _db.CreateTableAsync<EInvoiceRecordRow>();
        await _db.CreateTableAsync<EInvoiceDeliveryRow>();
        await _db.CreateTableAsync<PosAuditRow>();
        _ready = true;
    }

    public async Task<ReceiptSnapshot?> GetSnapshotAsync(string orderCode)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<ReceiptSnapshotRow>(orderCode);
        return row is null ? null : JsonSerializer.Deserialize<ReceiptSnapshot>(row.Json);
    }

    public async Task SaveSnapshotAsync(ReceiptSnapshot snapshot)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(new ReceiptSnapshotRow { OrderCode = snapshot.OrderCode, Json = JsonSerializer.Serialize(snapshot) });
    }

    public async Task<PrintJob> GetOrCreatePrintJobAsync(string orderCode, string idempotencyKey, PrintJobReason reason, string? originalJobId = null)
    {
        await ReadyAsync();
        var existing = await _db.Table<PrintJobRow>().Where(x => x.IdempotencyKey == idempotencyKey).FirstOrDefaultAsync();
        if (existing is not null) return FromRow(existing);
        var now = DateTimeOffset.Now;
        var job = new PrintJob("print-" + Guid.NewGuid().ToString("N"), orderCode, idempotencyKey, reason, PrintJobState.Queued, 0, now, now, originalJobId, ReprintCount: reason == PrintJobReason.Reprint ? await ReprintCountAsync(orderCode) + 1 : 0);
        await _db.InsertAsync(ToRow(job));
        return job;
    }

    public async Task<PrintJob?> LatestPrintJobAsync(string orderCode)
    {
        await ReadyAsync();
        var row = await _db.Table<PrintJobRow>().Where(x => x.OrderCode == orderCode).OrderByDescending(x => x.UpdatedAt).FirstOrDefaultAsync();
        return row is null ? null : FromRow(row);
    }

    public async Task<PrintJob> UpdatePrintJobAsync(PrintJob job)
    {
        await ReadyAsync();
        var updated = job with { UpdatedAt = DateTimeOffset.Now };
        await _db.InsertOrReplaceAsync(ToRow(updated));
        return updated;
    }

    public async Task<int> ReprintCountAsync(string orderCode)
    {
        await ReadyAsync();
        return await _db.Table<PrintJobRow>().Where(x => x.OrderCode == orderCode && x.Reason == (int)PrintJobReason.Reprint).CountAsync();
    }

    public async Task<EInvoiceRequest?> GetInvoiceRequestAsync(string idempotencyKey)
    {
        await ReadyAsync();
        var row = await _db.Table<EInvoiceRequestRow>().Where(x => x.IdempotencyKey == idempotencyKey).FirstOrDefaultAsync();
        return row is null ? null : FromRow(row);
    }

    public async Task<EInvoiceRequest> GetOrCreateInvoiceRequestAsync(string orderCode, string idempotencyKey, BuyerInfo buyer)
    {
        await ReadyAsync();
        var existing = await GetInvoiceRequestAsync(idempotencyKey);
        if (existing is not null) return existing;
        var now = DateTimeOffset.Now;
        var request = new EInvoiceRequest("invreq-" + Guid.NewGuid().ToString("N"), orderCode, idempotencyKey, EInvoiceState.Queued, buyer, now, now);
        await _db.InsertAsync(ToRow(request));
        return request;
    }

    public async Task<EInvoiceRequest> UpdateInvoiceRequestAsync(EInvoiceRequest request)
    {
        await ReadyAsync();
        var updated = request with { UpdatedAt = DateTimeOffset.Now };
        await _db.InsertOrReplaceAsync(ToRow(updated));
        return updated;
    }

    public async Task<EInvoiceRecord?> GetInvoiceRecordAsync(string requestId)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<EInvoiceRecordRow>(requestId);
        return row is null ? null : FromRow(row);
    }

    public async Task SaveInvoiceRecordAsync(EInvoiceRecord record)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(ToRow(record));
    }

    public async Task<EInvoiceDelivery?> GetDeliveryAsync(string requestId)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<EInvoiceDeliveryRow>(requestId);
        return row is null ? null : FromRow(row);
    }

    public async Task SaveDeliveryAsync(EInvoiceDelivery delivery)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(ToRow(delivery));
    }

    public async Task AddAuditAsync(PosAuditEntry entry)
    {
        await ReadyAsync();
        await _db.InsertAsync(new PosAuditRow { Id = entry.Id, OrderCode = entry.OrderCode, ActorId = entry.ActorId, WorkSessionId = entry.WorkSessionId, Action = entry.Action, Reason = entry.Reason, Timestamp = entry.Timestamp.ToString("O"), Reference = entry.Reference, SafeResult = entry.SafeResult });
    }

    private static PrintJob FromRow(PrintJobRow r) => new(r.Id, r.OrderCode, r.IdempotencyKey, (PrintJobReason)r.Reason, (PrintJobState)r.State, r.Attempts, DateTimeOffset.Parse(r.CreatedAt), DateTimeOffset.Parse(r.UpdatedAt), r.OriginalJobId, r.SafeError, r.ReprintCount);
    private static PrintJobRow ToRow(PrintJob j) => new() { Id = j.Id, OrderCode = j.OrderCode, IdempotencyKey = j.IdempotencyKey, Reason = (int)j.Reason, State = (int)j.State, Attempts = j.Attempts, CreatedAt = j.CreatedAt.ToString("O"), UpdatedAt = j.UpdatedAt.ToString("O"), OriginalJobId = j.OriginalJobId, SafeError = j.SafeError, ReprintCount = j.ReprintCount };
    private static EInvoiceRequest FromRow(EInvoiceRequestRow r) => new(r.Id, r.OrderCode, r.IdempotencyKey, (EInvoiceState)r.State, JsonSerializer.Deserialize<BuyerInfo>(r.BuyerJson) ?? new(), DateTimeOffset.Parse(r.CreatedAt), DateTimeOffset.Parse(r.UpdatedAt), r.SafeError, r.ProviderTrackingCode);
    private static EInvoiceRequestRow ToRow(EInvoiceRequest r) => new() { Id = r.Id, OrderCode = r.OrderCode, IdempotencyKey = r.IdempotencyKey, State = (int)r.State, BuyerJson = JsonSerializer.Serialize(r.Buyer), CreatedAt = r.CreatedAt.ToString("O"), UpdatedAt = r.UpdatedAt.ToString("O"), SafeError = r.SafeError, ProviderTrackingCode = r.ProviderTrackingCode };
    private static EInvoiceRecord FromRow(EInvoiceRecordRow r) => new(r.RequestId, r.ProviderReference, r.InvoiceNumber, r.TemplateCode, r.Serial, DateTimeOffset.Parse(r.IssuedAt), r.LookupUrl, r.LookupQrPayload, r.TaxAuthorityStatus, r.PdfUrl, r.XmlUrl);
    private static EInvoiceRecordRow ToRow(EInvoiceRecord r) => new() { RequestId = r.RequestId, ProviderReference = r.ProviderReference, InvoiceNumber = r.InvoiceNumber, TemplateCode = r.TemplateCode, Serial = r.Serial, IssuedAt = r.IssuedAt.ToString("O"), LookupUrl = r.LookupUrl, LookupQrPayload = r.LookupQrPayload, TaxAuthorityStatus = r.TaxAuthorityStatus, PdfUrl = r.PdfUrl, XmlUrl = r.XmlUrl };
    private static EInvoiceDelivery FromRow(EInvoiceDeliveryRow r) => new(r.RequestId, (EInvoiceDeliveryChannel)r.Channel, r.MaskedDestination, (EInvoiceDeliveryState)r.State, r.Attempts, DateTimeOffset.Parse(r.UpdatedAt), r.SafeError);
    private static EInvoiceDeliveryRow ToRow(EInvoiceDelivery d) => new() { RequestId = d.RequestId, Channel = (int)d.Channel, MaskedDestination = d.MaskedDestination, State = (int)d.State, Attempts = d.Attempts, UpdatedAt = d.UpdatedAt.ToString("O"), SafeError = d.SafeError };
}
