namespace Pos.Core;

public sealed record DailyRevenueFilter(DateOnly BusinessDate, WorkShift? Shift = null, string? CashierId = null,
    DateOnly? EndDate = null)
{
    public DateOnly ThroughDate => EndDate ?? BusinessDate;

    public void Validate()
    {
        if (ThroughDate < BusinessDate || ThroughDate.DayNumber - BusinessDate.DayNumber > 365)
            throw new InvalidOperationException("Khoảng báo cáo phải từ 1 đến 366 ngày và ngày kết thúc không trước ngày bắt đầu.");
    }
}

public sealed record HourlySalesRow(int Hour, int OrderCount, decimal Revenue, decimal AverageOrderValue);

public sealed record ProductSalesRow(
    string ProductId,
    string Name,
    int Quantity,
    decimal Revenue,
    int OrderCount,
    decimal RevenuePercentage,
    int Rank);

public sealed record OptionSalesRow(
    string GroupId,
    string GroupLabel,
    string ValueId,
    string ValueLabel,
    int Quantity,
    decimal Revenue,
    int OrderCount,
    int Rank);

public sealed record EmployeeSalesRow(
    string CashierId,
    string CashierName,
    string RoleName,
    string WorkSessionId,
    WorkShift? Shift,
    int OrderCount,
    decimal Revenue,
    decimal AverageOrderValue,
    string ShiftName = "")
{
    public string ShiftDisplayName => string.IsNullOrWhiteSpace(ShiftName)
        ? Shift is null ? "Không xác định" : AccessPolicy.ShiftLabel(Shift.Value)
        : ShiftName;
}

public sealed record PaymentMethodRow(
    PaymentMethod Method,
    decimal Amount,
    int PaymentCount,
    decimal Percentage,
    bool LegacyDetailLimited);

public sealed record DiscountSourceRow(
    PriceAdjustmentSource Source,
    decimal Amount,
    int AdjustmentCount,
    decimal Percentage);

public sealed record ChannelRevenueRow(OrderSource Source, string ChannelCode, int OrderCount, decimal Revenue, decimal Percentage);

public sealed record DailyRevenueReport(
    DailyRevenueFilter Filter,
    DateTimeOffset GeneratedAt,
    decimal GrossRevenue,
    decimal NetRevenue,
    int OrderCount,
    decimal AverageOrderValue,
    decimal TaxTotal,
    IReadOnlyList<ProductSalesRow> Products,
    IReadOnlyList<OptionSalesRow> Options,
    IReadOnlyList<EmployeeSalesRow> Employees,
    IReadOnlyList<PaymentMethodRow> PaymentMethods,
    IReadOnlyList<DiscountSourceRow>? DiscountSources = null,
    bool InventoryAvailable = false,
    decimal FinancialAdjustmentTotal = 0m,
    decimal ServiceChargeTotal = 0m,
    decimal BasePriceTotal = 0m,
    decimal RepeatCustomerRate = 0m,
    int LoyaltyPointsLiability = 0,
    decimal LoyaltyValueLiability = 0m,
    IReadOnlyList<ChannelRevenueRow>? Channels = null)
{
    public IReadOnlyList<HourlySalesRow> Hours { get; init; } = [];
    /// <summary>Σ order taxable base (before VAT, both pricing modes); null when not computed (older producers).</summary>
    public decimal? TaxableBaseTotal { get; init; }
    public IReadOnlyList<ChannelRevenueRow> Channels { get; init; } = Channels ?? [];
    public decimal DiscountTotal => DiscountSources?.Sum(row => row.Amount) ?? 0m;
    public int CouponRedemptionCount => DiscountSources?.FirstOrDefault(row => row.Source == PriceAdjustmentSource.Coupon)?.AdjustmentCount ?? 0;
    public int LoyaltyRedemptionCount => DiscountSources?.FirstOrDefault(row => row.Source == PriceAdjustmentSource.Loyalty)?.AdjustmentCount ?? 0;
    public decimal PromotionCost => DiscountSources?.FirstOrDefault(row => row.Source == PriceAdjustmentSource.Promotion)?.Amount ?? 0m;

    public static DailyRevenueReport Empty(DailyRevenueFilter filter, DateTimeOffset generatedAt) =>
        new(filter, generatedAt, 0m, 0m, 0, 0m, 0m, [], [], [], [], []);
}

