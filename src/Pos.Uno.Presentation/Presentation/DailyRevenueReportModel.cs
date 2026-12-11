using System.Collections.Immutable;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record ReportChoiceItem(string Value, string Label);

public sealed partial record ReportProductRow(
    int Rank,
    string Name,
    int Quantity,
    string RevenueFormatted,
    string PercentageText,
    int OrderCount);

public sealed partial record ReportPaymentRow(
    string MethodLabel,
    int PaymentCount,
    string AmountFormatted,
    string PercentageText);

public sealed partial record ReportChannelRow(
    string ChannelLabel,
    int OrderCount,
    string RevenueFormatted,
    string PercentageText);

public sealed partial record ReportEmployeeRow(
    string CashierName,
    string ShiftDisplayName,
    int OrderCount,
    string RevenueFormatted,
    string AverageOrderFormatted);

public sealed partial record ReportDiscountSourceRow(
    string SourceLabel,
    int AdjustmentCount,
    string AmountFormatted,
    string PercentageText);

[ReactiveBindable]
public sealed partial class DailyRevenueReportModel
{
    private readonly IDailyRevenueReportService _reports;
    private readonly IPosSession _auth;

    private DateOnly _startDate = DateOnly.FromDateTime(DateTime.Now);
    private DateOnly? _endDate;
    private string _shiftValue = "all";
    private string _cashierValue = "all";
    private DailyRevenueReport? _report;
    private List<ReportChoiceItem> _cashiers = [];

    public DailyRevenueReportModel(IDailyRevenueReportService reports, IPosSession auth)
    {
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
    }

