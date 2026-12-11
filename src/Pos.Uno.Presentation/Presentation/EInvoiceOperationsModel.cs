using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record EInvoiceReconciliationRow(
    string OrderCode,
    string PaidAtFormatted,
    string StateLabel,
    bool IsIssued,
    bool CanReconcile,
    string ActionLabel,
    string TrackingDisplay,
    string InvoiceNumberDisplay,
    string PaidTotalFormatted,
    string OpenCorrectionsDisplay,
    string SafeError);

public sealed partial record EInvoiceCorrectionWorkRow(
    string Id,
    string OrderCode,
    string FinancialCorrectionId,
    string Reason,
    string AmountFormatted,
    string StateLabel,
    string InvoiceNumberDisplay,
    string SafeError,
    bool CanProcess,
    bool HasSelectedKind,
    EInvoiceCorrectionWork Work);

[ReactiveBindable]
public sealed partial class EInvoiceOperationsModel
{
#if DEBUG
    private const bool IsDebugDraft = true;
#else
    private const bool IsDebugDraft = false;
#endif

    private readonly IEInvoiceOperationsService _operations;
    private readonly ISettingsStore _settings;

    private bool _correctionSupported;
    private EInvoiceCorrectionWork? _selectedCorrection;
    private EInvoiceCorrectionKind _selectedCorrectionKind;

    public EInvoiceOperationsModel(IEInvoiceOperationsService operations, ISettingsStore settings)
    {
        _operations = operations ?? throw new ArgumentNullException(nameof(operations));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    public IState<string> ProviderLabel => State<string>.Value(this, () => "HĐĐT");
    public IState<bool> CorrectionSupported => State<bool>.Value(this, () => false);
    public IState<string> FromDateInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).AddDays(-7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> ThroughDateInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    public IState<int> PaidOrderCount => State<int>.Value(this, () => 0);
    public IState<int> IssuedCount => State<int>.Value(this, () => 0);
    public IState<int> NeedsAttentionCount => State<int>.Value(this, () => 0);

    [Value] public IState<IImmutableList<EInvoiceReconciliationRow>> Items => State.Value(this, () => (IImmutableList<EInvoiceReconciliationRow>)ImmutableList<EInvoiceReconciliationRow>.Empty);
    [Value] public IState<IImmutableList<EInvoiceCorrectionWorkRow>> Corrections => State.Value(this, () => (IImmutableList<EInvoiceCorrectionWorkRow>)ImmutableList<EInvoiceCorrectionWorkRow>.Empty);

    // Correction confirm overlay
    public IState<bool> IsConfirmOpen => State<bool>.Value(this, () => false);
    public IState<string> ConfirmSummary => State<string>.Value(this, () => string.Empty);
    public IState<string> ConfirmReason => State<string>.Value(this, () => string.Empty);
    public IState<string> ConfirmButtonText => State<string>.Value(this, () => "Gửi điều chỉnh");

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(toggles.EInvoicesEnabled, ct);
        await LoadAsync(ct);
    }

    public async ValueTask LoadAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            DateOnly from = default, through = default;
            if (!DateOnly.TryParse(await FromDateInput, CultureInfo.InvariantCulture, out from)
                || !DateOnly.TryParse(await ThroughDateInput, CultureInfo.InvariantCulture, out through))
                throw new InvalidOperationException("Khoảng ngày không hợp lệ.");

            var provider = (await _settings.GetReceiptInvoiceSettingsAsync().ConfigureAwait(false)).Invoice.Provider;
            _correctionSupported = string.Equals(provider, "Sandbox", StringComparison.OrdinalIgnoreCase);
            await CorrectionSupported.SetAsync(_correctionSupported, ct);
            await ProviderLabel.UpdateAsync(_ => _correctionSupported
                ? "Sandbox · không hợp pháp"
                : IsDebugDraft ? "Xinvoice · nháp chưa phát hành" : "Xinvoice · chứng từ cũ", ct);

            var rawItems = await _operations.ReconciliationAsync(from, through, ct).ConfigureAwait(false);
            var rawCorrections = await _operations.CorrectionsAsync(ct).ConfigureAwait(false);

            await PaidOrderCount.SetAsync(rawItems.Count, ct);
            await IssuedCount.SetAsync(rawItems.Count(x => x.State == EInvoiceState.Issued), ct);
            await NeedsAttentionCount.SetAsync(rawItems.Count(x => x.NeedsAttention), ct);

            await Items.UpdateAsync(_ => rawItems.Select(item =>
            {
                var stateLabel = item.CustomerDeclined
                    ? "Khách từ chối"
                    : item.ProviderTrackingCode.StartsWith("DRAFT:", StringComparison.Ordinal)
                        ? "Nháp · chưa phát hành"
                        : StateLabel(item.State);
                var canReconcile = item.State != EInvoiceState.Issued && !item.CustomerDeclined;
                var actionLabel = item.State is null
                    ? (IsDebugDraft && !_correctionSupported ? "Tạo nháp" : "Phát hành")
                    : "Kiểm tra";
                return new EInvoiceReconciliationRow(
                    item.OrderCode,
                    item.PaidAt.ToLocalTime().ToString("dd/MM HH:mm", CultureInfo.InvariantCulture),
                    stateLabel,
                    item.State == EInvoiceState.Issued,
                    canReconcile,
                    actionLabel,
                    string.IsNullOrWhiteSpace(item.ProviderTrackingCode) ? "—" : Mask(item.ProviderTrackingCode),
                    string.IsNullOrWhiteSpace(item.InvoiceNumber) ? "—" : item.InvoiceNumber,
                    Money.Format(item.PaidTotal),
                    item.OpenCorrections == 0 ? "—" : $"{item.OpenCorrections} đang chờ",
                    item.SafeError);
            }).ToImmutableList(), ct);