public interface IDailyRevenueReportService
{
    Task<DailyRevenueReport> GenerateAsync(DailyRevenueFilter filter);
}

public sealed class DailyRevenueReportService(
    IOrderStore orders,
    IWorkSessionReportStore workSessions,
    AuthSession auth,
    Func<DateTimeOffset>? now = null,
    IFinancialCorrectionStore? corrections = null,
    ILoyaltyBalanceReader? loyalty = null,
    ISettingsStore? settings = null) : IDailyRevenueReportService
{
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.Now);

    public async Task<DailyRevenueReport> GenerateAsync(DailyRevenueFilter filter)
    {
        if (!auth.HasPermission(PosPermission.ReportsOrders))
            throw new UnauthorizedAccessException("Tài khoản không có quyền xem báo cáo doanh thu.");

        filter.Validate();
        var dayOrders = new List<Order>();
        var sessions = new List<WorkSessionReport>();
        for (var day = filter.BusinessDate; ; day = day.AddDays(1))
        {
            dayOrders.AddRange(await orders.ByDateAsync(day));
            sessions.AddRange(await workSessions.ByBusinessDateAsync(day));
            if (day == filter.ThroughDate) break;
        }
        // Overnight shifts can place orders after midnight while retaining the previous business date.
        if (filter.ThroughDate < DateOnly.MaxValue)
            dayOrders.AddRange(await orders.ByDateAsync(filter.ThroughDate.AddDays(1)));
        dayOrders = dayOrders.DistinctBy(order => order.Code).ToList();
        var financialCorrections = corrections is null ? [] : await corrections.SearchAsync(filter.BusinessDate, filter.ThroughDate);
        var report = DailyRevenueReportBuilder.Build(filter, dayOrders, sessions, _now(), financialCorrections);
        if (loyalty is null || settings is null) return report;
        var points = Math.Max(0, await loyalty.TotalAvailablePointsAsync());
        var policy = await settings.GetLoyaltyPolicyAsync();
        return report with { LoyaltyPointsLiability = points, LoyaltyValueLiability = points * policy.RedemptionVndPerPoint };
    }
}

public static class DailyRevenueReportBuilder
{
    public static DailyRevenueReport Build(
        DailyRevenueFilter filter,
        IReadOnlyList<Order> orders,
        IReadOnlyList<WorkSessionReport> sessions,
        DateTimeOffset generatedAt,
        IReadOnlyList<FinancialCorrection>? corrections = null)
    {
        filter.Validate();
        var sessionById = sessions.DistinctBy(session => session.Id).ToDictionary(session => session.Id, StringComparer.Ordinal);
        var paidOrders = orders
            .Where(order => order.Status == OrderStatus.Paid)
            .Where(order => BusinessDate(order, sessionById) >= filter.BusinessDate
                && BusinessDate(order, sessionById) <= filter.ThroughDate)
            .Where(order => MatchesCashier(order, filter.CashierId))
            .Where(order => MatchesShift(order, filter.Shift, sessionById))
            .ToList();

        if (paidOrders.Count == 0) return DailyRevenueReport.Empty(filter, generatedAt);

        var correctionTotal = (corrections ?? []).Where(x => paidOrders.Any(order => order.Code == x.OrderCode)).Sum(x => x.Amount);
        var netRevenue = paidOrders.Sum(order => order.Total) - correctionTotal;
        var grossRevenue = paidOrders.Sum(order => order.Items.Sum(item => item.LineTotal));
        var products = ProductRows(paidOrders, grossRevenue);
        var options = OptionRows(paidOrders);
        var employees = EmployeeRows(paidOrders, sessionById);
        var paymentMethods = PaymentRows(paidOrders);
        var discountSources = DiscountRows(paidOrders);

        return new DailyRevenueReport(
            filter,
            generatedAt,
            grossRevenue,
            netRevenue,
            paidOrders.Count,
            netRevenue / paidOrders.Count,
            paidOrders.Sum(order => order.Tax),
            products,
            options,
            employees,
            paymentMethods,
            discountSources,
            FinancialAdjustmentTotal: correctionTotal,
            ServiceChargeTotal: paidOrders.Sum(order => order.ServiceChargeTotal),
            BasePriceTotal: paidOrders.Sum(order => order.BasePriceSubtotal),
            RepeatCustomerRate: RepeatCustomerRate(paidOrders),
            Channels: paidOrders.GroupBy(order => new { order.Source, Code = order.OnlineChannelCode ?? "" })
                .OrderBy(group => group.Key.Source).ThenBy(group => group.Key.Code)
                .Select(group => new ChannelRevenueRow(group.Key.Source, group.Key.Code, group.Count(),
                    group.Sum(order => order.Total), netRevenue == 0m ? 0m : group.Sum(order => order.Total) / netRevenue * 100m)).ToList())
        {
            // Use the historical local offset, matching the persisted order date.
            TaxableBaseTotal = paidOrders.Sum(order => order.TaxableNet),
            Hours = [.. paidOrders.GroupBy(order => order.PlacedAt.Hour)
                .OrderBy(group => group.Key)
                .Select(group => new HourlySalesRow(group.Key, group.Count(),
                    group.Sum(order => order.Total), group.Average(order => order.Total)))]
        };
    }

