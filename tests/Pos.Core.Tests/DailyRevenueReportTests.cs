using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class DailyRevenueReportTests
{
    private static readonly DateOnly BusinessDate = new(2026, 9, 5);
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public async Task Report_service_rejects_unauthenticated_access_before_querying_data()
    {
        var auth = new AuthSession(new EmptyUsers(), new EmptySessions(), new Pbkdf2PasswordHasher());
        var service = new DailyRevenueReportService(new ThrowingOrders(), new EmptySessions(), auth);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            service.GenerateAsync(new DailyRevenueFilter(BusinessDate)));
    }

    [Fact]
    public void Report_counts_only_paid_orders_and_uses_immutable_item_snapshots()
    {
        var orders = new[]
        {
            Order("#1", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
                [new OrderItem("Cà phê sữa", 30_000m, 2, ProductId: "coffee")], 60_000m, 6_000m),
            Order("#2", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
                [new OrderItem("Trà", 20_000m, 1, ProductId: "tea")], 20_000m, 2_000m),
            Order("#3", "cashier-b", "Ca B", "session-b", OrderStatus.Cancelled,
                [new OrderItem("Không tính", 100_000m, 1, ProductId: "ignored")], 100_000m, 10_000m)
        };

        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate), orders, Sessions(), Now);

        Assert.Equal(2, report.OrderCount);
        Assert.Equal(80_000m, report.NetRevenue);
        Assert.Equal(40_000m, report.AverageOrderValue);
        Assert.Equal(8_000m, report.TaxTotal);
        Assert.Equal("Cà phê sữa", report.Products[0].Name);
        Assert.Equal(2, report.Products[0].Quantity);
        Assert.Equal(60_000m, report.Products[0].Revenue);
        Assert.DoesNotContain(report.Products, row => row.ProductId == "ignored");
    }

    [Fact]
    public void Top_options_are_ranked_from_immutable_order_snapshots()
    {
        var sizeL = new OrderItemOption("size", "Size", "l", "L", 5_000m);
        var pearl = new OrderItemOption("topping", "Topping", "pearl", "Trân châu", 8_000m);
        var orders = new[]
        {
            Order("#1", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
                [new OrderItem("Trà sữa", 63_000m, 2, ProductId: "tea", BasePrice: 50_000m, Options: [sizeL, pearl])], 126_000m, 0m),
            Order("#2", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
                [new OrderItem("Trà đào", 45_000m, 1, ProductId: "peach", BasePrice: 40_000m, Options: [sizeL])], 45_000m, 0m)
        };

        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate), orders, Sessions(), Now);

        Assert.Equal("Size", report.Options[0].GroupLabel);
        Assert.Equal("L", report.Options[0].ValueLabel);
        Assert.Equal(3, report.Options[0].Quantity);
        Assert.Equal(15_000m, report.Options[0].Revenue);
        var topping = Assert.Single(report.Options, row => row.ValueId == "pearl");
        Assert.Equal(2, topping.Quantity);
        Assert.Equal(16_000m, topping.Revenue);
    }

    [Fact]
    public void Split_payments_are_allocated_by_successful_line_and_percentages_sum_to_one_hundred()
    {
        var payments = new[]
        {
            Line("cash", PaymentMethod.Cash, 30_000m, PaymentLineStatus.Succeeded),
            Line("qr", PaymentMethod.QrTransfer, 50_000m, PaymentLineStatus.Succeeded),
            Line("failed", PaymentMethod.Card, 80_000m, PaymentLineStatus.Failed)
        };
        var order = Order("#1", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
            [new OrderItem("Combo", 80_000m, 1, ProductId: "combo")], 80_000m, 0m, payments);

        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate), [order], Sessions(), Now);

        Assert.Equal(30_000m, Assert.Single(report.PaymentMethods, row => row.Method == PaymentMethod.Cash).Amount);
        Assert.Equal(50_000m, Assert.Single(report.PaymentMethods, row => row.Method == PaymentMethod.QrTransfer).Amount);
        Assert.DoesNotContain(report.PaymentMethods, row => row.Method == PaymentMethod.Card);
        Assert.Equal(100m, report.PaymentMethods.Sum(row => row.Percentage));
    }

    [Fact]
    public void Sales_channels_separate_counter_qr_and_external_delivery_revenue()
    {
        var counter = Order("#1", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
            [new OrderItem("A", 20_000m, 1)], 20_000m, 0m);
        var qr = counter with { Code = "#2", Source = OrderSource.Qr, Total = 30_000m, Subtotal = 30_000m, NetSubtotal = 30_000m };
        var delivery = counter with { Code = "#3", Source = OrderSource.Delivery, OnlineChannelCode = "PARTNER-A", Total = 50_000m, Subtotal = 50_000m, NetSubtotal = 50_000m };

        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate), [counter, qr, delivery], Sessions(), Now);

        Assert.Equal(20_000m, Assert.Single(report.Channels, x => x.Source == OrderSource.Counter).Revenue);
        Assert.Equal(30_000m, Assert.Single(report.Channels, x => x.Source == OrderSource.Qr).Revenue);
        var partner = Assert.Single(report.Channels, x => x.Source == OrderSource.Delivery);
        Assert.Equal("PARTNER-A", partner.ChannelCode);
        Assert.Equal(50_000m, partner.Revenue);
        Assert.Equal(100m, report.Channels.Sum(x => x.Percentage));
    }

    [Fact]
    public void Discount_source_rows_distinguish_manual_coupon_promotion_and_loyalty()
    {
        var orders = new[]
        {
            Order("#1", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
                [new OrderItem("A", 100_000m, 1)], 90_000m, 0m,
                adjustments: [Adjustment(PriceAdjustmentSource.Manual, 10_000m)]),
            Order("#2", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
                [new OrderItem("B", 100_000m, 1)], 70_000m, 0m,
                adjustments:
                [
                    Adjustment(PriceAdjustmentSource.Coupon, 10_000m),
                    Adjustment(PriceAdjustmentSource.Promotion, 15_000m),
                    Adjustment(PriceAdjustmentSource.Loyalty, 5_000m)
                ])
        };

        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate), orders, Sessions(), Now);

        Assert.Equal(40_000m, report.DiscountTotal);
        Assert.Equal(10_000m, Assert.Single(report.DiscountSources!, row => row.Source == PriceAdjustmentSource.Manual).Amount);
        Assert.Equal(10_000m, Assert.Single(report.DiscountSources!, row => row.Source == PriceAdjustmentSource.Coupon).Amount);
        Assert.Equal(15_000m, Assert.Single(report.DiscountSources!, row => row.Source == PriceAdjustmentSource.Promotion).Amount);
        Assert.Equal(5_000m, Assert.Single(report.DiscountSources!, row => row.Source == PriceAdjustmentSource.Loyalty).Amount);
        Assert.Equal(1, report.CouponRedemptionCount);
        Assert.Equal(1, report.LoyaltyRedemptionCount);
        Assert.Equal(15_000m, report.PromotionCost);
        Assert.Equal(100m, report.DiscountSources!.Sum(row => row.Percentage));
    }

    [Fact]
    public void Repeat_customer_rate_uses_safe_customer_ids_without_pii()
    {
        var first = Order("#1", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
            [new OrderItem("A", 10_000m, 1)], 10_000m, 0m) with { CustomerSnapshot = new("c1", "Ẩn", "***678", "Gold") };
        var repeated = first with { Code = "#2" };
        var other = first with { Code = "#3", CustomerSnapshot = new("c2", "Ẩn", "***999", "Silver") };

        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate), [first, repeated, other], Sessions(), Now);

        Assert.Equal(50m, report.RepeatCustomerRate);
    }

    [Fact]
    public void Shift_and_cashier_filters_keep_totals_and_employee_rows_consistent()
    {
        var orders = new[]
        {
            Order("#1", "cashier-a", "Ca A", "session-a", OrderStatus.Paid, [new OrderItem("A", 30_000m, 1)], 30_000m, 0m),
            Order("#2", "cashier-b", "Ca B", "session-b", OrderStatus.Paid, [new OrderItem("B", 40_000m, 1)], 40_000m, 0m),
            Order("#3", null, "", null, OrderStatus.Paid, [new OrderItem("C", 10_000m, 1)], 10_000m, 0m)
        };

        var afternoon = DailyRevenueReportBuilder.Build(
            new DailyRevenueFilter(BusinessDate, WorkShift.Afternoon, "cashier-b"), orders, Sessions(), Now);
        var all = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate), orders, Sessions(), Now);

        Assert.Equal(40_000m, afternoon.NetRevenue);
        Assert.Equal("Ca B", Assert.Single(afternoon.Employees).CashierName);
        Assert.Equal(WorkShift.Afternoon, afternoon.Employees[0].Shift);
        Assert.Equal(all.NetRevenue, all.Employees.Sum(row => row.Revenue));
        Assert.Contains(all.Employees, row => row.CashierName == "Không xác định");
    }

    [Fact]
    public void Overnight_order_uses_session_business_date_and_snapshot_shift_name()
    {
        var order = Order("#night", "cashier-a", "Ca A", "session-night", OrderStatus.Paid,
            [new OrderItem("Trà", 40_000m, 1, ProductId: "tea")], 40_000m, 0m) with
        {
            PlacedAt = new DateTimeOffset(2026, 9, 6, 1, 0, 0, TimeSpan.FromHours(7))
        };
        var session = new WorkSessionReport("session-night", "cashier-a", "Ca A", "cashier", "Thu ngân",
            BusinessDate, WorkShift.Evening, 0, Now)
        {
            ShiftTemplateId = "night", ShiftCode = "night", ShiftName = "Ca đêm tùy chỉnh",
            ShiftStartsAt = new TimeOnly(22, 0), ShiftEndsAt = new TimeOnly(6, 0)
        };

        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate), [order], [session], Now);

        Assert.Equal(40_000m, report.NetRevenue);
        Assert.Equal("Ca đêm tùy chỉnh", Assert.Single(report.Employees).ShiftDisplayName);
    }

    [Fact]
    public void Range_and_hourly_rows_use_historical_local_date_and_reconcile_filtered_totals()
    {
        var first = Order("#1", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
            [new OrderItem("A", 100m, 1)], 108m, 8m) with
        { PlacedAt = new DateTimeOffset(2026, 9, 5, 23, 30, 0, TimeSpan.FromHours(7)) };
        var second = first with { Code = "#2", PlacedAt = first.PlacedAt.AddDays(1) };
        var excluded = first with { Code = "#3", PlacedAt = first.PlacedAt.AddDays(2), WorkSessionId = null };
        var otherCashier = second with { Code = "#4", CashierId = "cashier-b" };
        var cancelled = second with { Code = "#5", Status = OrderStatus.Cancelled };
        var report = DailyRevenueReportBuilder.Build(
            new DailyRevenueFilter(BusinessDate, WorkShift.Morning, "cashier-a", BusinessDate.AddDays(1)),
            [first, second, excluded, otherCashier, cancelled], Sessions(), Now);

        Assert.Equal(2, report.OrderCount);
        var hour = Assert.Single(report.Hours);
        Assert.Equal(23, hour.Hour);
        Assert.Equal(report.OrderCount, hour.OrderCount);
        Assert.Equal(report.NetRevenue, hour.Revenue);
        Assert.Equal(108m, hour.AverageOrderValue);
        Assert.Equal(100m, report.Products.Sum(row => row.RevenuePercentage));
    }

    [Fact]
    public void Range_rejects_reversed_or_excessive_dates_and_empty_hours_are_truthful()
    {
        Assert.Throws<InvalidOperationException>(() => new DailyRevenueFilter(BusinessDate, EndDate: BusinessDate.AddDays(-1)).Validate());
        Assert.Throws<InvalidOperationException>(() => new DailyRevenueFilter(BusinessDate, EndDate: BusinessDate.AddDays(366)).Validate());
        new DailyRevenueFilter(BusinessDate, EndDate: BusinessDate.AddDays(365)).Validate();
        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate), [], [], Now);
        Assert.Empty(report.Hours);
    }

    [Fact]
    public void Combo_component_options_count_each_cup_and_exclude_unpaid_snapshots()
    {
        var option = new OrderItemOption("topping", "Topping cũ", "pearl", "Trân châu cũ", 5_000m);
        var component = new OrderItemComboComponent("drinks", "Đồ uống", "tea", "Trà cũ", 20_000m, [option]);
        var order = Order("#combo", "cashier-a", "Ca A", "session-a", OrderStatus.Paid,
            [new OrderItem("Combo cũ", 50_000m, 2, ProductId: "combo", ComboComponents: [component, component with { SlotIndex = 1 }])], 100_000m, 0m);
        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(BusinessDate),
            [order, order with { Code = "#cancelled", Status = OrderStatus.Cancelled }], Sessions(), Now);
        Assert.Equal("Combo cũ", Assert.Single(report.Products).Name);
        var row = Assert.Single(report.Options);
        Assert.Equal("Trân châu cũ", row.ValueLabel);
        Assert.Equal(4, row.Quantity);
        Assert.Equal(20_000m, row.Revenue);
        Assert.Equal(1, row.OrderCount);
    }

    private static IReadOnlyList<WorkSessionReport> Sessions() =>
    [
        new("session-a", "cashier-a", "Ca A", "cashier", "Thu ngân", BusinessDate, WorkShift.Morning, 0, Now),
        new("session-b", "cashier-b", "Ca B", "cashier", "Thu ngân", BusinessDate, WorkShift.Afternoon, 0, Now)
    ];

    private static Order Order(string code, string? cashierId, string cashierName, string? sessionId, OrderStatus status,
        IReadOnlyList<OrderItem> items, decimal total, decimal tax, IReadOnlyList<PaymentLine>? payments = null,
        IReadOnlyList<PriceAdjustment>? adjustments = null) =>
        new(code, Now, items, total - tax, 0.1m, tax, total,
            payments is { Count: > 1 } ? PaymentMethod.Combined : payments?.FirstOrDefault()?.Method ?? PaymentMethod.Cash,
            total, 0m, status, CashierId: cashierId, CashierName: cashierName, WorkSessionId: sessionId,
            RoleId: "cashier", RoleName: "Thu ngân", Payments: payments ?? [Line($"cash-{code}", PaymentMethod.Cash, total, PaymentLineStatus.Succeeded)],
            DiscountTotal: adjustments?.Sum(adjustment => adjustment.Amount) ?? 0m,
            NetSubtotal: items.Sum(item => item.LineTotal) - (adjustments?.Sum(adjustment => adjustment.Amount) ?? 0m),
            Adjustments: adjustments);

    private static PriceAdjustment Adjustment(PriceAdjustmentSource source, decimal amount) =>
        new(Guid.NewGuid().ToString("N"), source, PriceAdjustmentKind.FixedAmount, source.ToString(), amount, amount);

    private static PaymentLine Line(string id, PaymentMethod method, decimal amount, PaymentLineStatus status) =>
        new(id, method, amount, method == PaymentMethod.Cash ? amount : 0m, 0m, status,
            method == PaymentMethod.Cash ? PaymentConfirmationSource.Cash : PaymentConfirmationSource.Manual,
            Now, "cashier-a");

    private sealed class EmptyUsers : IUserStore
    {
        public Task<int> CountAsync() => Task.FromResult(0);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>([]);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) => Task.FromResult<UserAccount?>(null);
        public Task<bool> TryCreateFirstAsync(UserAccount user) => Task.FromResult(false);
        public Task SaveAsync(UserAccount user) => Task.CompletedTask;
    }

    private sealed class EmptySessions : IWorkSessionStore, IWorkSessionReportStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
        public Task<IReadOnlyList<WorkSessionReport>> ByBusinessDateAsync(DateOnly businessDate) => Task.FromResult<IReadOnlyList<WorkSessionReport>>([]);
    }

    private sealed class ThrowingOrders : IOrderStore
    {
        public Task<string> NextCodeAsync() => throw new InvalidOperationException("Không được query.");
        public Task SaveAsync(Order order) => throw new InvalidOperationException("Không được query.");
        public Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date) => throw new InvalidOperationException("Không được query.");
        public Task<int> CountByDateAsync(DateOnly date) => throw new InvalidOperationException("Không được query.");
    }
}
