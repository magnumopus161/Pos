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
    bool SandboxHealthy = false,
    string ApiBaseUrl = "https://openapi.casso.vn/xinvoice/v1",
    string ClientIdReference = "",
    string ProviderAccountId = "",
    string VerifiedConfigurationFingerprint = "")
{
    public EInvoiceConfiguration Validate(bool requireHealthy = false)
    {
        if (Mode == EInvoiceMode.Disabled) return this;
        if (string.Equals(Provider, "Sandbox", StringComparison.OrdinalIgnoreCase)) return this;
        if (string.IsNullOrWhiteSpace(SellerTaxCode))
            throw new InvalidOperationException("Mã số thuế người bán là bắt buộc khi bật HĐĐT.");
        // Retain validation of historical SePay profiles for read-only archival tooling;
        // ConfiguredEInvoiceProvider no longer routes any SePay issuance or status calls.
        if (string.Equals(Provider, "SePay", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out var legacyUri)
                || legacyUri.Scheme != Uri.UriSchemeHttps
                || !(legacyUri.Host.Equals("sepay.vn", StringComparison.OrdinalIgnoreCase)
                     || legacyUri.Host.EndsWith(".sepay.vn", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("SePay eInvoice API phải dùng HTTPS trên miền sepay.vn.");
            if (!IsCredentialReference(ClientIdReference) || !IsCredentialReference(SecretReference)
                || string.IsNullOrWhiteSpace(ProviderAccountId) || string.IsNullOrWhiteSpace(TemplateCode) || string.IsNullOrWhiteSpace(Serial))
                throw new InvalidOperationException("Thiếu cấu hình HĐĐT SePay lịch sử.");
            if (requireHealthy && (!SandboxHealthy || VerifiedConfigurationFingerprint != ConfigurationFingerprint()))
                throw new InvalidOperationException("Cấu hình SePay lịch sử chưa xác minh.");
            return this;
        }
        if (!string.Equals(Provider, "Xinvoice", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Provider HĐĐT cũ không còn được phép phát hành mới; cấu hình Xinvoice.");
        if (!string.Equals(ApiBaseUrl.TrimEnd('/'), "https://openapi.casso.vn/xinvoice/v1", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Xinvoice chỉ dùng HTTPS Casso OpenAPI chính thức.");
        if (!IsCredentialReference(ClientIdReference) || !IsCredentialReference(SecretReference))
            throw new InvalidOperationException("Credential HĐĐT phải là tên tham chiếu hợp lệ.");
        if (Serial.Trim().Length != 7 || !char.IsAsciiDigit(Serial.Trim()[0]))
            throw new InvalidOperationException("Ký hiệu hóa đơn Xinvoice phải gồm 1 chữ số và 6 ký tự.");
        if (requireHealthy && (!SandboxHealthy || !string.Equals(VerifiedConfigurationFingerprint, ConfigurationFingerprint(), StringComparison.Ordinal)))
            throw new InvalidOperationException("Cấu hình Xinvoice đã thay đổi hoặc chưa vượt qua kiểm tra kết nối.");
        return this;
    }

    public string ConfigurationFingerprint()
    {
        var canonical = string.Join('|', Provider.Trim().ToUpperInvariant(), ApiBaseUrl.Trim().TrimEnd('/').ToLowerInvariant(),
            ClientIdReference.Trim().ToUpperInvariant(), SecretReference.Trim().ToUpperInvariant(), ProviderAccountId.Trim(),
            TemplateCode.Trim(), Serial.Trim(), SellerTaxCode.Trim());
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(canonical)));
    }

    private static bool IsCredentialReference(string value)
    {
        var clean = value.Trim();
        return clean.Length is >= 3 and <= 128
            && clean[0] is >= 'A' and <= 'Z'
            && clean.All(character => character is >= 'A' and <= 'Z' || char.IsAsciiDigit(character) || character == '_');
    }
}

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
    SalesChannel SalesChannel = SalesChannel.Takeaway,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    VatPricingMode VatMode = VatPricingMode.TaxExclusive,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? ServiceLabel = null)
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
        order.SalesChannel,
        order.VatMode,
        // Takeaway receipts keep their existing layout; dine-in prints `Tại chỗ`/table, delivery `Giao hàng`.
        order.SalesChannel == SalesChannel.Takeaway ? null : ServiceModes.Label(order));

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
    string SafeError = "",
    string ProviderTrackingCode = "");

public sealed record EInvoiceRecord(
    string RequestId,
    string ProviderReference,
    string InvoiceNumber,
    string TemplateCode,
    string Serial,
    DateTimeOffset IssuedAt,
    string LookupUrl = "",
    string LookupQrPayload = "",
    string TaxAuthorityStatus = "",
    string PdfUrl = "",
    string XmlUrl = "");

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

public sealed record EInvoiceProviderResult(
    EInvoiceState State,
    string ProviderTrackingCode = "",
    EInvoiceRecord? Record = null,
    string SafeMessage = "");

public sealed record EInvoiceProviderHealth(bool Healthy, string SafeMessage, string ProviderAccountId = "");

public interface IEInvoiceProvider
{
    Task<EInvoiceProviderResult> IssueAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default);
    Task<EInvoiceProviderResult> GetStatusAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default);
    Task<EInvoiceDelivery> SendToBuyerAsync(EInvoiceRecord record, EInvoiceDeliveryChannel channel, string destination, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default);
    Task<EInvoiceCorrectionProviderResult> CorrectAsync(EInvoiceCorrectionWork correction, EInvoiceRecord original, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default);
    Task<EInvoiceCorrectionProviderResult> GetCorrectionStatusAsync(EInvoiceCorrectionWork correction, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default);
    Task<EInvoiceProviderHealth> TestConfigurationAsync(ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default);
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
