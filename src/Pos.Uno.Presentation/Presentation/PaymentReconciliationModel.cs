using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record PaymentReconciliationRow(
    string Id,
    string StatusLabel,
    bool IsDiscrepancy,
    string OrderDisplay,
    string ProviderReference,
    string ExpectedAmountFormatted,
    string ProviderAmountFormatted,
    string TransactionsDisplay,
    bool IsResolved,
    string ResolutionLabel,
    string ResolutionReason,
    string ResolvedByMeta,
    bool CanResolve,
    PaymentReconciliationEntry Entry);

[ReactiveBindable]
public sealed partial class PaymentReconciliationModel
{
    private readonly IPaymentReconciliationService _reconciliation;
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;

    private PaymentReconciliationSummary? _summary;
    private PaymentReconciliationEntry? _selected;

    public PaymentReconciliationModel(IPaymentReconciliationService reconciliation, IPosSession auth, ISettingsStore settings)
    {
        _reconciliation = reconciliation ?? throw new ArgumentNullException(nameof(reconciliation));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<bool> HasSummary => State<bool>.Value(this, () => false);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    public IState<string> DateInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> StatusFilterInput => State<string>.Value(this, () => "all");
    public IState<string> ResolutionFilterInput => State<string>.Value(this, () => "all");

    // Summary metrics
    public IState<string> SummaryTitle => State<string>.Value(this, () => "Kết quả đối soát");
    public IState<string> SummarySubtitle => State<string>.Value(this, () => string.Empty);
    public IState<string> ExpectedTotalFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<string> ProviderTotalFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<int> MatchedCount => State<int>.Value(this, () => 0);
    public IState<int> DiscrepancyCount => State<int>.Value(this, () => 0);

    [Value] public IState<IImmutableList<PaymentReconciliationRow>> Entries => State.Value(this, () => (IImmutableList<PaymentReconciliationRow>)ImmutableList<PaymentReconciliationRow>.Empty);

    // Resolve dialog
    public IState<bool> IsResolveOpen => State<bool>.Value(this, () => false);
    public IState<string> ResolveTargetSummary => State<string>.Value(this, () => string.Empty);
    public IState<string> ResolveKindInput => State<string>.Value(this, () => nameof(PaymentReconciliationResolution.Investigated));
    public IState<string> ResolveReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ResolveError => State<string>.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(toggles.PaymentReconciliationEnabled, ct);
        await LoadLatestAsync(ct);
    }