    private static DateOnly BusinessDate(Order order, IReadOnlyDictionary<string, WorkSessionReport> sessions) =>
        !string.IsNullOrWhiteSpace(order.WorkSessionId) && sessions.TryGetValue(order.WorkSessionId, out var session)
            ? session.BusinessDate
            : DateOnly.FromDateTime(order.PlacedAt.LocalDateTime);

    private static bool MatchesCashier(Order order, string? cashierId) =>
        string.IsNullOrWhiteSpace(cashierId) || string.Equals(order.CashierId, cashierId, StringComparison.Ordinal);

    private static bool MatchesShift(Order order, WorkShift? shift, IReadOnlyDictionary<string, WorkSessionReport> sessions)
    {
        if (shift is null) return true;
        return !string.IsNullOrWhiteSpace(order.WorkSessionId)
            && sessions.TryGetValue(order.WorkSessionId, out var session)
            && session.Shift == shift;
    }

    private static IReadOnlyList<ProductSalesRow> ProductRows(IReadOnlyList<Order> orders, decimal grossRevenue)
    {
        var ranked = orders
            .SelectMany(order => order.Items.Select(item => new { Order = order, Item = item }))
            .GroupBy(value => string.IsNullOrWhiteSpace(value.Item.ProductId)
                ? $"legacy:{value.Item.Name}"
                : value.Item.ProductId, StringComparer.Ordinal)
            .Select(group => new
            {
                ProductId = group.Key,
                Name = group.First().Item.Name,
                Quantity = group.Sum(value => value.Item.Quantity),
                Revenue = group.Sum(value => value.Item.LineTotal),
                OrderCount = group.Select(value => value.Order.Code).Distinct(StringComparer.Ordinal).Count()
            })
            .OrderByDescending(row => row.Quantity)
            .ThenByDescending(row => row.Revenue)
            .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return [.. ranked.Select((row, index) => new ProductSalesRow(
            row.ProductId,
            row.Name,
            row.Quantity,
            row.Revenue,
            row.OrderCount,
            grossRevenue == 0m ? 0m : row.Revenue / grossRevenue * 100m,
            index + 1))];
    }

