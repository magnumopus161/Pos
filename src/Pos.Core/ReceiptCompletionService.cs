namespace Pos.Core;

public sealed class ReceiptCompletionService(
    IReceiptCompletionStore store,
    ISettingsStore settingsStore,
    IReceiptPrinter printer,
    IEInvoiceProvider invoiceProvider,
    AuthSession auth) : IReceiptCompletionService
{
    private const int MaxFailedPrintAttempts = 3;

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
            request = await store.GetOrCreateInvoiceRequestAsync(order.Code, InvoiceKey(order), buyer ?? new BuyerInfo(Declined: settings.Invoice.Mode == EInvoiceMode.Mandatory));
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
        var state = await invoiceProvider.GetStatusAsync(request, cancellationToken);
        request = await store.UpdateInvoiceRequestAsync(request with { State = state });
        await AuditAsync(order, "InvoiceStatusCheck", "StatusCheck", state.ToString());
        return ToResult(order, await store.LatestPrintJobAsync(order.Code), request, await store.GetInvoiceRecordAsync(request.Id), await store.GetDeliveryAsync(request.Id));
    }

    public async Task<OrderCompletionResult> SendInvoiceAsync(Order order, EInvoiceDeliveryChannel channel, string destination, CancellationToken cancellationToken = default)
    {
        if (!auth.HasPermission(PosPermission.InvoicesIssue)) throw new UnauthorizedAccessException("Tài khoản không có quyền gửi HĐĐT.");
        var request = await store.GetInvoiceRequestAsync(InvoiceKey(order)) ?? throw new InvalidOperationException("Chưa có yêu cầu HĐĐT.");
        var record = await store.GetInvoiceRecordAsync(request.Id) ?? throw new InvalidOperationException("HĐĐT chưa phát hành.");
        var delivery = await invoiceProvider.SendToBuyerAsync(record, channel, destination, cancellationToken);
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
        if (request.State == EInvoiceState.Issued) return (request, await store.GetInvoiceRecordAsync(request.Id));
        if (snapshot.Total != snapshot.Payments.Sum(x => x.Amount))
            return (await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Failed, SafeError = "Tổng tiền và thanh toán không khớp." }), null);

        request = await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Submitting, SafeError = "" });
        try
        {
            var record = await invoiceProvider.IssueAsync(request, snapshot, settings, cancellationToken);
            if (record.RequestId != request.Id || string.IsNullOrWhiteSpace(record.ProviderReference))
                throw new InvalidOperationException("Provider response không khớp yêu cầu.");
            await store.SaveInvoiceRecordAsync(record);
            return (await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Issued }), record);
        }
        catch (OperationCanceledException)
        {
            return (await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Unknown, SafeError = "Provider timeout, cần kiểm tra lại cùng mã tham chiếu." }), null);
        }
        catch (Exception ex)
        {
            return (await store.UpdateInvoiceRequestAsync(request with { State = EInvoiceState.Failed, SafeError = Safe(ex.Message) }), null);
        }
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
        EInvoiceState.Submitting => "HĐĐT đang gửi provider",
        EInvoiceState.Issued => delivery?.State == EInvoiceDeliveryState.Failed ? "HĐĐT đã phát hành, gửi khách lỗi" : $"HĐĐT đã phát hành {record?.InvoiceNumber}".Trim(),
        EInvoiceState.Failed => "HĐĐT lỗi: " + request.SafeError,
        EInvoiceState.Unknown => "HĐĐT chưa rõ, cần kiểm tra lại",
        _ => "HĐĐT chưa yêu cầu"
    };

    private static string AutoPrintKey(Order order) => $"receipt-auto:{order.Code}:v1";
    private static string InvoiceKey(Order order) => $"einvoice:{order.Code}:v1";
    private static string Safe(string value) => string.IsNullOrWhiteSpace(value) ? "" : value.Length <= 200 ? value : value[..200];
}

public sealed class SandboxEInvoiceProvider : IEInvoiceProvider
{
    public Task<EInvoiceRecord> IssueAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default)
    {
        if (settings.Invoice.Mode == EInvoiceMode.Disabled) throw new InvalidOperationException("HĐĐT đang tắt.");
        if (settings.Invoice.Mode == EInvoiceMode.Mandatory && !settings.Invoice.SandboxHealthy) throw new InvalidOperationException("Cấu hình HĐĐT chưa kiểm tra thành công.");
        var sequence = Math.Abs(request.IdempotencyKey.GetHashCode()).ToString("D8");
        return Task.FromResult(new EInvoiceRecord(request.Id, "SANDBOX-" + sequence, sequence, settings.Invoice.TemplateCode, settings.Invoice.Serial, DateTimeOffset.Now, $"https://sandbox.local/invoices/{sequence}", $"https://sandbox.local/invoices/{sequence}", "Sandbox"));
    }

    public Task<EInvoiceState> GetStatusAsync(EInvoiceRequest request, CancellationToken cancellationToken = default) =>
        Task.FromResult(request.State == EInvoiceState.Unknown ? EInvoiceState.Unknown : request.State);

    public Task<EInvoiceDelivery> SendToBuyerAsync(EInvoiceRecord record, EInvoiceDeliveryChannel channel, string destination, CancellationToken cancellationToken = default)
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
