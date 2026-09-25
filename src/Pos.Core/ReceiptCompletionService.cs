namespace Pos.Core;

public sealed class ReceiptCompletionService(
    IReceiptCompletionStore store,
    ISettingsStore settingsStore,
    IReceiptPrinter printer,
    IEInvoiceProvider invoiceProvider,
    AuthSession auth) : IReceiptCompletionService
{
    private const int MaxFailedPrintAttempts = 3;
    private readonly SemaphoreSlim _invoiceIssueLock = new(1, 1);

    public async Task<OrderCompletionResult> StatusAsync(Order order, CancellationToken cancellationToken = default)
    {
        var printJob = await store.LatestPrintJobAsync(order.Code);
        var request = await store.GetInvoiceRequestAsync(InvoiceKey(order));
        var record = request is null ? null : await store.GetInvoiceRecordAsync(request.Id);
        var delivery = request is null ? null : await store.GetDeliveryAsync(request.Id);
        return ToResult(order, printJob, request, record, delivery);
    }

    public async Task<OrderCompletionResult> CompleteAfterPaymentAsync(Order order, BuyerInfo? buyer = null, CancellationToken cancellationToken = default)
    {
        var settings = await settingsStore.GetReceiptInvoiceSettingsAsync();
        var snapshot = await EnsureSnapshotAsync(order, settings);
        PrintJob? printJob = null;
        if (settings.Printer.AutoPrint)
        {
            printJob = await store.GetOrCreatePrintJobAsync(order.Code, AutoPrintKey(order), PrintJobReason.AutoPrint);
            if (printJob.State is PrintJobState.Queued or PrintJobState.Failed && printJob.Attempts < MaxFailedPrintAttempts)
                printJob = await SendPrintJobAsync(printJob, snapshot, settings.Printer, cancellationToken);
        }

        EInvoiceRequest? request = null;
        EInvoiceRecord? record = null;
        EInvoiceDelivery? delivery = null;
        if (settings.Invoice.Mode == EInvoiceMode.Mandatory || (settings.Invoice.Mode == EInvoiceMode.Optional && buyer is not null && !buyer.Declined))
        {
            var invoiceBuyer = buyer ?? new BuyerInfo(Declined: settings.Invoice.Mode == EInvoiceMode.Mandatory);
            ValidateBuyer(invoiceBuyer);
            request = await store.GetOrCreateInvoiceRequestAsync(order.Code, InvoiceKey(order), invoiceBuyer);
            (request, record) = await TryIssueAsync(request, snapshot, settings, cancellationToken);
            delivery = await store.GetDeliveryAsync(request.Id);
        }
        else if (buyer?.Declined == true)
        {
            await AuditAsync(order, "InvoiceDeclined", "Issue", "Khách không lấy thông tin HĐĐT");
        }

        await AuditAsync(order, "Complete", "AutoPrint", printJob?.State.ToString() ?? "AutoPrintOff");
        return ToResult(order, printJob, request, record, delivery);
    }

    public async Task<OrderCompletionResult> ReprintAsync(Order order, string actorId, string workSessionId, CancellationToken cancellationToken = default)
    {
        if (!auth.HasPermission(PosPermission.ReceiptsReprint)) throw new UnauthorizedAccessException("Tài khoản không có quyền in lại hóa đơn.");
        var settings = await settingsStore.GetReceiptInvoiceSettingsAsync();
        var snapshot = await EnsureSnapshotAsync(order, settings);
        var latest = await store.LatestPrintJobAsync(order.Code);
        var count = await store.ReprintCountAsync(order.Code) + 1;
        var job = await store.GetOrCreatePrintJobAsync(order.Code, $"receipt-reprint:{order.Code}:{count}", PrintJobReason.Reprint, latest?.Id);
        job = await SendPrintJobAsync(job, snapshot, settings.Printer, cancellationToken);
        await store.AddAuditAsync(new PosAuditEntry("audit-" + Guid.NewGuid().ToString("N"), order.Code, actorId, workSessionId, "Reprint", "Reprint", DateTimeOffset.Now, job.Id, job.State.ToString()));
        return ToResult(order, job, await store.GetInvoiceRequestAsync(InvoiceKey(order)), null, null);
    }

    public async Task<OrderCompletionResult> IssueInvoiceAsync(Order order, BuyerInfo buyer, CancellationToken cancellationToken = default)
    {
        if (!auth.HasPermission(PosPermission.InvoicesIssue)) throw new UnauthorizedAccessException("Tài khoản không có quyền phát hành HĐĐT.");
        if (auth.WorkSession is not { Status: WorkSessionStatus.Open }) throw new InvalidOperationException("Vui lòng mở ca trước khi phát hành HĐĐT.");
        ValidateBuyer(buyer);
        var settings = await settingsStore.GetReceiptInvoiceSettingsAsync();
        var snapshot = await EnsureSnapshotAsync(order, settings);
        var request = await store.GetOrCreateInvoiceRequestAsync(order.Code, InvoiceKey(order), buyer);
        var issued = await TryIssueAsync(request, snapshot, settings, cancellationToken);
        await AuditAsync(order, "InvoiceIssue", "Issue", issued.Item1.State.ToString());
        return ToResult(order, await store.LatestPrintJobAsync(order.Code), issued.Item1, issued.Item2, await store.GetDeliveryAsync(issued.Item1.Id));
    }

    public async Task<OrderCompletionResult> CheckInvoiceStatusAsync(Order order, CancellationToken cancellationToken = default)
    {
        if (!auth.HasPermission(PosPermission.InvoicesIssue) && !auth.HasPermission(PosPermission.InvoicesManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền kiểm tra HĐĐT.");
        var request = await store.GetInvoiceRequestAsync(InvoiceKey(order));
        if (request is null) return ToResult(order, await store.LatestPrintJobAsync(order.Code), null, null, null);
        if (request.State == EInvoiceState.Issued)
            return ToResult(order, await store.LatestPrintJobAsync(order.Code), request,
                await store.GetInvoiceRecordAsync(request.Id), await store.GetDeliveryAsync(request.Id));
        var settings = await settingsStore.GetReceiptInvoiceSettingsAsync();
        var snapshot = await EnsureSnapshotAsync(order, settings);
        EInvoiceProviderResult providerResult;
        try
        {
            providerResult = await invoiceProvider.GetStatusAsync(request, snapshot, settings, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            providerResult = new(EInvoiceState.Unknown, request.ProviderTrackingCode, SafeMessage: "Provider timeout, cần đối soát trước khi phát hành lại.");
        }
        catch (Exception ex)
        {
            providerResult = new(EInvoiceState.Unknown, request.ProviderTrackingCode, SafeMessage: Safe(ex.Message));
        }
        request = await ApplyProviderResultAsync(request, providerResult);
        await AuditAsync(order, "InvoiceStatusCheck", "StatusCheck", request.State.ToString());
        return ToResult(order, await store.LatestPrintJobAsync(order.Code), request, await store.GetInvoiceRecordAsync(request.Id), await store.GetDeliveryAsync(request.Id));
    }

    public async Task<OrderCompletionResult> SendInvoiceAsync(Order order, EInvoiceDeliveryChannel channel, string destination, CancellationToken cancellationToken = default)
    {
        if (!auth.HasPermission(PosPermission.InvoicesIssue)) throw new UnauthorizedAccessException("Tài khoản không có quyền gửi HĐĐT.");
        var request = await store.GetInvoiceRequestAsync(InvoiceKey(order)) ?? throw new InvalidOperationException("Chưa có yêu cầu HĐĐT.");
        var record = await store.GetInvoiceRecordAsync(request.Id) ?? throw new InvalidOperationException("HĐĐT chưa phát hành.");
        var settings = await settingsStore.GetReceiptInvoiceSettingsAsync();
        var delivery = await invoiceProvider.SendToBuyerAsync(record, channel, destination, settings, cancellationToken);
        var existing = await store.GetDeliveryAsync(request.Id);
        delivery = delivery with { Attempts = (existing?.Attempts ?? 0) + 1, UpdatedAt = DateTimeOffset.Now };
        await store.SaveDeliveryAsync(delivery);
        await AuditAsync(order, "InvoiceSend", "Resend", delivery.State.ToString());
        return ToResult(order, await store.LatestPrintJobAsync(order.Code), request, record, delivery);
    }

    private async Task<ReceiptSnapshot> EnsureSnapshotAsync(Order order, ReceiptInvoiceSettings settings)
    {
        var existing = await store.GetSnapshotAsync(order.Code);
        if (existing is not null) return existing;
        var snapshot = ReceiptSnapshot.FromOrder(order, settings);
        await store.SaveSnapshotAsync(snapshot);
        return snapshot;
    }

    private async Task<PrintJob> SendPrintJobAsync(PrintJob job, ReceiptSnapshot snapshot, PrinterProfile profile, CancellationToken cancellationToken)
    {
        job = await store.UpdatePrintJobAsync(job with { State = PrintJobState.Sending, Attempts = job.Attempts + 1, SafeError = "" });
        PrinterSendResult result;
        try { result = await printer.SendAsync(job, snapshot, profile, cancellationToken); }
        catch (OperationCanceledException) { result = PrinterSendResult.Unknown("Không rõ máy in đã nhận lệnh hay chưa."); }
        catch (Exception ex) { result = PrinterSendResult.Failed(Safe(ex.Message)); }
        return await store.UpdatePrintJobAsync(job with { State = result.State, SafeError = Safe(result.SafeMessage) });
    }

    private async Task<(EInvoiceRequest, EInvoiceRecord?)> TryIssueAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken)
    {
        await _invoiceIssueLock.WaitAsync(cancellationToken);
        try
        {
            // Re-read after acquiring the process lock: two checkout/issue actions must not
            // both submit a request that was Queued when they began.
            request = await store.GetInvoiceRequestAsync(request.IdempotencyKey) ?? request;
            return await TryIssueLockedAsync(request, snapshot, settings, cancellationToken);
        }
        finally { _invoiceIssueLock.Release(); }
    }

    private async Task<(EInvoiceRequest, EInvoiceRecord?)> TryIssueLockedAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken)
    {
        if (request.State == EInvoiceState.Issued) return (request, await store.GetInvoiceRecordAsync(request.Id));
        if (snapshot.Total != snapshot.Payments.Sum(x => x.Amount))
            return (await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Failed, SafeError = "Tổng tiền và thanh toán không khớp." }), null);
        try
        {
            settings.Invoice.Validate(requireHealthy: string.Equals(settings.Invoice.Provider, "Xinvoice", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            return (await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Failed, SafeError = Safe(ex.Message) }), null);
        }

        var priorState = request.State;
        request = await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Submitting, SafeError = "" });
        try
        {
            var providerResult = string.IsNullOrWhiteSpace(request.ProviderTrackingCode)
                ? await invoiceProvider.IssueAsync(request with { State = priorState }, snapshot, settings, cancellationToken)
                : await invoiceProvider.GetStatusAsync(request, snapshot, settings, cancellationToken);
            request = await ApplyProviderResultAsync(request, providerResult);
            if (request.State == EInvoiceState.Submitting && !string.IsNullOrWhiteSpace(request.ProviderTrackingCode))
            {
                providerResult = await invoiceProvider.GetStatusAsync(request, snapshot, settings, cancellationToken);
                request = await ApplyProviderResultAsync(request, providerResult);
            }
            return (request, providerResult.Record ?? await store.GetInvoiceRecordAsync(request.Id));
        }
        catch (OperationCanceledException)
        {
            return (await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Unknown, SafeError = "Provider timeout, cần kiểm tra lại cùng mã tham chiếu." }), null);
        }
        catch (HttpRequestException ex) when (ex.StatusCode is >= System.Net.HttpStatusCode.BadRequest and < System.Net.HttpStatusCode.InternalServerError
                                               && ex.StatusCode is not System.Net.HttpStatusCode.RequestTimeout
                                               && ex.StatusCode != (System.Net.HttpStatusCode)429)
        {
            return (await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Failed, SafeError = Safe(ex.Message) }), null);
        }
        catch (Exception ex)
        {
            return (await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Unknown, SafeError = Safe(ex.Message) }), null);
        }
    }

    private async Task<EInvoiceRequest> ApplyProviderResultAsync(EInvoiceRequest request, EInvoiceProviderResult result)
    {
        var trackingCode = string.IsNullOrWhiteSpace(result.ProviderTrackingCode)
            ? request.ProviderTrackingCode
            : result.ProviderTrackingCode.Trim();
        if (result.Record is not null)
        {
            if (result.State != EInvoiceState.Issued
                || result.Record.RequestId != request.Id
                || string.IsNullOrWhiteSpace(result.Record.ProviderReference))
                throw new InvalidOperationException("Provider response không khớp yêu cầu.");
            await store.SaveInvoiceRecordAsync(result.Record);
        }
        else if (result.State == EInvoiceState.Issued)
        {
            throw new InvalidOperationException("Provider báo đã phát hành nhưng thiếu dữ liệu hóa đơn.");
        }
        return await store.UpdateInvoiceRequestAsync(request with
        {
            State = result.State,
            ProviderTrackingCode = trackingCode,
            SafeError = result.State is EInvoiceState.Failed or EInvoiceState.Unknown ? Safe(result.SafeMessage) : ""
        });
    }

    private async Task AuditAsync(Order order, string action, string reason, string result) =>
        await store.AddAuditAsync(new PosAuditEntry("audit-" + Guid.NewGuid().ToString("N"), order.Code, auth.User?.Id ?? order.CashierId ?? "", auth.WorkSession?.Id ?? order.WorkSessionId ?? "", action, reason, DateTimeOffset.Now, order.Code, Safe(result)));

    private static OrderCompletionResult ToResult(Order order, PrintJob? job, EInvoiceRequest? request, EInvoiceRecord? record, EInvoiceDelivery? delivery) =>
        new(order, job, request, record, delivery, "Đã thanh toán", PrintStatus(job), InvoiceStatus(request, record, delivery));

    private static string PrintStatus(PrintJob? job) => job?.State switch
    {
        PrintJobState.Queued => "Đang chờ in",
        PrintJobState.Sending => "Đang gửi máy in",
        PrintJobState.Printed => "Đã gửi máy in",
        PrintJobState.Failed => "In lỗi: " + job.SafeError,
        PrintJobState.Unknown => "Chưa rõ máy in đã nhận lệnh hay chưa",
        _ => "Chưa tạo lệnh in"
    };

    private static string InvoiceStatus(EInvoiceRequest? request, EInvoiceRecord? record, EInvoiceDelivery? delivery) => request?.State switch
    {
        EInvoiceState.Queued => "HĐĐT đang chờ phát hành",
        EInvoiceState.Submitting when request.ProviderTrackingCode.StartsWith("DRAFT:", StringComparison.Ordinal) => "Nháp Xinvoice — chờ người phụ trách duyệt trên Xinvoice; chưa phát hành",
        EInvoiceState.Submitting => "HĐĐT đang gửi provider",
        EInvoiceState.Issued => delivery?.State == EInvoiceDeliveryState.Failed ? "HĐĐT đã phát hành, gửi khách lỗi" : $"HĐĐT đã phát hành {record?.InvoiceNumber}".Trim(),
        EInvoiceState.Failed => "HĐĐT lỗi: " + request.SafeError,
        EInvoiceState.Unknown when request.ProviderTrackingCode.StartsWith("DRAFT:", StringComparison.Ordinal) => "Nháp Xinvoice cần đối soát trên cổng; chưa phát hành qua POS",
        EInvoiceState.Unknown => "HĐĐT chưa rõ, cần kiểm tra lại",
        _ => "HĐĐT chưa yêu cầu"
    };

    private static void ValidateBuyer(BuyerInfo buyer)
    {
        if (buyer.Name.Trim().Length > 250 || buyer.Address.Trim().Length > 500)
            throw new InvalidOperationException("Tên hoặc địa chỉ người mua quá dài.");
        var taxCode = buyer.TaxCode.Trim();
        if (taxCode.Length > 0 && (taxCode.Length is not (10 or 13) || taxCode.Any(character => !char.IsAsciiDigit(character))))
            throw new InvalidOperationException("MST người mua phải gồm 10 hoặc 13 chữ số.");
        if (!string.IsNullOrWhiteSpace(buyer.Email) && !System.Net.Mail.MailAddress.TryCreate(buyer.Email.Trim(), out _))
            throw new InvalidOperationException("Email nhận HĐĐT không hợp lệ.");
        var phone = new string(buyer.Phone.Where(char.IsAsciiDigit).ToArray());
        if (!string.IsNullOrWhiteSpace(buyer.Phone) && phone.Length is < 8 or > 15)
            throw new InvalidOperationException("Số điện thoại người mua không hợp lệ.");
    }

    private static string AutoPrintKey(Order order) => $"receipt-auto:{order.Code}:v1";
    private static string InvoiceKey(Order order) => $"einvoice:{order.Code}:v1";
    private static string Safe(string value) => string.IsNullOrWhiteSpace(value) ? "" : value.Length <= 200 ? value : value[..200];
}

