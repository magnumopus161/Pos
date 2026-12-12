namespace Pos.Core;

public enum OrderStatus { Paid, Cancelled, Refunded }

public sealed record OrderItemOption(
    string GroupId,
    string GroupLabel,
    string ValueId,
    string ValueLabel,
    decimal PriceAdjustment);

public sealed record OrderItemComboComponent(
    string SlotId,
    string SlotLabel,
    string ProductId,
    string ProductName,
    decimal BasePrice,
    IReadOnlyList<OrderItemOption>? Options = null,
    string Note = "",
    int SlotIndex = 0,
    decimal PriceAdjustment = 0m)
{
    public IReadOnlyList<OrderItemOption> Options { get; init; } = Options ?? [];
}

public sealed record OrderItem(
    string Name,
    decimal UnitPrice,
    int Quantity,
    string Note = "",
    string ProductId = "",
    decimal BasePrice = 0m,
    IReadOnlyList<OrderItemOption>? Options = null,
    IReadOnlyList<OrderItemComboComponent>? ComboComponents = null,
    AppliedPriceRuleSnapshot? AppliedPrice = null,
    PriceOverrideSnapshot? PriceOverride = null,
    InventoryOverrideSnapshot? InventoryOverride = null)
{
    public IReadOnlyList<OrderItemOption> Options { get; init; } = Options ?? [];
    public IReadOnlyList<OrderItemComboComponent> ComboComponents { get; init; } = ComboComponents ?? [];
    public bool IsCombo => ComboComponents.Count > 0;
    public decimal SnapshotBasePrice => BasePrice == 0m ? UnitPrice - Options.Sum(option => option.PriceAdjustment) : BasePrice;
    public decimal LineTotal => UnitPrice * Quantity;
}

