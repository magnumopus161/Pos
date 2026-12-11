using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record BranchStoreRow(
    string StoreName,
    string StoreKey,
    string OrganizationName,
    string PeriodText,
    string GrossRevenueFormatted,
    string TaxTotalFormatted,
    int OrderCount,
    string ExpectedCashFormatted);

public sealed partial record BranchProductRow(
    string Name,
    string SummaryText);

[ReactiveBindable]
public sealed partial class BranchReportsModel
{
    private readonly IBranchReportService _branchReporting;
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;

    public BranchReportsModel(IBranchReportService branchReporting, IPosSession auth, ISettingsStore settings)
    {
        _branchReporting = branchReporting ?? throw new ArgumentNullException(nameof(branchReporting));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<bool> CanImport => State<bool>.Value(this, () => false);
    public IState<bool> HasAggregate => State<bool>.Value(this, () => false);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    public IState<string> FromDateInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> ThroughDateInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> DestinationInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ImportPathsInput => State<string>.Value(this, () => string.Empty);

    // Aggregate KPIs
    public IState<int> StoreCount => State<int>.Value(this, () => 0);
    public IState<string> GrossRevenueFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<string> NetRevenueFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<int> OrderCount => State<int>.Value(this, () => 0);
    public IState<string> TaxTotalFormatted => State<string>.Value(this, () => Money.Format(0m));
    public IState<string> DuplicateWarning => State<string>.Value(this, () => string.Empty);
    public IState<string> RejectedWarning => State<string>.Value(this, () => string.Empty);

    [Value] public IState<IImmutableList<BranchStoreRow>> Stores => State.Value(this, () => (IImmutableList<BranchStoreRow>)ImmutableList<BranchStoreRow>.Empty);
    [Value] public IState<IImmutableList<BranchProductRow>> TopProducts => State.Value(this, () => (IImmutableList<BranchProductRow>)ImmutableList<BranchProductRow>.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(toggles.BranchReportsEnabled && toggles.ReportsEnabled, ct);
        await CanImport.SetAsync(_auth.HasPermission(PosPermission.DataImportManage), ct);
    }

    public async ValueTask ExportAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            DateOnly from = default, through = default;
            if (!DateOnly.TryParseExact(await FromDateInput, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out from)
                || !DateOnly.TryParseExact(await ThroughDateInput, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out through))
                throw new InvalidOperationException("Ngày báo cáo phải có định dạng yyyy-MM-dd.");

            var dest = await DestinationInput ?? string.Empty;
            var path = await _branchReporting.ExportAsync(from, through, string.IsNullOrWhiteSpace(dest) ? null : dest, ct).ConfigureAwait(false);
            await FeedbackIsError.SetAsync(false, ct);
            await FeedbackMessage.UpdateAsync(_ => $"Đã xuất báo cáo chi nhánh: {path}", ct);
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

    public async ValueTask ImportFromTextPathsAsync(CancellationToken ct = default)
    {
        var raw = await ImportPathsInput ?? string.Empty;
        var paths = raw.Split(['\r', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        await ImportFilesAsync(paths, ct);
    }

    public async ValueTask ImportFilesAsync(IReadOnlyList<string> filePaths, CancellationToken ct = default)
    {
        if (await IsBusy || filePaths.Count == 0) return;
        await IsBusy.SetAsync(true, ct);
        await FeedbackMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var aggregate = await _branchReporting.ImportAsync(filePaths, ct).ConfigureAwait(false);
            await HasAggregate.SetAsync(true, ct);
            await StoreCount.SetAsync(aggregate.Stores.Count, ct);
            await GrossRevenueFormatted.UpdateAsync(_ => Money.Format(aggregate.GrossRevenue), ct);
            await NetRevenueFormatted.UpdateAsync(_ => Money.Format(aggregate.NetRevenue), ct);
            await OrderCount.SetAsync(aggregate.OrderCount, ct);
            await TaxTotalFormatted.UpdateAsync(_ => Money.Format(aggregate.TaxTotal), ct);

            await DuplicateWarning.UpdateAsync(_ => aggregate.DuplicateExportIds.Count == 0
                ? string.Empty
                : $"{aggregate.DuplicateExportIds.Count} file trùng export ID hoặc cùng chi nhánh/kỳ đã được bỏ qua để tránh cộng trùng doanh thu.", ct);
            await RejectedWarning.UpdateAsync(_ => aggregate.RejectedFiles.Count == 0
                ? string.Empty
                : string.Join(" · ", aggregate.RejectedFiles), ct);

            await Stores.UpdateAsync(_ => aggregate.Stores.Select(s => new BranchStoreRow(
                s.StoreName,
                s.StoreKey,
                s.OrganizationName,
                $"{s.PeriodStart:dd/MM} – {s.PeriodEnd:dd/MM/yyyy}",
                Money.Format(s.GrossRevenue),
                Money.Format(s.TaxTotal),
                s.OrderCount,
                Money.Format(s.ExpectedCash))).ToImmutableList(), ct);

            await TopProducts.UpdateAsync(_ => aggregate.TopProducts.Select(p => new BranchProductRow(
                p.Name,
                $"{p.Quantity} · {Money.Format(p.Revenue)}")).ToImmutableList(), ct);

            var hasError = aggregate.Stores.Count == 0 && aggregate.RejectedFiles.Count > 0;
            await FeedbackIsError.SetAsync(hasError, ct);
            await FeedbackMessage.UpdateAsync(_ => aggregate.Stores.Count == 0
                ? "Không có file hợp lệ để tổng hợp."
                : $"Đã tổng hợp {aggregate.Stores.Count} chi nhánh từ {aggregate.Stores.Count + aggregate.DuplicateExportIds.Count} file.", ct);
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
}