public sealed class SandboxEInvoiceProvider : IEInvoiceProvider
{
    public Task<EInvoiceProviderResult> IssueAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default)
    {
        if (settings.Invoice.Mode == EInvoiceMode.Disabled) throw new InvalidOperationException("HĐĐT đang tắt.");
        if (settings.Invoice.Mode == EInvoiceMode.Mandatory && !settings.Invoice.SandboxHealthy) throw new InvalidOperationException("Cấu hình HĐĐT chưa kiểm tra thành công.");
        var sequence = Math.Abs(request.IdempotencyKey.GetHashCode()).ToString("D8");
        var record = new EInvoiceRecord(request.Id, "SANDBOX-" + sequence, sequence, settings.Invoice.TemplateCode, settings.Invoice.Serial, DateTimeOffset.Now, $"https://sandbox.local/invoices/{sequence}", $"https://sandbox.local/invoices/{sequence}", "Sandbox");
        return Task.FromResult(new EInvoiceProviderResult(EInvoiceState.Issued, "SANDBOX-" + sequence, record));
    }

    public Task<EInvoiceProviderResult> GetStatusAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Task.FromResult(new EInvoiceProviderResult(request.State == EInvoiceState.Unknown ? EInvoiceState.Unknown : request.State, request.ProviderTrackingCode));

    public Task<EInvoiceCorrectionProviderResult> CorrectAsync(EInvoiceCorrectionWork correction, EInvoiceRecord original, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Task.FromResult(new EInvoiceCorrectionProviderResult(EInvoiceCorrectionState.Completed, "SANDBOX-CORRECTION-" + correction.Id, "SANDBOX-" + correction.Id, "C-" + Math.Abs(correction.Id.GetHashCode()).ToString("D8")));

    public Task<EInvoiceCorrectionProviderResult> GetCorrectionStatusAsync(EInvoiceCorrectionWork correction, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Task.FromResult(new EInvoiceCorrectionProviderResult(correction.State, correction.ProviderTrackingCode, correction.ProviderReference, correction.InvoiceNumber, correction.SafeError));

    public Task<EInvoiceProviderHealth> TestConfigurationAsync(ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Task.FromResult(new EInvoiceProviderHealth(settings.Invoice.Mode != EInvoiceMode.Disabled, settings.Invoice.Mode != EInvoiceMode.Disabled ? "Sandbox kiểm thử sẵn sàng; record này không phải hóa đơn hợp pháp." : "HĐĐT đang tắt."));

    public Task<EInvoiceDelivery> SendToBuyerAsync(EInvoiceRecord record, EInvoiceDeliveryChannel channel, string destination, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default)
    {
        if (channel == EInvoiceDeliveryChannel.None || string.IsNullOrWhiteSpace(destination))
            return Task.FromResult(new EInvoiceDelivery(record.RequestId, channel, "", EInvoiceDeliveryState.Failed, 1, DateTimeOffset.Now, "Thiếu kênh hoặc địa chỉ nhận."));
        return Task.FromResult(new EInvoiceDelivery(record.RequestId, channel, Mask(destination), EInvoiceDeliveryState.Delivered, 1, DateTimeOffset.Now));
    }

    private static string Mask(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Contains('@'))
        {
            var parts = trimmed.Split('@', 2);
            return (parts[0].Length <= 2 ? "**" : parts[0][..2] + "***") + "@" + parts[1];
        }
        return trimmed.Length <= 4 ? "****" : "***" + trimmed[^4..];
    }
}