    public async ValueTask LoadLatestAsync(CancellationToken ct = default)
    {
        try
        {
            var date = SelectedDate(await DateInput);
            _summary = await _reconciliation.LatestAsync(date, ct).ConfigureAwait(false);
            await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
            await RefreshViewAsync(ct);
        }
        catch (Exception ex)
        {
            await FeedbackIsError.SetAsync(true, ct);
            await FeedbackMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask RefreshFromProviderAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var date = SelectedDate(await DateInput);
            _summary = await _reconciliation.RefreshAsync(date, ct).ConfigureAwait(false);
            await RefreshViewAsync(ct);
            await FeedbackIsError.SetAsync(false, ct);
            await FeedbackMessage.UpdateAsync(_ => $"Đã đối soát {_summary.Entries.Count} dòng từ {_summary.Provider}.", ct);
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

    public async ValueTask ApplyFiltersAsync(string statusFilter, string resolutionFilter, CancellationToken ct = default)
    {
        await StatusFilterInput.UpdateAsync(_ => string.IsNullOrWhiteSpace(statusFilter) ? "all" : statusFilter, ct);
        await ResolutionFilterInput.UpdateAsync(_ => string.IsNullOrWhiteSpace(resolutionFilter) ? "all" : resolutionFilter, ct);
        await RefreshViewAsync(ct);
    }

    public async ValueTask ClearFiltersAsync(CancellationToken ct = default)
        => await ApplyFiltersAsync("all", "all", ct);

    public async ValueTask BeginResolveAsync(PaymentReconciliationRow row, CancellationToken ct = default)
    {
        _selected = row.Entry;
        await ResolveTargetSummary.UpdateAsync(_ =>
            $"{row.StatusLabel} · {(row.Entry.OrderCode.Length == 0 ? row.Entry.ProviderReference : row.Entry.OrderCode)} · POS {row.ExpectedAmountFormatted} / Provider {row.ProviderAmountFormatted}", ct);
        await ResolveKindInput.UpdateAsync(_ => nameof(PaymentReconciliationResolution.Investigated), ct);
        await ResolveReasonInput.UpdateAsync(_ => string.Empty, ct);
        await ResolveError.UpdateAsync(_ => string.Empty, ct);
        await IsResolveOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseResolveAsync(CancellationToken ct = default)
    {
        _selected = null;
        await IsResolveOpen.SetAsync(false, ct);
    }

    public async ValueTask ResolveAsync(CancellationToken ct = default)
    {
        if (_selected is null) return;
        await ResolveError.UpdateAsync(_ => string.Empty, ct);
        try
        {
            if (!Enum.TryParse<PaymentReconciliationResolution>(await ResolveKindInput, out var resolution))
                throw new InvalidOperationException("Kết quả xử lý không hợp lệ.");

            await _reconciliation.ResolveAsync(_selected.Id, resolution, await ResolveReasonInput ?? string.Empty, ct).ConfigureAwait(false);
            _selected = null;
            await IsResolveOpen.SetAsync(false, ct);
            _summary = await _reconciliation.LatestAsync(SelectedDate(await DateInput), ct).ConfigureAwait(false);
            await RefreshViewAsync(ct);
            await FeedbackIsError.SetAsync(false, ct);
            await FeedbackMessage.UpdateAsync(_ => "Đã lưu audit xử lý sai lệch.", ct);
        }
        catch (Exception ex)
        {
            await ResolveError.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task RefreshViewAsync(CancellationToken ct)
    {
        if (_summary is null)
        {
            await HasSummary.SetAsync(false, ct);
            await Entries.UpdateAsync(_ => ImmutableList<PaymentReconciliationRow>.Empty, ct);
            return;
        }

        await HasSummary.SetAsync(true, ct);
        await ExpectedTotalFormatted.UpdateAsync(_ => Money.Format(_summary.ExpectedTotal), ct);
        await ProviderTotalFormatted.UpdateAsync(_ => Money.Format(_summary.ProviderTotal), ct);
        await MatchedCount.SetAsync(_summary.MatchedCount, ct);
        await DiscrepancyCount.SetAsync(_summary.DiscrepancyCount, ct);
        await SummaryTitle.UpdateAsync(_ => $"Kết quả {_summary.Provider} · {_summary.BusinessDate:dd/MM/yyyy}", ct);

        var statusFilter = await StatusFilterInput ?? "all";
        var resFilter = await ResolutionFilterInput ?? "all";
        var canResolvePerm = _auth.HasPermission(PosPermission.PaymentReconciliationResolve);

        var visible = _summary.Entries
            .Where(x => statusFilter == "all" || x.Status.ToString() == statusFilter)
            .Where(x => resFilter == "all" || (resFilter == "open" ? x.Resolution == PaymentReconciliationResolution.None : x.Resolution != PaymentReconciliationResolution.None))
            .ToList();

        await SummarySubtitle.UpdateAsync(_ => $"Cập nhật lúc {_summary.CreatedAt.ToLocalTime():HH:mm:ss} · {visible.Count} dòng", ct);

        await Entries.UpdateAsync(_ => visible.Select(row => new PaymentReconciliationRow(
            row.Id,
            StatusLabel(row.Status),
            row.Status != PaymentReconciliationStatus.Matched,
            row.OrderCode.Length == 0 ? "Không có đơn POS" : row.OrderCode,
            row.ProviderReference,
            Money.Format(row.ExpectedAmount),
            Money.Format(row.ProviderAmount),
            row.ProviderTransactionIds.Count == 0 ? "—" : string.Join(", ", row.ProviderTransactionIds.Select(MaskId)),
            row.Resolution != PaymentReconciliationResolution.None,
            row.Resolution == PaymentReconciliationResolution.None ? "Chưa xử lý" : ResolutionLabel(row.Resolution),
            row.ResolutionReason,
            row.Resolution == PaymentReconciliationResolution.None ? string.Empty : $"{row.ResolvedBy} · {row.ResolvedAt?.ToLocalTime():dd/MM HH:mm}",
            row.Status != PaymentReconciliationStatus.Matched && canResolvePerm,
            row)).ToImmutableList(), ct);
    }

    private static DateOnly SelectedDate(string? text)
        => DateOnly.TryParse(text, CultureInfo.InvariantCulture, out var d) ? d : DateOnly.FromDateTime(DateTime.Today);

    private static string StatusLabel(PaymentReconciliationStatus value) => value switch
    {
        PaymentReconciliationStatus.Matched => "Khớp",
        PaymentReconciliationStatus.Missing => "Thiếu dữ liệu PayOS",
        PaymentReconciliationStatus.AmountMismatch => "Lệch số tiền",
        PaymentReconciliationStatus.Duplicate => "Trùng giao dịch",
        _ => "Không có giao dịch POS"
    };

    private static string ResolutionLabel(PaymentReconciliationResolution value) => value == PaymentReconciliationResolution.AcceptedException ? "Chấp nhận ngoại lệ" : "Đã điều tra";
    private static string MaskId(string value) => value.Length <= 6 ? "***" : $"***{value[^6..]}";
}
