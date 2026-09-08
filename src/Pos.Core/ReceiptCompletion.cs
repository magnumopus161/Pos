namespace Pos.Core;

public enum PrintJobState { Queued, Sending, Printed, Failed, Unknown }
public enum PrintJobReason { AutoPrint, Reprint, Test }
public enum PrinterAdapterType { FilePreview, WindowsRaw, Tcp9100, UsbCom }
public enum EInvoiceMode { Disabled, Optional, Mandatory }
public enum EInvoiceState { NotRequested, Queued, Submitting, Issued, Failed, Unknown }
public enum EInvoiceDeliveryState { NotRequested, Pending, Delivered, Failed }
public enum EInvoiceDeliveryChannel { None, Email, Sms }
public enum EInvoiceSigningMode { NotRequired, ProviderManaged }

public sealed record SellerSnapshot(
    string DisplayName,
    string Address = "",
    string TaxCode = "",
    string Phone = "",
    string Branch = "")
{
    public static SellerSnapshot Default => new("Beans & Bills");
}

public sealed record ReceiptFooterSettings(string ThankYouText = "Cảm ơn quý khách!", string ContactLabel = "", string ContactQrPayload = "");

public sealed record PrinterProfile(
    PrinterAdapterType AdapterType = PrinterAdapterType.FilePreview,
    string DeviceName = "File preview",
    string Host = "",
    int Port = 9100,
    int PaperWidth = Receipt.Width58,
    int CodePage = 1258,
    int Copies = 1,
    bool FeedAndCut = true,
    bool AutoPrint = true,
    int TimeoutSeconds = 5,
    bool OpenCashDrawer = false);

public sealed record EInvoiceConfiguration(
    EInvoiceMode Mode = EInvoiceMode.Disabled,
    string Provider = "Sandbox",
    string SellerTaxCode = "",
    string SecretReference = "",
    EInvoiceSigningMode SigningMode = EInvoiceSigningMode.NotRequired,
    string TemplateCode = "",
    string Serial = "",
    EInvoiceDeliveryChannel DefaultDeliveryChannel = EInvoiceDeliveryChannel.None,
    bool SandboxHealthy = false);

public sealed record ReceiptInvoiceSettings(
    SellerSnapshot Seller,
    ReceiptFooterSettings Footer,
    PrinterProfile Printer,
    EInvoiceConfiguration Invoice)
{
    public static ReceiptInvoiceSettings Default => new(SellerSnapshot.Default, new(), new(), new());
}

public sealed record ReceiptPaymentLine(string Label, decimal Amount, decimal Tendered = 0m, decimal Change = 0m, string SafeReference = "");

public sealed record ReceiptSnapshot(
    string OrderCode,
    DateTimeOffset PaidAt,
    SellerSnapshot Seller,
    string CashierName,
    string WorkSessionId,
    IReadOnlyList<OrderItem> Items,
    decimal Subtotal,
    decimal VatRate,
    decimal Tax,
    decimal Total,
    IReadOnlyList<PriceAdjustment> Adjustments,
    decimal DiscountTotal,
    IReadOnlyList<ReceiptPaymentLine> Payments,
    ReceiptFooterSettings Footer,
    int PaperWidth,
    string Customer = "",
    string Note = "",
    string ContactQrPayload = "",
    decimal BasePriceSubtotal = 0m,
    IReadOnlyList<AppliedServiceChargeSnapshot>? ServiceCharges = null,
    SalesChannel SalesChannel = SalesChannel.Takeaway)
{
    public IReadOnlyList<AppliedServiceChargeSnapshot> ServiceCharges { get; init; } = ServiceCharges ?? [];

    public static ReceiptSnapshot FromOrder(Order order, ReceiptInvoiceSettings settings) => new(
        order.Code,
        order.PlacedAt,
        settings.Seller,
        order.CashierName,
        order.WorkSessionId ?? "",
        order.Items,
        order.Subtotal,
        order.VatRate,
        order.Tax,
        order.Total,
        order.Adjustments,
        order.DiscountTotal,
        PaymentLines(order),
        settings.Footer,
        settings.Printer.PaperWidth,
        order.Customer,
        order.Note,
        settings.Footer.ContactQrPayload,
        order.BasePriceSubtotal,
        order.ServiceCharges,
        order.SalesChannel);

    private static IReadOnlyList<ReceiptPaymentLine> PaymentLines(Order order)
    {
        if (order.Payments.Count > 0)
            return [.. order.Payments.Where(line => line.Status == PaymentLineStatus.Succeeded).Select(PaymentLine)];

        return [order.Method == PaymentMethod.Cash
            ? new("Tiền mặt", order.Total, order.Tendered, order.Change)
            : new(MethodLabel(order.Method), order.Total)];
    }

    private static ReceiptPaymentLine PaymentLine(PaymentLine line) => new(
        MethodLabel(line.Method),
        line.Amount,
        line.IsCash ? line.Tendered : 0m,
        line.IsCash ? line.Change : 0m,
        line.Reference);

    private static string MethodLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Card => "Thẻ",
        PaymentMethod.QrTransfer => "Chuyển khoản",
        PaymentMethod.EWallet => "Ví điện tử",
        PaymentMethod.Combined => "Kết hợp",
        _ => "Tiền mặt"
    };
}

