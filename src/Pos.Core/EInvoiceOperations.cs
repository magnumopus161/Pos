namespace Pos.Core;

public enum EInvoiceCorrectionKind { Adjustment, Replacement }
public enum EInvoiceCorrectionState { PendingChoice, Submitting, Completed, Failed, Unknown }

public sealed record EInvoiceCorrectionWork(
    string Id,
    string OrderCode,
    string FinancialCorrectionId,
    decimal Amount,
    string Reason,
    BuyerInfo Buyer,
    EInvoiceCorrectionKind? Kind,
    EInvoiceCorrectionState State,
    string ProviderTrackingCode,
    string ProviderReference,
    string InvoiceNumber,
    string SafeError,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record EInvoiceCorrectionProviderResult(
    EInvoiceCorrectionState State,
    string ProviderTrackingCode = "",
    string ProviderReference = "",
    string InvoiceNumber = "",
    string SafeMessage = "");

public sealed record EInvoiceReconciliationItem(
    string OrderCode,
    decimal PaidTotal,
    DateTimeOffset PaidAt,
    EInvoiceState? State,
    string ProviderTrackingCode,
    string InvoiceNumber,
    string SafeError,
    int OpenCorrections,
    bool CustomerDeclined = false)
{
    public bool NeedsAttention => (!CustomerDeclined && State is null or EInvoiceState.Failed or EInvoiceState.Unknown or EInvoiceState.Submitting) || OpenCorrections > 0;
}

public interface IEInvoiceOperationsStore
{
    Task<IReadOnlyList<EInvoiceReconciliationItem>> ReconciliationAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken = default);
    Task<Order?> FindOrderAsync(string orderCode, CancellationToken cancellationToken = default);
    Task<ReceiptSnapshot?> FindSnapshotAsync(string orderCode, CancellationToken cancellationToken = default);
    Task<EInvoiceRecord?> FindIssuedInvoiceAsync(string orderCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EInvoiceCorrectionWork>> CorrectionsAsync(CancellationToken cancellationToken = default);
    Task<EInvoiceCorrectionWork?> FindCorrectionAsync(string id, CancellationToken cancellationToken = default);
    Task<EInvoiceCorrectionWork> SaveCorrectionAsync(EInvoiceCorrectionWork work, CancellationToken cancellationToken = default);
    Task AddAuditAsync(PosAuditEntry entry, CancellationToken cancellationToken = default);
}

public interface IEInvoiceOperationsService
{
    Task<IReadOnlyList<EInvoiceReconciliationItem>> ReconciliationAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken = default);
    Task<OrderCompletionResult> ReconcileAsync(string orderCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EInvoiceCorrectionWork>> CorrectionsAsync(CancellationToken cancellationToken = default);
    Task<EInvoiceCorrectionWork> ProcessCorrectionAsync(string id, EInvoiceCorrectionKind kind, CancellationToken cancellationToken = default);
}

public sealed class EInvoiceOperationsService(
    IEInvoiceOperationsStore store,
    IReceiptCompletionService completion,
    ISettingsStore settingsStore,
    IEInvoiceProvider provider,
    AuthSession auth) : IEInvoiceOperationsService
{
    public Task<IReadOnlyList<EInvoiceReconciliationItem>> ReconciliationAsync(DateOnly from, DateOnly through, CancellationToken cancellationToken = default)
    {
        RequireManage();
        if (through < from || through.DayNumber - from.DayNumber > 31)
            throw new InvalidOperationException("Khoảng đối soát HĐĐT phải từ 1 đến 31 ngày.");
        return store.ReconciliationAsync(from, through, cancellationToken);
    }

    public async Task<OrderCompletionResult> ReconcileAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        RequireManage();
        var order = await store.FindOrderAsync(orderCode.Trim(), cancellationToken)
            ?? throw new InvalidOperationException("Không tìm thấy đơn đã thanh toán.");
        var current = await completion.StatusAsync(order, cancellationToken);
        if (current.InvoiceRequest is null)
        {
            if (!auth.HasPermission(PosPermission.InvoicesIssue))
                throw new UnauthorizedAccessException("Cần quyền phát hành HĐĐT để xử lý đơn chưa có yêu cầu.");
            return await completion.IssueInvoiceAsync(order, new BuyerInfo(), cancellationToken);
        }
        return await completion.CheckInvoiceStatusAsync(order, cancellationToken);
    }

    public async Task<IReadOnlyList<EInvoiceCorrectionWork>> CorrectionsAsync(CancellationToken cancellationToken = default)
    {
        RequireManage();
        return await store.CorrectionsAsync(cancellationToken);
    }

    public async Task<EInvoiceCorrectionWork> ProcessCorrectionAsync(string id, EInvoiceCorrectionKind kind, CancellationToken cancellationToken = default)
    {
        RequireManage();
        var actor = auth.User ?? throw new UnauthorizedAccessException("Phiên đăng nhập đã hết hạn.");
        var work = await store.FindCorrectionAsync(id.Trim(), cancellationToken)
            ?? throw new InvalidOperationException("Không tìm thấy yêu cầu xử lý hóa đơn sai sót.");
        if (work.State == EInvoiceCorrectionState.Completed) return work;
        if (work.Kind is not null && work.Kind != kind && !string.IsNullOrWhiteSpace(work.ProviderTrackingCode))
            throw new InvalidOperationException("Không thể đổi nghiệp vụ sau khi provider đã nhận yêu cầu.");
        var original = await store.FindIssuedInvoiceAsync(work.OrderCode, cancellationToken)
            ?? throw new InvalidOperationException("Không tìm thấy hóa đơn gốc đã phát hành.");
        var snapshot = await store.FindSnapshotAsync(work.OrderCode, cancellationToken)
            ?? throw new InvalidOperationException("Không tìm thấy snapshot hóa đơn gốc.");
        var settings = await settingsStore.GetReceiptInvoiceSettingsAsync();
        if (!string.Equals(settings.Invoice.Provider, "Sandbox", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Xinvoice chưa hỗ trợ điều chỉnh/thay thế qua POS; đối soát và xử lý trên cổng nhà cung cấp.");
        settings.Invoice.Validate();
        var priorState = work.State;
        work = await store.SaveCorrectionAsync(work with { Kind = kind, State = EInvoiceCorrectionState.Submitting, SafeError = "", UpdatedAt = DateTimeOffset.Now });
        try
        {
            var result = string.IsNullOrWhiteSpace(work.ProviderTrackingCode)
                ? await provider.CorrectAsync(work with { State = priorState }, original, snapshot, settings, cancellationToken)
                : await provider.GetCorrectionStatusAsync(work, settings, cancellationToken);
            work = await store.SaveCorrectionAsync(work with
            {
                State = result.State,
                ProviderTrackingCode = string.IsNullOrWhiteSpace(result.ProviderTrackingCode) ? work.ProviderTrackingCode : result.ProviderTrackingCode,
                ProviderReference = result.ProviderReference,
                InvoiceNumber = result.InvoiceNumber,
                SafeError = result.State is EInvoiceCorrectionState.Failed or EInvoiceCorrectionState.Unknown ? Safe(result.SafeMessage) : "",
                UpdatedAt = DateTimeOffset.Now
            });
        }
        catch (OperationCanceledException)
        {
            work = await store.SaveCorrectionAsync(work with { State = EInvoiceCorrectionState.Unknown, SafeError = "Provider timeout; cần kiểm tra lại cùng tracking code.", UpdatedAt = DateTimeOffset.Now });
        }
        catch (HttpRequestException ex) when (ex.StatusCode is >= System.Net.HttpStatusCode.BadRequest and < System.Net.HttpStatusCode.InternalServerError
                                               && ex.StatusCode is not System.Net.HttpStatusCode.RequestTimeout
                                               && ex.StatusCode != (System.Net.HttpStatusCode)429)
        {
            work = await store.SaveCorrectionAsync(work with { State = EInvoiceCorrectionState.Failed, SafeError = Safe(ex.Message), UpdatedAt = DateTimeOffset.Now });
        }
        catch (Exception ex)
        {
            work = await store.SaveCorrectionAsync(work with { State = EInvoiceCorrectionState.Unknown, SafeError = Safe(ex.Message), UpdatedAt = DateTimeOffset.Now });
        }
        await store.AddAuditAsync(new PosAuditEntry("audit-" + Guid.NewGuid().ToString("N"), work.OrderCode, actor.Id,
            auth.WorkSession?.Id ?? "", "EInvoiceCorrection", kind.ToString(), DateTimeOffset.Now, work.Id, work.State.ToString()), cancellationToken);
        return work;
    }

    private void RequireManage()
    {
        if (!auth.HasPermission(PosPermission.InvoicesManage))
            throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý HĐĐT.");
    }

    private static string Safe(string value) => string.IsNullOrWhiteSpace(value) ? "" : value.Trim().Length <= 200 ? value.Trim() : value.Trim()[..200];
}