/// <summary>
/// A settled order. Totals are **stored**, not recomputed from the lines: a printed
/// receipt is evidence, so a tax-rate change next year may not make this year's
/// order show different numbers.
/// </summary>
public sealed record Order(
    string Code,
    DateTimeOffset PlacedAt,
    IReadOnlyList<OrderItem> Items,
    decimal Subtotal,
    decimal VatRate,
    decimal Tax,
    decimal Total,
    PaymentMethod Method,
    decimal Tendered,
    decimal Change,
    OrderStatus Status = OrderStatus.Paid,
    string Customer = "",
    string Note = "",
    string? CashierId = null,
    string CashierName = "",
    string? WorkSessionId = null,
    string? RoleId = null,
    string RoleName = "",
    IReadOnlyList<PaymentLine>? Payments = null,
    decimal DiscountTotal = 0m,
    decimal NetSubtotal = 0m,
    IReadOnlyList<PriceAdjustment>? Adjustments = null,
    CustomerSnapshot? CustomerSnapshot = null,
    DiningTableSnapshot? DiningTableSnapshot = null,
    SalesChannel SalesChannel = SalesChannel.Takeaway,
    string BranchId = "*",
    decimal ServiceChargeTotal = 0m,
    decimal TaxableServiceChargeTotal = 0m,
    IReadOnlyList<AppliedServiceChargeSnapshot>? ServiceCharges = null,
    string PricingCalculationOrder = "BasePrice -> ScheduledPrice -> Discount -> ServiceCharge -> VAT",
    ReservationSnapshot? ReservationSnapshot = null,
    OrderSource Source = OrderSource.Counter,
    string OnlineChannelCode = "",
    string ExternalOrderId = "",
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    VatPricingMode VatMode = VatPricingMode.TaxExclusive,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    long VatPolicyRevision = 0)
{
    public PaymentMethod Method { get; init; } = PaymentMethods.Normalize(Method);
    public IReadOnlyList<PaymentLine> Payments { get; init; } = Payments ?? [];
    public IReadOnlyList<PriceAdjustment> Adjustments { get; init; } = Adjustments ?? [];
    public IReadOnlyList<AppliedServiceChargeSnapshot> ServiceCharges { get; init; } = ServiceCharges ?? [];
    public decimal BasePriceSubtotal => Items.Sum(x => x.SnapshotBasePrice * x.Quantity);
    public decimal NetSalesSubtotal => NetSubtotal == 0m && DiscountTotal == 0m ? Subtotal : NetSubtotal;
    /// <summary>
    /// Taxable amount before VAT: product sales after discount plus taxable service charges, with the VAT that is
    /// already inside the price removed in tax-inclusive mode. It is the base the order's tax was computed on.
    /// </summary>
    public decimal TaxableNet => NetSalesSubtotal + TaxableServiceChargeTotal - (VatMode == VatPricingMode.TaxInclusive ? Tax : 0m);
    /// <summary>
    /// Product sales after discount WITHOUT VAT. In tax-exclusive mode this is <see cref="NetSalesSubtotal"/>; in
    /// tax-inclusive mode the VAT share of the product sales is taken out (margin and similar must not count VAT as revenue).
    /// </summary>
    public decimal NetSalesExcludingVat
    {
        get
        {
            if (VatMode != VatPricingMode.TaxInclusive || Tax <= 0m) return NetSalesSubtotal;
            var taxableGross = NetSalesSubtotal + TaxableServiceChargeTotal;
            return taxableGross <= 0m ? NetSalesSubtotal
                : NetSalesSubtotal - decimal.Round(Tax * NetSalesSubtotal / taxableGross, 0, MidpointRounding.AwayFromZero);
        }
    }
    public int ItemCount => Items.Sum(i => i.Quantity);
    public string PaymentSummary => Payment.Summary(Payments, Method);

    public static Order From(
        Cart cart, string code, DateTimeOffset placedAt,
        PaymentMethod method, decimal tendered,
        string customer = "", string note = "",
        UserAccount? cashier = null, WorkSession? workSession = null)
    {
        var items = cart.Lines
            .Select(l => new OrderItem(
                l.Product.Name,
                l.UnitPrice,
                l.Quantity,
                l.Note,
                l.Product.Id,
                l.Product.Price,
                l.SelectedOptions.Select(ToOrderOption).ToList(),
                l.ComboComponents.Select(component => new OrderItemComboComponent(
                    component.SlotId,
                    component.SlotLabel,
                    component.ProductId,
                    component.ProductName,
                    component.BasePrice,
                    component.SelectedOptions.Select(ToOrderOption).ToList(),
                    component.Note,
                    component.SlotIndex,
                    component.PriceAdjustment)).ToList(),
                cart.AppliedPrices.FirstOrDefault(x => x.ProductId == l.Product.Id),
                l.PriceOverride,
                l.InventoryOverride))
            .ToList();

        var change = Payment.ChangeDue(tendered, cart.Total);
        var now = placedAt;
        var paymentLine = new PaymentLine(Guid.NewGuid().ToString("N"), method, cart.Total,
            method == PaymentMethod.Cash ? tendered : 0m, method == PaymentMethod.Cash ? change : 0m,
            PaymentLineStatus.Succeeded,
            method == PaymentMethod.Cash ? PaymentConfirmationSource.Cash : PaymentConfirmationSource.Manual,
            now, cashier?.Id ?? "legacy");

        return new Order(
            code, placedAt, items,
            cart.Subtotal, cart.VatRate, cart.Tax, cart.Total,
            method, tendered, change,
            OrderStatus.Paid, string.IsNullOrWhiteSpace(customer) ? cart.CustomerSnapshot?.DisplayName ?? cart.Reservation?.CustomerName ?? "" : customer, note,
            cashier?.Id, cashier?.DisplayName ?? "", workSession?.Id,
            workSession?.RoleId ?? cashier?.RoleId,
            workSession?.RoleName ?? cashier?.RoleName ?? "", [paymentLine],
            cart.DiscountTotal, cart.NetSubtotal, cart.Adjustments.ToList(), cart.CustomerSnapshot, cart.DiningTable,
            cart.SalesChannel, cart.BranchId, cart.ServiceChargeTotal, cart.TaxableServiceChargeTotal,
            cart.AppliedServiceCharges.ToList(), ReservationSnapshot: cart.Reservation,
            Source: cart.Source == OrderSource.Counter && cart.DiningTable is not null ? OrderSource.Table : cart.Source,
            VatMode: cart.VatMode, VatPolicyRevision: cart.VatPolicyRevision);
    }

    public static Order FromPaymentSession(
        Cart cart, string code, DateTimeOffset placedAt, PaymentSession payment,
        string customer = "", string note = "", UserAccount? cashier = null, WorkSession? workSession = null)
    {
        if (payment.Status != PaymentSessionStatus.Paid || payment.PaidAmount != payment.Total)
            throw new InvalidOperationException("Phiên thanh toán chưa hoàn tất.");
        if (!string.Equals(payment.OrderCode, code, StringComparison.Ordinal) || payment.Total != cart.Total
            || (!string.IsNullOrWhiteSpace(payment.SnapshotKey) && payment.SnapshotKey != cart.PaymentSnapshotKey()))
            throw new InvalidOperationException("Phiên thanh toán không khớp snapshot đơn hàng.");

        var aggregateMethod = payment.Lines.Count > 1 ? PaymentMethod.Combined : payment.Lines[0].Method;
        var cashLines = payment.Lines.Where(line => line.Method == PaymentMethod.Cash).ToList();
        var order = From(cart, code, placedAt, aggregateMethod,
            cashLines.Sum(line => line.Tendered), customer, note, cashier, workSession) with
        {
            CashierId = payment.CashierId,
            CashierName = payment.CashierName,
            WorkSessionId = payment.WorkSessionId
        };
        return order with
        {
            Change = cashLines.Sum(line => line.Change),
            Payments = payment.Lines.ToList()
        };
    }

    private static OrderItemOption ToOrderOption(CartSelectedOption option) => new(
        option.GroupId,
        option.GroupLabel,
        option.ValueId,
        option.ValueLabel,
        option.PriceAdjustment);
}

public interface IOrderStore
{
    /// <summary>The next order code. The store keeps its own counter so two machines cannot collide.</summary>
    Task<string> NextCodeAsync();

    Task SaveAsync(Order order);

    Task SavePaymentSessionAsync(PaymentSession session) => Task.CompletedTask;
    Task<PaymentSession?> FindPaymentSessionAsync(string orderCode) => Task.FromResult<PaymentSession?>(null);
    Task<PaymentSession?> FindOpenPaymentSessionAsync(string cashierId, string workSessionId) => Task.FromResult<PaymentSession?>(null);
    Task SavePaidAsync(Order order, PaymentSession session) => SaveAsync(order);

    /// <summary>Orders of one day, newest first.</summary>
    Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date);

    Task<IReadOnlyList<Order>> ByCustomerAsync(string customerId, int limit = 25) => Task.FromResult<IReadOnlyList<Order>>([]);
    Task<CustomerPurchaseSummary> CustomerSummaryAsync(string customerId) => Task.FromResult(new CustomerPurchaseSummary(customerId, 0, 0m, null));

    Task<int> CountByDateAsync(DateOnly date);

}
