using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record HistoryChoiceItem(string Value, string Label);

public sealed partial record HistoryShiftReportRow(
    string Id,
    string ShiftDisplayName,
    string CashierName,
    string BusinessDateText,
    string ClosedAtText,
    string NetRevenueFormatted,
    string SystemCashFormatted,
    string ActualCashFormatted,
    string CashDifferenceLabel,
    bool IsMatched,
    string Note,
    string PaymentCashFormatted,
    string PaymentQrFormatted,
    string PaymentCardFormatted,
    string PaymentOtherFormatted,
    CloseShiftReport Report);

public sealed partial record HistoryOrderRow(
    string Code,
    string PlacedAtText,
    string CashierLabel,
    string SessionLabel,
    string ItemsSummary,
    int ItemCount,
    string TotalFormatted,
    string CorrectionNotice,
    string PrintStatus,
    string InvoiceStatus,
    string StatusLabel,
    bool IsCancelled,
    bool IsRefunded,
    bool IsHighTotal,
    Order Order);

[ReactiveBindable]
public sealed partial class TransactionHistoryModel
{
    public const int PageSize = 10;

    private readonly IOrderStore _store;
    private readonly IWorkSessionReportStore _workSessions;
    private readonly ICloseShiftService? _closeShifts;
    private readonly IFinancialCorrectionService? _corrections;
    private readonly IReceiptCompletionService? _completion;

    private DateOnly _date = DateOnly.FromDateTime(DateTime.Now);
    private string _search = string.Empty;
    private string _statusFilter = "all";
    private string _shiftFilter = "all";
    private string _cashierFilter = "all";
    private int _page = 1;

    private IReadOnlyList<Order> _orders = [];
    private IReadOnlyList<WorkSessionReport> _sessions = [];
    private IReadOnlyList<CloseShiftReport> _shiftReports = [];
    private IReadOnlyList<FinancialCorrection> _financialCorrections = [];
    private Dictionary<string, OrderCompletionResult> _completionStatuses = new(StringComparer.Ordinal);

    public TransactionHistoryModel(
        IOrderStore store,
        IWorkSessionReportStore workSessions,
        ICloseShiftService? closeShifts = null,
        IFinancialCorrectionService? corrections = null,
        IReceiptCompletionService? completion = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _workSessions = workSessions ?? throw new ArgumentNullException(nameof(workSessions));
        _closeShifts = closeShifts;
        _corrections = corrections;
        _completion = completion;
    }

    public IState<DateTimeOffset> SelectedDate => State.Value(this, () => new DateTimeOffset(_date.ToDateTime(TimeOnly.MinValue)));
    public IState<string> DateLabel => State.Value(this, () => FormatDateLabel(_date));
    public IState<bool> CanShiftNext => State.Value(this, () => false);