    public IState<DateTimeOffset> StartDate => State.Value(this, () => new DateTimeOffset(_startDate.ToDateTime(TimeOnly.MinValue)));
    public IState<DateTimeOffset> EndDate => State.Value(this, () => new DateTimeOffset((_endDate ?? _startDate).ToDateTime(TimeOnly.MinValue)));
    public IState<bool> UseEndDate => State.Value(this, () => false);
    public IState<string> ShiftFilter => State.Value(this, () => "all");
    public IState<string> CashierFilter => State.Value(this, () => "all");

    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<bool> HasReport => State.Value(this, () => false);
    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);
    public IState<string> GeneratedLabel => State.Value(this, () => string.Empty);

    public IState<string> GrossRevenueFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> AdjustmentFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> NetRevenueFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> OrderCountText => State.Value(this, () => "0");
    public IState<string> AverageOrderFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> TaxTotalFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> ServiceChargeFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> PromotionCostFormatted => State.Value(this, () => Money.Format(0m));
    public IState<string> CouponCountText => State.Value(this, () => "0");
    public IState<string> LoyaltyCountText => State.Value(this, () => "0");
    public IState<string> RepeatRateText => State.Value(this, () => "0%");

    [Value]
    public IState<IImmutableList<ReportChoiceItem>> CashierChoices => State.Value(this, () => (IImmutableList<ReportChoiceItem>)ImmutableList.Create(new ReportChoiceItem("all", "Tất cả nhân viên")));

    [Value]
    public IState<IImmutableList<ReportProductRow>> TopProducts => State.Value(this, () => (IImmutableList<ReportProductRow>)ImmutableList<ReportProductRow>.Empty);

    [Value]
    public IState<IImmutableList<ReportPaymentRow>> PaymentMethods => State.Value(this, () => (IImmutableList<ReportPaymentRow>)ImmutableList<ReportPaymentRow>.Empty);

    [Value]
    public IState<IImmutableList<ReportChannelRow>> Channels => State.Value(this, () => (IImmutableList<ReportChannelRow>)ImmutableList<ReportChannelRow>.Empty);

    [Value]
    public IState<IImmutableList<ReportEmployeeRow>> Employees => State.Value(this, () => (IImmutableList<ReportEmployeeRow>)ImmutableList<ReportEmployeeRow>.Empty);

    [Value]
    public IState<IImmutableList<ReportDiscountSourceRow>> DiscountSources => State.Value(this, () => (IImmutableList<ReportDiscountSourceRow>)ImmutableList<ReportDiscountSourceRow>.Empty);

    public ValueTask InitializeAsync(CancellationToken ct = default) => LoadAsync(updateCashiers: true, ct);

    public ValueTask ReloadAsync(CancellationToken ct = default) => LoadAsync(updateCashiers: true, ct);

    public async ValueTask SetDateRangeAsync(DateTimeOffset start, bool useEndDate, DateTimeOffset end, CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var startDay = DateOnly.FromDateTime(start.Date);
        if (startDay > today)
        {
            await ErrorMessage.UpdateAsync(_ => "Ngày báo cáo không được ở tương lai.", ct);
            return;
        }

        DateOnly? endDay = null;
        if (useEndDate)
        {
            var candidateEnd = DateOnly.FromDateTime(end.Date);
            if (candidateEnd > today || candidateEnd < startDay || candidateEnd.DayNumber - startDay.DayNumber > 365)
            {
                await ErrorMessage.UpdateAsync(_ => "Khoảng báo cáo không hợp lệ (tối đa 366 ngày).", ct);
                return;
            }
            endDay = candidateEnd;
        }

        _startDate = startDay;
        _endDate = endDay;
        await StartDate.SetAsync(new DateTimeOffset(_startDate.ToDateTime(TimeOnly.MinValue)), ct);
        await EndDate.SetAsync(new DateTimeOffset((_endDate ?? _startDate).ToDateTime(TimeOnly.MinValue)), ct);
        await UseEndDate.SetAsync(_endDate.HasValue, ct);
        await LoadAsync(updateCashiers: _cashierValue == "all" && _shiftValue == "all", ct);
    }

    public async ValueTask SetShiftFilterAsync(string shiftValue, CancellationToken ct = default)
    {
        _shiftValue = string.IsNullOrWhiteSpace(shiftValue) ? "all" : shiftValue;
        await ShiftFilter.UpdateAsync(_ => _shiftValue, ct);
        await LoadAsync(updateCashiers: _cashierValue == "all" && _shiftValue == "all", ct);
    }

    public async ValueTask SetCashierFilterAsync(string cashierValue, CancellationToken ct = default)
    {
        _cashierValue = string.IsNullOrWhiteSpace(cashierValue) ? "all" : cashierValue;
        await CashierFilter.UpdateAsync(_ => _cashierValue, ct);
        await LoadAsync(updateCashiers: false, ct);
    }

    public string BuildCsvContent()
    {
        if (_report is null) return string.Empty;
        var rankedProducts = _report.Products.OrderBy(p => p.Rank).ToList();
        var lines = new List<string>
        {
            "\uFEFF\"Báo cáo doanh thu cuối ngày\"",
            $"\"Từ ngày\",{Csv(_report.Filter.BusinessDate.ToString("dd/MM/yyyy"))}",
            $"\"Đến ngày\",{Csv(_report.Filter.ThroughDate.ToString("dd/MM/yyyy"))}",
            $"\"Ca\",{Csv(_report.Filter.Shift is null ? "Tất cả ca" : ShiftLabel(_report.Filter.Shift))}",
            $"\"Mã nhân viên\",{Csv(_report.Filter.CashierId ?? "Tất cả nhân viên")}",
            $"\"Thời điểm xuất\",{Csv(DateTimeOffset.Now.ToLocalTime().ToString("dd/MM/yyyy HH:mm:ss"))}",
            $"\"Người xuất\",{Csv(_auth.User?.DisplayName ?? "Không xác định")}",
            $"\"Gross sale\",{_report.NetRevenue + _report.FinancialAdjustmentTotal:0}",
            $"\"Adjustment\",{_report.FinancialAdjustmentTotal:0}",
            $"\"Giá niêm yết\",{_report.BasePriceTotal:0}",
            $"\"Doanh thu thuần\",{_report.NetRevenue:0}",
            $"\"Số đơn\",{_report.OrderCount}",
            $"\"Trung bình đơn\",{_report.AverageOrderValue:0}",
            $"\"Phụ thu dịch vụ\",{_report.ServiceChargeTotal:0}",
            $"\"VAT / thuế\",{_report.TaxTotal:0}",
            $"\"Lượt coupon\",{_report.CouponRedemptionCount}",
            $"\"Lượt đổi điểm\",{_report.LoyaltyRedemptionCount}",
            $"\"Chi phí promotion\",{_report.PromotionCost:0}",
            $"\"Tỷ lệ khách quay lại\",{_report.RepeatCustomerRate:0.##}%",
            $"\"Nợ điểm loyalty\",{_report.LoyaltyPointsLiability}",
            $"\"Giá trị nợ điểm\",{_report.LoyaltyValueLiability:0}",
            "",
            "\"Món bán chạy\",\"Số lượng\",\"Doanh thu\",\"Tỷ trọng\""
        };
        lines.AddRange(rankedProducts.Select(row => FormattableString.Invariant($"{Csv(row.Name)},{row.Quantity},{row.Revenue:0},{row.RevenuePercentage:0.##}%")));
        lines.Add("");
        lines.Add("\"Nhân viên\",\"Ca\",\"Số đơn\",\"Doanh thu\"");
        lines.AddRange(_report.Employees.Select(row => $"{Csv(row.CashierName)},{Csv(row.ShiftDisplayName)},{row.OrderCount},{row.Revenue:0}"));
        lines.Add("");
        lines.Add("\"Kênh bán\",\"Mã kênh\",\"Số đơn\",\"Doanh thu\",\"Tỷ lệ\"");
        lines.AddRange(_report.Channels.Select(row => FormattableString.Invariant($"{Csv(row.Source.ToString())},{Csv(row.ChannelCode)},{row.OrderCount},{row.Revenue:0},{row.Percentage:0.##}%")));
        lines.Add("");
        lines.Add("\"Phương thức\",\"Lượt\",\"Số tiền\",\"Tỷ lệ\"");
        lines.AddRange(_report.PaymentMethods.Select(row => FormattableString.Invariant($"{Csv(PaymentLabel(row.Method))},{row.PaymentCount},{row.Amount:0},{row.Percentage:0.##}%")));
        lines.Add("");
        lines.Add("\"Nguồn giảm giá\",\"Lượt\",\"Số tiền\",\"Tỷ trọng\"");
        lines.AddRange((_report.DiscountSources ?? []).Select(row => FormattableString.Invariant($"{Csv(DiscountSourceLabel(row.Source))},{row.AdjustmentCount},{row.Amount:0},{row.Percentage:0.##}%")));
        return string.Join("\r\n", lines);
    }

    private async ValueTask LoadAsync(bool updateCashiers, CancellationToken ct)
    {
        await IsLoading.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var filter = new DailyRevenueFilter(
                _startDate,
                ParseShift(_shiftValue),
                _cashierValue == "all" ? null : _cashierValue,
                _endDate);
            _report = await _reports.GenerateAsync(filter);

            if (updateCashiers)
            {
                _cashiers = _report.Employees
                    .Where(r => !string.IsNullOrWhiteSpace(r.CashierId))
                    .GroupBy(r => r.CashierId)
                    .Select(g => new ReportChoiceItem(g.Key, g.First().CashierName))
                    .OrderBy(r => r.Label, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            await PublishProjectionAsync(ct);
        }
        catch (Exception ex) when (ex is not UnauthorizedAccessException)
        {
            _report = null;
            await HasReport.SetAsync(false, ct);
            await ErrorMessage.UpdateAsync(_ => "Không thể tải báo cáo. Dữ liệu bán hàng không bị thay đổi; vui lòng thử lại.", ct);
        }
        finally
        {
            await IsLoading.SetAsync(false, ct);
        }
    }

    private async ValueTask PublishProjectionAsync(CancellationToken ct)
    {
        var r = _report;
        if (r is null)
        {
            await HasReport.SetAsync(false, ct);
            return;
        }

        await HasReport.SetAsync(true, ct);
        await GeneratedLabel.UpdateAsync(_ => r.GeneratedAt.ToLocalTime().ToString("HH:mm:ss · dd/MM/yyyy"), ct);
        await GrossRevenueFormatted.UpdateAsync(_ => Money.Format(r.NetRevenue + r.FinancialAdjustmentTotal), ct);
        await AdjustmentFormatted.UpdateAsync(_ => Money.Format(r.FinancialAdjustmentTotal), ct);
        await NetRevenueFormatted.UpdateAsync(_ => Money.Format(r.NetRevenue), ct);
        await OrderCountText.UpdateAsync(_ => r.OrderCount.ToString(), ct);
        await AverageOrderFormatted.UpdateAsync(_ => Money.Format(r.AverageOrderValue), ct);
        await TaxTotalFormatted.UpdateAsync(_ => Money.Format(r.TaxTotal), ct);
        await ServiceChargeFormatted.UpdateAsync(_ => Money.Format(r.ServiceChargeTotal), ct);
        await PromotionCostFormatted.UpdateAsync(_ => Money.Format(r.PromotionCost), ct);
        await CouponCountText.UpdateAsync(_ => r.CouponRedemptionCount.ToString(), ct);
        await LoyaltyCountText.UpdateAsync(_ => r.LoyaltyRedemptionCount.ToString(), ct);
        await RepeatRateText.UpdateAsync(_ => $"{r.RepeatCustomerRate:0.##}%", ct);

        var choices = new[] { new ReportChoiceItem("all", "Tất cả nhân viên") }.Concat(_cashiers).ToImmutableList();
        await CashierChoices.UpdateAsync(_ => choices, ct);

        await TopProducts.UpdateAsync(_ => r.Products
            .OrderBy(p => p.Rank)
            .Select(p => new ReportProductRow(p.Rank, p.Name, p.Quantity, Money.Format(p.Revenue), $"{p.RevenuePercentage:0.##}%", p.OrderCount))
            .ToImmutableList(), ct);

        await PaymentMethods.UpdateAsync(_ => r.PaymentMethods
            .Select(m => new ReportPaymentRow(PaymentLabel(m.Method), m.PaymentCount, Money.Format(m.Amount), $"{m.Percentage:0.##}%"))
            .ToImmutableList(), ct);

        await Channels.UpdateAsync(_ => r.Channels
            .Select(c => new ReportChannelRow(ChannelLabel(c), c.OrderCount, Money.Format(c.Revenue), $"{c.Percentage:0.##}%"))
            .ToImmutableList(), ct);

        await Employees.UpdateAsync(_ => r.Employees
            .Select(e => new ReportEmployeeRow(e.CashierName, e.ShiftDisplayName, e.OrderCount, Money.Format(e.Revenue), Money.Format(e.AverageOrderValue)))
            .ToImmutableList(), ct);

        await DiscountSources.UpdateAsync(_ => (r.DiscountSources ?? [])
            .Select(d => new ReportDiscountSourceRow(DiscountSourceLabel(d.Source), d.AdjustmentCount, Money.Format(d.Amount), $"{d.Percentage:0.##}%"))
            .ToImmutableList(), ct);
    }

    private static WorkShift? ParseShift(string value) => value switch
    {
        "morning" => WorkShift.Morning,
        "afternoon" => WorkShift.Afternoon,
        "evening" => WorkShift.Evening,
        _ => null
    };

    private static string ShiftLabel(WorkShift? shift) => shift is null ? "Không xác định" : AccessPolicy.ShiftLabel(shift.Value);

    private static string PaymentLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.Cash => "Tiền mặt",
        PaymentMethod.QrTransfer => "Chuyển khoản QR",
        PaymentMethod.Card => "Thẻ",
        PaymentMethod.DepositCredit => "Tiền cọc booking",
        PaymentMethod.ExternalOnline => "Thanh toán online",
        PaymentMethod.Combined => "Kết hợp (dữ liệu cũ)",
        _ => method.ToString()
    };

    private static string ChannelLabel(ChannelRevenueRow row) => row.Source switch
    {
        OrderSource.Counter => "Tại quầy",
        OrderSource.Table => "Tại bàn",
        OrderSource.Qr => "QR tại bàn",
        OrderSource.Delivery => string.IsNullOrWhiteSpace(row.ChannelCode) ? "Delivery" : $"Delivery · {row.ChannelCode}",
        _ => "Nhập thủ công"
    };

    private static string DiscountSourceLabel(PriceAdjustmentSource source) => source switch
    {
        PriceAdjustmentSource.Manual => "Giảm thủ công",
        PriceAdjustmentSource.Coupon => "Coupon",
        PriceAdjustmentSource.Promotion => "Promotion",
        PriceAdjustmentSource.Loyalty => "Dùng điểm",
        _ => source.ToString()
    };

    private static string Csv(string? value) => $"\"{(value ?? string.Empty).Replace("\"", "\"\"")}\"";
}