public sealed record PrintJob(
    string Id,
    string OrderCode,
    string IdempotencyKey,
    PrintJobReason Reason,
    PrintJobState State,
    int Attempts,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? OriginalJobId = null,
    string SafeError = "",
    int ReprintCount = 0);

public sealed record PrinterSendResult(PrintJobState State, string SafeMessage = "")
{
    public static PrinterSendResult Printed() => new(PrintJobState.Printed);
    public static PrinterSendResult Failed(string message) => new(PrintJobState.Failed, message);
    public static PrinterSendResult Unknown(string message) => new(PrintJobState.Unknown, message);
}

public sealed record BuyerInfo(string Name = "", string TaxCode = "", string Address = "", string Email = "", string Phone = "", bool Declined = false);

public sealed record EInvoiceRequest(
    string Id,
    string OrderCode,
    string IdempotencyKey,
    EInvoiceState State,
    BuyerInfo Buyer,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string SafeError = "");

public sealed record EInvoiceRecord(
    string RequestId,
    string ProviderReference,
    string InvoiceNumber,
    string TemplateCode,
    string Serial,
    DateTimeOffset IssuedAt,
    string LookupUrl = "",
    string LookupQrPayload = "",
    string TaxAuthorityStatus = "");

public sealed record EInvoiceDelivery(
    string RequestId,
    EInvoiceDeliveryChannel Channel,
    string MaskedDestination,
    EInvoiceDeliveryState State,
    int Attempts,
    DateTimeOffset UpdatedAt,
    string SafeError = "");

public sealed record PosAuditEntry(string Id, string OrderCode, string ActorId, string WorkSessionId, string Action, string Reason, DateTimeOffset Timestamp, string Reference = "", string SafeResult = "");

public sealed record OrderCompletionResult(Order Order, PrintJob? PrintJob, EInvoiceRequest? InvoiceRequest, EInvoiceRecord? InvoiceRecord, EInvoiceDelivery? Delivery, string PaymentStatus, string PrintStatus, string InvoiceStatus);

public interface IReceiptCompletionStore
{
    Task<ReceiptSnapshot?> GetSnapshotAsync(string orderCode);
    Task SaveSnapshotAsync(ReceiptSnapshot snapshot);
    Task<PrintJob> GetOrCreatePrintJobAsync(string orderCode, string idempotencyKey, PrintJobReason reason, string? originalJobId = null);
    Task<PrintJob?> LatestPrintJobAsync(string orderCode);
    Task<PrintJob> UpdatePrintJobAsync(PrintJob job);
    Task<int> ReprintCountAsync(string orderCode);
    Task<EInvoiceRequest?> GetInvoiceRequestAsync(string idempotencyKey);
    Task<EInvoiceRequest> GetOrCreateInvoiceRequestAsync(string orderCode, string idempotencyKey, BuyerInfo buyer);
    Task<EInvoiceRequest> UpdateInvoiceRequestAsync(EInvoiceRequest request);
    Task<EInvoiceRecord?> GetInvoiceRecordAsync(string requestId);
    Task SaveInvoiceRecordAsync(EInvoiceRecord record);
    Task<EInvoiceDelivery?> GetDeliveryAsync(string requestId);
    Task SaveDeliveryAsync(EInvoiceDelivery delivery);
    Task AddAuditAsync(PosAuditEntry entry);
}

public interface IEInvoiceProvider
{
    Task<EInvoiceRecord> IssueAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default);
    Task<EInvoiceState> GetStatusAsync(EInvoiceRequest request, CancellationToken cancellationToken = default);
    Task<EInvoiceDelivery> SendToBuyerAsync(EInvoiceRecord record, EInvoiceDeliveryChannel channel, string destination, CancellationToken cancellationToken = default);
}

public interface IReceiptCompletionService
{
    Task<OrderCompletionResult> StatusAsync(Order order, CancellationToken cancellationToken = default);
    Task<OrderCompletionResult> CompleteAfterPaymentAsync(Order order, BuyerInfo? buyer = null, CancellationToken cancellationToken = default);
    Task<OrderCompletionResult> ReprintAsync(Order order, string actorId, string workSessionId, CancellationToken cancellationToken = default);
    Task<OrderCompletionResult> IssueInvoiceAsync(Order order, BuyerInfo buyer, CancellationToken cancellationToken = default);
    Task<OrderCompletionResult> CheckInvoiceStatusAsync(Order order, CancellationToken cancellationToken = default);
    Task<OrderCompletionResult> SendInvoiceAsync(Order order, EInvoiceDeliveryChannel channel, string destination, CancellationToken cancellationToken = default);
}