    private static IReadOnlyList<OptionSalesRow> OptionRows(IReadOnlyList<Order> orders)
    {
        var ranked = orders
            .SelectMany(order => order.Items.SelectMany(item => ItemOptions(item).Select(option => new { Order = order, Item = item, Option = option })))
            .GroupBy(value => new { value.Option.GroupId, value.Option.ValueId })
            .Select(group => new
            {
                group.First().Option.GroupId,
                group.First().Option.GroupLabel,
                group.First().Option.ValueId,
                group.First().Option.ValueLabel,
                Quantity = group.Sum(value => value.Item.Quantity),
                Revenue = group.Sum(value => value.Option.PriceAdjustment * value.Item.Quantity),
                OrderCount = group.Select(value => value.Order.Code).Distinct(StringComparer.Ordinal).Count()
            })
            .OrderByDescending(row => row.Quantity)
            .ThenByDescending(row => row.Revenue)
            .ThenBy(row => row.GroupLabel, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(row => row.ValueLabel, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        return [.. ranked.Select((row, index) => new OptionSalesRow(
            row.GroupId,
            row.GroupLabel,
            row.ValueId,
            row.ValueLabel,
            row.Quantity,
            row.Revenue,
            row.OrderCount,
            index + 1))];
    }

    private static IEnumerable<OrderItemOption> ItemOptions(OrderItem item) => item.IsCombo
        ? item.ComboComponents.SelectMany(component => component.Options)
        : item.Options;

    private static IReadOnlyList<EmployeeSalesRow> EmployeeRows(
        IReadOnlyList<Order> orders,
        IReadOnlyDictionary<string, WorkSessionReport> sessions) =>
        [.. orders
            .GroupBy(order => new
            {
                CashierId = order.CashierId ?? string.Empty,
                WorkSessionId = order.WorkSessionId ?? string.Empty
            })
            .Select(group =>
            {
                sessions.TryGetValue(group.Key.WorkSessionId, out var session);
                var revenue = group.Sum(order => order.Total);
                return new EmployeeSalesRow(
                    group.Key.CashierId,
                    group.First().CashierName is { Length: > 0 } name ? name : "Không xác định",
                    session?.RoleName ?? (group.First().RoleName is { Length: > 0 } role ? role : "Không xác định"),
                    group.Key.WorkSessionId,
                    session?.Shift,
                    group.Count(),
                    revenue,
                    revenue / group.Count(),
                    session?.ShiftDisplayName ?? "");
            })
            .OrderByDescending(row => row.Revenue)
            .ThenBy(row => row.CashierName, StringComparer.CurrentCultureIgnoreCase)];

    private static decimal RepeatCustomerRate(IReadOnlyList<Order> orders)
    {
        var members = orders.Where(order => order.CustomerSnapshot is not null)
            .GroupBy(order => order.CustomerSnapshot!.Id, StringComparer.Ordinal).ToList();
        return members.Count == 0 ? 0m : members.Count(group => group.Count() > 1) * 100m / members.Count;
    }

    private static IReadOnlyList<DiscountSourceRow> DiscountRows(IReadOnlyList<Order> orders)
    {
        var adjustments = orders.SelectMany(order => order.Adjustments).Where(adjustment => adjustment.Amount > 0m).ToList();
        var total = adjustments.Sum(adjustment => adjustment.Amount);
        return [.. adjustments
            .GroupBy(adjustment => adjustment.Source)
            .Select(group => new DiscountSourceRow(
                group.Key,
                group.Sum(adjustment => adjustment.Amount),
                group.Count(),
                total == 0m ? 0m : group.Sum(adjustment => adjustment.Amount) / total * 100m))
            .OrderByDescending(row => row.Amount)
            .ThenBy(row => row.Source)];
    }

    private static IReadOnlyList<PaymentMethodRow> PaymentRows(IReadOnlyList<Order> orders)
    {
        var entries = orders.SelectMany(order => SuccessfulPayments(order)).ToList();
        var total = entries.Sum(entry => entry.Amount);
        return [.. entries
            .GroupBy(entry => entry.Method)
            .Select(group => new PaymentMethodRow(
                group.Key,
                group.Sum(entry => entry.Amount),
                group.Count(),
                total == 0m ? 0m : group.Sum(entry => entry.Amount) / total * 100m,
                group.Any(entry => entry.Legacy)))
            .OrderByDescending(row => row.Amount)
            .ThenBy(row => row.Method)];
    }

    private static IEnumerable<PaymentEntry> SuccessfulPayments(Order order)
    {
        if (order.Payments.Count > 0)
        {
            foreach (var line in order.Payments.Where(line => line.Status == PaymentLineStatus.Succeeded))
                yield return new PaymentEntry(line.Method, line.Amount,
                    line.Id.StartsWith("legacy-", StringComparison.Ordinal));
            yield break;
        }

        yield return new PaymentEntry(order.Method, order.Total, true);
    }

    private sealed record PaymentEntry(PaymentMethod Method, decimal Amount, bool Legacy);
}