            await Corrections.UpdateAsync(_ => rawCorrections.Select(row => new EInvoiceCorrectionWorkRow(
                row.Id,
                row.OrderCode,
                row.FinancialCorrectionId,
                row.Reason,
                Money.Format(row.Amount),
                CorrectionStateLabel(row.State),
                string.IsNullOrWhiteSpace(row.InvoiceNumber) ? "—" : row.InvoiceNumber,
                row.SafeError,
                _correctionSupported && row.State != EInvoiceCorrectionState.Completed,
                row.Kind.HasValue,
                row)).ToImmutableList(), ct);

            await FeedbackIsError.SetAsync(false, ct);
        }
        catch (Exception ex)
        {
            await FeedbackIsError.SetAsync(true, ct);
            await FeedbackMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    public async ValueTask ReconcileOrderAsync(EInvoiceReconciliationRow row, CancellationToken ct = default)
    {
        try
        {
            var result = await _operations.ReconcileAsync(row.OrderCode, ct).ConfigureAwait(false);
            await LoadAsync(ct);
            await FeedbackIsError.SetAsync(result.InvoiceRequest?.State is EInvoiceState.Failed or EInvoiceState.Unknown, ct);
            await FeedbackMessage.UpdateAsync(_ => result.InvoiceStatus, ct);
        }
        catch (Exception ex)
        {
            await FeedbackIsError.SetAsync(true, ct);
            await FeedbackMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask BeginCorrectionAsync(EInvoiceCorrectionWorkRow row, EInvoiceCorrectionKind kind, CancellationToken ct = default)
    {
        _selectedCorrection = row.Work;
        _selectedCorrectionKind = kind;
        var kindText = kind == EInvoiceCorrectionKind.Adjustment ? "Điều chỉnh giảm" : "Thay thế toàn bộ";
        await ConfirmSummary.UpdateAsync(_ => $"{row.OrderCode} · {row.AmountFormatted} · {kindText}", ct);
        await ConfirmReason.UpdateAsync(_ => $"Lý do: {row.Reason}", ct);
        await ConfirmButtonText.UpdateAsync(_ => kind == EInvoiceCorrectionKind.Adjustment ? "Gửi điều chỉnh" : "Gửi thay thế", ct);
        await IsConfirmOpen.SetAsync(true, ct);
    }

    public async ValueTask RetryCorrectionAsync(EInvoiceCorrectionWorkRow row, CancellationToken ct = default)
    {
        if (row.Work.Kind is { } kind)
            await ProcessCorrectionCoreAsync(row.Work, kind, ct);
    }

    public async ValueTask ConfirmCorrectionAsync(CancellationToken ct = default)
    {
        if (_selectedCorrection is null || !_correctionSupported) return;
        await ProcessCorrectionCoreAsync(_selectedCorrection, _selectedCorrectionKind, ct);
    }

    public async ValueTask CloseConfirmAsync(CancellationToken ct = default)
    {
        _selectedCorrection = null;
        await IsConfirmOpen.SetAsync(false, ct);
    }

    private async Task ProcessCorrectionCoreAsync(EInvoiceCorrectionWork work, EInvoiceCorrectionKind kind, CancellationToken ct)
    {
        try
        {
            var result = await _operations.ProcessCorrectionAsync(work.Id, kind, ct).ConfigureAwait(false);
            _selectedCorrection = null;
            await IsConfirmOpen.SetAsync(false, ct);
            await LoadAsync(ct);
            await FeedbackIsError.SetAsync(result.State is EInvoiceCorrectionState.Failed or EInvoiceCorrectionState.Unknown, ct);
            await FeedbackMessage.UpdateAsync(_ => $"{work.OrderCode}: {CorrectionStateLabel(result.State)}", ct);
        }
        catch (Exception ex)
        {
            await FeedbackIsError.SetAsync(true, ct);
            await FeedbackMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private static string StateLabel(EInvoiceState? state) => state switch
    {
        null => "Chưa yêu cầu",
        EInvoiceState.Queued => "Đang chờ",
        EInvoiceState.Submitting => "Provider đang xử lý",
        EInvoiceState.Issued => "Đã phát hành",
        EInvoiceState.Failed => "Lỗi",
        EInvoiceState.Unknown => "Chưa rõ",
        _ => "Chưa yêu cầu"
    };

    private static string CorrectionStateLabel(EInvoiceCorrectionState state) => state switch
    {
        EInvoiceCorrectionState.PendingChoice => "Chờ chọn nghiệp vụ",
        EInvoiceCorrectionState.Submitting => "Provider đang xử lý",
        EInvoiceCorrectionState.Completed => "Hoàn tất",
        EInvoiceCorrectionState.Failed => "Lỗi",
        _ => "Chưa rõ"
    };

    private static string Mask(string value) => value.Length <= 8 ? "***" : "***" + value[^8..];
}