    public IState<string> SearchQuery => State.Value(this, () => string.Empty);
    public IState<string> StatusFilter => State.Value(this, () => "all");
    public IState<string> ShiftFilter => State.Value(this, () => "all");
    public IState<string> CashierFilter => State.Value(this, () => "all");

    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> HasShiftReports => State.Value(this, () => false);
    public IState<bool> HasVisibleOrders => State.Value(this, () => false);
    public IState<bool> HasFilters => State.Value(this, () => false);
    public IState<string> EmptyMessage => State.Value(this, () => "Chưa có giao dịch nào trong ngày này.");
    public IState<string> RevenueFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> OpeningCashFormatted => State.Value(this, () => Money.Format(0m));
    public IState<int> VisibleOrderCount => State.Value(this, () => 0);
    public IState<int> CurrentPage => State.Value(this, () => 1);
    public IState<int> TotalPages => State.Value(this, () => 1);
    public IState<bool> CanGoPrevious => State.Value(this, () => false);
    public IState<bool> CanGoNext => State.Value(this, () => false);
    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);

    [Value]
    public IState<IImmutableList<HistoryChoiceItem>> CashierChoices => State.Value(this, () => (IImmutableList<HistoryChoiceItem>)ImmutableList.Create(new HistoryChoiceItem("all", "Tất cả thu ngân")));

    [Value]
    public IState<IImmutableList<HistoryShiftReportRow>> VisibleShiftReports => State.Value(this, () => (IImmutableList<HistoryShiftReportRow>)ImmutableList<HistoryShiftReportRow>.Empty);

    [Value]
    public IState<IImmutableList<HistoryOrderRow>> PagedOrders => State.Value(this, () => (IImmutableList<HistoryOrderRow>)ImmutableList<HistoryOrderRow>.Empty);

    public ValueTask InitializeAsync(CancellationToken ct = default) => LoadAsync(ct);

    public async ValueTask LoadAsync(CancellationToken ct = default)
    {
        await IsLoading.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            _sessions = await _workSessions.ByBusinessDateAsync(_date);
            var sessionIds = _sessions.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
            var currentDayOrders = await _store.ByDateAsync(_date);
            var overnightOrders = (await _store.ByDateAsync(_date.AddDays(1)))
                .Where(order => !string.IsNullOrWhiteSpace(order.WorkSessionId) && sessionIds.Contains(order.WorkSessionId));
            _orders = currentDayOrders
                .Concat(overnightOrders)
                .DistinctBy(order => order.Code)
                .OrderByDescending(order => order.PlacedAt)
                .ToList();

            _shiftReports = _closeShifts is null ? [] : await _closeShifts.ReportsByDateAsync(_date, ct);
            _financialCorrections = _corrections is null ? [] : await _corrections.SearchAsync(_date, _date, ct);
            _completionStatuses = new Dictionary<string, OrderCompletionResult>(StringComparer.Ordinal);
            if (_completion is not null)
            {
                foreach (var order in _orders)
                    _completionStatuses[order.Code] = await _completion.StatusAsync(order, ct);
            }

            if (_cashierFilter != "all" && _sessions.All(s => s.UserId != _cashierFilter))
            {
                _cashierFilter = "all";
                await CashierFilter.UpdateAsync(_ => "all", ct);
            }

            await UpdateProjectionAsync(ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsLoading.SetAsync(false, ct);
        }
    }

    public async ValueTask PreviousDayAsync(CancellationToken ct = default)
        => await ShiftDayInternalAsync(-1, ct);

    public async ValueTask NextDayAsync(CancellationToken ct = default)
        => await ShiftDayInternalAsync(1, ct);

    public async ValueTask SelectDateAsync(DateTimeOffset date, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var next = DateOnly.FromDateTime(date.Date);
        if (next > today) next = today;
        _date = next;
        _page = 1;
        await LoadAsync(ct);
    }

    public async ValueTask SetSearchQueryAsync(string query, CancellationToken ct = default)
    {
        _search = query;
        _page = 1;
        await SearchQuery.UpdateAsync(_ => _search, ct);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask SetStatusFilterAsync(string value, CancellationToken ct = default)
    {
        _statusFilter = string.IsNullOrWhiteSpace(value) ? "all" : value;
        _page = 1;
        await StatusFilter.UpdateAsync(_ => _statusFilter, ct);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask SetShiftFilterAsync(string value, CancellationToken ct = default)
    {
        _shiftFilter = string.IsNullOrWhiteSpace(value) ? "all" : value;
        _page = 1;
        await ShiftFilter.UpdateAsync(_ => _shiftFilter, ct);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask SetCashierFilterAsync(string value, CancellationToken ct = default)
    {
        _cashierFilter = string.IsNullOrWhiteSpace(value) ? "all" : value;
        _page = 1;
        await CashierFilter.UpdateAsync(_ => _cashierFilter, ct);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask ClearFiltersAsync(CancellationToken ct = default)
    {
        _search = string.Empty;
        _statusFilter = "all";
        _shiftFilter = "all";
        _cashierFilter = "all";
        _page = 1;
        await SearchQuery.UpdateAsync(_ => string.Empty, ct);
        await StatusFilter.UpdateAsync(_ => "all", ct);
        await ShiftFilter.UpdateAsync(_ => "all", ct);
        await CashierFilter.UpdateAsync(_ => "all", ct);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask PreviousPageAsync(CancellationToken ct = default)
    {
        _page = Math.Max(1, _page - 1);
        await UpdateProjectionAsync(ct);
    }

    public async ValueTask NextPageAsync(CancellationToken ct = default)
    {
        _page++;
        await UpdateProjectionAsync(ct);
    }

    public string BuildOrdersCsvContent()
    {
        var visible = ComputeVisibleOrders();
        var rows = new List<string> { "Mã đơn,Thời gian,Thu ngân,Ca,Tiền đầu ca,Số lượng,Tổng tiền,Trạng thái" };
        rows.AddRange(visible.Select(order =>
        {
            var session = SessionFor(order);
            return string.Join(",",
                Csv(order.Code),
                Csv(order.PlacedAt.ToString("dd/MM/yyyy HH:mm")),
                Csv(CashierLabel(order)),
                Csv(session is null ? "Dữ liệu cũ" : session.ShiftDisplayName),
                session?.OpeningCash.ToString(CultureInfo.InvariantCulture) ?? "",
                order.ItemCount.ToString(CultureInfo.InvariantCulture),
                order.Total.ToString("0.##", CultureInfo.InvariantCulture),
                Csv(StatusLabel(order.Status)));
        }));

        return "\uFEFF" + string.Join("\r\n", rows);
    }

    public static string BuildShiftReportCsvContent(CloseShiftReport report)
    {
        var rows = new List<string>
        {
            "BÁO CÁO KẾT CA",
            $"Thu ngân,{Csv(report.CashierName)}",
            $"Ngày,{report.BusinessDate:dd/MM/yyyy}",
            $"Ca,{Csv(report.ShiftDisplayName)}",
            $"Mở ca,{report.OpenedAt:dd/MM/yyyy HH:mm}",
            $"Đóng ca,{report.ClosedAt:dd/MM/yyyy HH:mm}",
            $"Người đóng,{Csv(report.ClosedByName)}",
            $"Doanh thu,{report.NetRevenue}",
            $"Tiền đầu ca,{report.OpeningCash}",
            $"Tiền mặt hệ thống,{report.SystemCash}",
            $"Tiền mặt thực tế,{report.ActualCash}",
            $"Chênh lệch,{report.CashDifference}",
            $"Ghi chú,{Csv(report.Note)}",
            "",
            "Mã đơn,Thời gian,Tổng tiền,Tham chiếu"
        };
        rows.AddRange(report.Lines.Select(line => string.Join(",",
            Csv(line.OrderCode),
            Csv(line.PaidAt.ToString("dd/MM/yyyy HH:mm")),
            line.Total.ToString("0.##", CultureInfo.InvariantCulture),
            Csv(line.SafeReference))));
        return "\uFEFF" + string.Join("\r\n", rows);
    }

    private async ValueTask ShiftDayInternalAsync(int days, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var next = _date.AddDays(days);
        if (next > today) return;
        _date = next;
        _page = 1;
        await LoadAsync(ct);
    }

    private async ValueTask UpdateProjectionAsync(CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        await SelectedDate.SetAsync(new DateTimeOffset(_date.ToDateTime(TimeOnly.MinValue)), ct);
        await DateLabel.UpdateAsync(_ => FormatDateLabel(_date), ct);
        await CanShiftNext.SetAsync(_date < today, ct);

        var cashiers = new[] { new HistoryChoiceItem("all", "Tất cả thu ngân") }
            .Concat(_sessions.GroupBy(x => x.UserId)
                .Select(g => new HistoryChoiceItem(g.Key, g.First().DisplayName))
                .OrderBy(x => x.Label, StringComparer.OrdinalIgnoreCase))
            .ToImmutableList();
        await CashierChoices.UpdateAsync(_ => cashiers, ct);

        var visibleReports = _shiftReports
            .Where(MatchesShiftReportFilters)
            .Select(r => new HistoryShiftReportRow(
                r.Id,
                r.ShiftDisplayName,
                r.CashierName,
                r.BusinessDate.ToString("dd/MM/yyyy"),
                r.ClosedAt.ToString("dd/MM/yyyy HH:mm"),
                Money.Format(r.NetRevenue),
                Money.Format(r.SystemCash),
                Money.Format(r.ActualCash),
                ShiftDifferenceLabel(r.CashDifference),
                r.CashDifference == 0,
                r.Note,
                Money.Format(r.PaymentTotals.Cash),
                Money.Format(r.PaymentTotals.QrTransfer),
                Money.Format(r.PaymentTotals.Card),
                Money.Format(r.PaymentTotals.Other),
                r))
            .ToImmutableList();
        await VisibleShiftReports.UpdateAsync(_ => visibleReports, ct);
        await HasShiftReports.SetAsync(visibleReports.Count > 0, ct);

        var visibleOrders = ComputeVisibleOrders();
        var hasFilters = !string.IsNullOrWhiteSpace(_search) || _statusFilter != "all" || _shiftFilter != "all" || _cashierFilter != "all";
        var totalPages = Math.Max(1, (int)Math.Ceiling(visibleOrders.Count / (double)PageSize));
        _page = Math.Clamp(_page, 1, totalPages);

        var pagedRows = visibleOrders
            .Skip((_page - 1) * PageSize)
            .Take(PageSize)
            .Select(ToOrderRow)
            .ToImmutableList();

        var revenue = _orders.Where(o => o.Status != OrderStatus.Cancelled).Sum(o => o.Total) - _financialCorrections.Sum(x => x.Amount);
        var openingCash = _sessions.Where(MatchesSessionFilters).Sum(s => s.OpeningCash);

        await HasFilters.SetAsync(hasFilters, ct);
        await EmptyMessage.UpdateAsync(_ => hasFilters
            ? "Không có giao dịch nào khớp nội dung tìm kiếm và bộ lọc."
            : "Chưa có giao dịch nào trong ngày này.", ct);
        await RevenueFormatted.UpdateAsync(_ => Money.Format(revenue), ct);
        await OpeningCashFormatted.UpdateAsync(_ => Money.Format(openingCash), ct);
        await VisibleOrderCount.SetAsync(visibleOrders.Count, ct);
        await HasVisibleOrders.SetAsync(visibleOrders.Count > 0, ct);
        await CurrentPage.SetAsync(_page, ct);
        await TotalPages.SetAsync(totalPages, ct);
        await CanGoPrevious.SetAsync(_page > 1, ct);
        await CanGoNext.SetAsync(_page < totalPages, ct);
        await PagedOrders.UpdateAsync(_ => pagedRows, ct);
    }

    private HistoryOrderRow ToOrderRow(Order order)
    {
        var correctionTotal = _financialCorrections.Where(x => x.OrderCode == order.Code).Sum(x => x.Amount);
        _completionStatuses.TryGetValue(order.Code, out var completion);
        var printStatus = completion?.PrintJob is null ? string.Empty : completion.PrintStatus;
        var invoiceStatus = completion?.InvoiceRequest is null ? string.Empty : completion.InvoiceStatus;

        return new HistoryOrderRow(
            order.Code,
            order.PlacedAt.ToString("dd/MM HH:mm"),
            CashierLabel(order),
            SessionLabel(order),
            string.Join(", ", order.Items.Select(i => i.Name)),
            order.ItemCount,
            Money.Format(order.Total),
            correctionTotal > 0m ? $"Đã điều chỉnh −{Money.Format(correctionTotal)}" : string.Empty,
            printStatus,
            invoiceStatus,
            StatusLabel(order.Status),
            order.Status == OrderStatus.Cancelled,
            order.Status == OrderStatus.Refunded,
            order.Total >= 1_000_000m && order.Status != OrderStatus.Cancelled,
            order);
    }

    private List<Order> ComputeVisibleOrders()
        => _orders.Where(MatchesStatus).Where(MatchesShift).Where(MatchesCashier).Where(MatchesSearch).ToList();

    private bool MatchesSearch(Order order)
    {
        var query = _search.Trim();
        return query.Length == 0
            || order.Code.Contains(query, StringComparison.OrdinalIgnoreCase)
            || order.CashierName.Contains(query, StringComparison.OrdinalIgnoreCase)
            || order.Customer.Contains(query, StringComparison.OrdinalIgnoreCase)
            || order.Items.Any(item => item.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private bool MatchesStatus(Order order) => _statusFilter switch
    {
        "paid" => order.Status == OrderStatus.Paid,
        "cancelled" => order.Status == OrderStatus.Cancelled,
        "refunded" => order.Status == OrderStatus.Refunded,
        _ => true
    };

    private bool MatchesShift(Order order)
    {
        if (_shiftFilter == "all") return true;
        var session = SessionFor(order);
        return session is not null && ShiftValue(session.Shift) == _shiftFilter;
    }

    private bool MatchesCashier(Order order)
    {
        if (_cashierFilter == "all") return true;
        var session = SessionFor(order);
        return session?.UserId == _cashierFilter;
    }

    private bool MatchesSessionFilters(WorkSessionReport session) =>
        (_shiftFilter == "all" || ShiftValue(session.Shift) == _shiftFilter) &&
        (_cashierFilter == "all" || session.UserId == _cashierFilter);

    private bool MatchesShiftReportFilters(CloseShiftReport report) =>
        (_shiftFilter == "all" || ShiftValue(report.Shift) == _shiftFilter) &&
        (_cashierFilter == "all" || report.CashierId == _cashierFilter);

    private WorkSessionReport? SessionFor(Order order) => string.IsNullOrWhiteSpace(order.WorkSessionId)
        ? null
        : _sessions.FirstOrDefault(s => s.Id == order.WorkSessionId);

    private string CashierLabel(Order order)
    {
        var session = SessionFor(order);
        if (session is not null) return session.DisplayName;
        return string.IsNullOrWhiteSpace(order.CashierName) ? "Dữ liệu cũ" : order.CashierName;
    }

    private string SessionLabel(Order order)
    {
        var session = SessionFor(order);
        return session is null
            ? "Không có dữ liệu ca"
            : $"{session.ShiftDisplayName} · Đầu ca {Money.Format(session.OpeningCash)}";
    }

    private static string ShiftValue(WorkShift shift) => shift switch
    {
        WorkShift.Morning => "morning",
        WorkShift.Afternoon => "afternoon",
        _ => "evening"
    };

    private static string FormatDateLabel(DateOnly date)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        return date == today ? $"Hôm nay · {date:dd/MM/yyyy}" : date.ToString("dd/MM/yyyy");
    }

    private static string ShiftDifferenceLabel(long difference) => difference == 0
        ? "Khớp"
        : difference < 0 ? $"Thiếu {Money.Format(Math.Abs(difference))}" : $"Thừa {Money.Format(difference)}";

    private static string StatusLabel(OrderStatus status) => status switch
    {
        OrderStatus.Cancelled => "Đã hủy",
        OrderStatus.Refunded => "Đã hoàn tiền",
        _ => "Đã thanh toán"
    };

    private static string Csv(string? value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
}
