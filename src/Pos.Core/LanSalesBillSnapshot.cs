namespace Pos.Core;

/// <summary>Purpose-bound, Server-authored sales hydration for the supported LAN bill contexts.
/// Carries display/routing identity and exact Server-computed pricing/adjustments, but is neither a write payload,
/// standalone price proof, paid receipt nor general CartJson export. Unsupported combo/override/preparation states fail closed.</summary>
public sealed record LanSalesBillLine(Product Product, int Quantity,
    IReadOnlyList<CartSelectedOption> SelectedOptions, string Note);
public sealed record LanSalesBillSnapshot(string BillId, string OrderCode, int Revision,
    OpenBillState State, IReadOnlyList<LanSalesBillLine> Lines, decimal VatRate, decimal Total,
    DiningTableSnapshot? DiningTable = null, ReservationSnapshot? Reservation = null,
    IReadOnlyList<PriceAdjustment>? Adjustments = null,
    OrderSource Source = OrderSource.Counter, SalesChannel SalesChannel = SalesChannel.Takeaway,
    string BranchId = "*", CustomerSnapshot? Customer = null,
    IReadOnlyList<AppliedPriceRuleSnapshot>? AppliedPrices = null,
    IReadOnlyList<AppliedServiceChargeSnapshot>? AppliedServiceCharges = null,
    VatPricingMode VatMode = VatPricingMode.TaxExclusive, long VatPolicyRevision = 0)
{
    public static LanSalesBillSnapshot? FromBill(OpenBill bill)
    {
        if (bill.State is not (OpenBillState.Open or OpenBillState.PaymentInProgress)) return null;
        var cart = bill.RestoreCart();
        // Still refused: everything whose PRICE the Client could not reproduce from the Server's own statement. A combo,
        // any price/inventory override and a kitchen-sent line each need per-line data this projection does not carry
        // yet, so the Server declines to hydrate such a bill for a LAN Client rather than show a wrong bill.
        if (cart.Lines.Any(line => line.IsCombo || line.OverrideUnitPrice is not null ||
                line.PriceOverride is not null || line.InventoryOverride is not null ||
                line.PreparationStatus != PreparationLineStatus.New)) return null;
        // Routing/identity metadata travels because it carries NO money of its own: order source, sales channel and
        // branch are only meaningful to pricing when a price book, a service-charge rule or a promotion matches them,
        // and every one of those materialises as AppliedPrices or AppliedServiceCharges - which the Server computed and
        // this projection now carries EXACTLY, so the Client reproduces the same total and the same payment snapshot
        // key without ever pricing anything itself. Without this a waiter/self-order/online bill, any bill in a
        // branch-configured shop, a customer bill, or any bill in a shop that uses price rules or service charges could
        // not be opened and paid on another register at all.
        // A booking is carried through: the Client cannot price or decide anything with it, but it must be able to
        // name the booking on a deposit command, and the projection must reproduce the same payment snapshot key.
        // Discounts travel the same way: the Server computed them, and the Client only displays them.
        return new(bill.Id, bill.OrderCode, bill.Revision, bill.State,
            cart.Lines.Select(line => new LanSalesBillLine(line.Product, line.Quantity, line.SelectedOptions, line.Note)).ToArray(),
            cart.VatRate, cart.Total, cart.DiningTable, cart.Reservation, cart.Adjustments.ToArray(),
            cart.Source, cart.SalesChannel, cart.BranchId, cart.CustomerSnapshot,
            cart.AppliedPrices.ToArray(), cart.AppliedServiceCharges.ToArray(), cart.VatMode, cart.VatPolicyRevision);
    }

    public OpenBill RestoreBill()
    {
        if (string.IsNullOrWhiteSpace(BillId) || string.IsNullOrWhiteSpace(OrderCode) || Revision < 0 ||
            State is not (OpenBillState.Open or OpenBillState.PaymentInProgress) ||
            Lines is null or { Count: < 1 or > 32 } || VatRate is < 0 or > 1 || Total < 0 ||
            !Enum.IsDefined(VatMode) || VatPolicyRevision < 0)
            throw new InvalidOperationException("Dữ liệu bill từ máy chủ không hợp lệ.");
        if (Reservation is { } reservation && !ValidReservation(reservation))
            throw new InvalidOperationException("Dữ liệu booking từ máy chủ không hợp lệ.");
        if (!Enum.IsDefined(Source) || !Enum.IsDefined(SalesChannel) || !ValidBranch(BranchId) ||
            (DiningTable is not null && SalesChannel != SalesChannel.DineIn))
            throw new InvalidOperationException("Nguồn đơn, kênh bán hoặc chi nhánh từ máy chủ không hợp lệ.");
        if (Customer is { } customer && !ValidCustomer(customer))
            throw new InvalidOperationException("Thông tin khách hàng từ máy chủ không hợp lệ.");
        if (AppliedPrices is { Count: > 0 } prices && !ValidAppliedPrices(prices))
            throw new InvalidOperationException("Giá theo quy tắc từ máy chủ không hợp lệ.");
        if (AppliedServiceCharges is { Count: > 0 } charges && !ValidAppliedServiceCharges(charges))
            throw new InvalidOperationException("Phụ phí dịch vụ từ máy chủ không hợp lệ.");
        var cart = new Cart();
        // The bill's captured VAT policy (rate + mode + revision) is replayed exactly; the Client never re-reads Settings.
        cart.SetVatPolicy(new VatPolicy(VatRate, VatMode, VatPolicyRevision));
        foreach (var line in Lines)
        {
            if (line is null || line.Product is null || line.Product.Price < 0 || line.Quantity is < 1 or > 100 ||
                line.SelectedOptions is null or { Count: > 64 } || line.Note is null or { Length: > 500 } ||
                line.SelectedOptions.Any(option => option is null))
                throw new InvalidOperationException("Dữ liệu dòng món từ máy chủ không hợp lệ.");
            cart.AddConfigured(line.Product, line.SelectedOptions, line.Note, line.Quantity);
        }
        // Routing/identity metadata is replayed exactly as the Server stated it, and the branch is configured with NO
        // price books and NO service-charge rules on purpose: the Client still cannot price anything, it only makes the
        // cart describe the same bill the Server priced (the payment snapshot key must survive the round trip).
        // This must happen BEFORE the table is attached, because attaching a table forces the dine-in channel; the
        // coherence check above guarantees the snapshot cannot ask for a table on a non-dine-in channel.
        cart.ConfigurePricing([], [], BranchId);
        cart.SetSalesChannel(SalesChannel);
        cart.SetSource(Source);
        if (DiningTable is not null) cart.AttachDiningTable(DiningTable);
        if (Reservation is not null) cart.AttachReservation(Reservation);
        if (Customer is not null) cart.AttachCustomer(Customer);
        // Discounts are replayed exactly as the Server computed them: the cart stores the adjustment as given, so the
        // payment snapshot key survives the round trip and a later settle still describes the same money.
        if (Adjustments is { Count: > 0 } adjustments)
        {
            if (adjustments.Count > 8 || adjustments.Any(adjustment => adjustment is null || !ValidAdjustment(adjustment)))
                throw new InvalidOperationException("Dữ liệu giảm giá từ máy chủ không hợp lệ.");
            foreach (var adjustment in adjustments) cart.ApplyAdjustment(adjustment);
        }
        cart.AssignOrderCode(OrderCode);
        // Server-computed pricing is applied LAST and without notifying: it is the only thing that makes the total and
        // the snapshot key of a priced shop / service-charged bill reproducible on a Client that owns no pricing rules.
        if ((AppliedPrices?.Count ?? 0) > 0 || (AppliedServiceCharges?.Count ?? 0) > 0)
            cart.ApplyServerPricing(AppliedPrices ?? [], AppliedServiceCharges ?? []);
        if (cart.Total != Total) throw new InvalidOperationException("Tổng bill không khớp dữ liệu máy chủ.");
        return OpenBill.Capture(BillId, cart, Revision) with { State = State };
    }

    /// <summary>A branch id is identity/routing only here: non-blank, trimmed, bounded and control-free. "*" is the
    /// default shop-wide value the cart itself uses.</summary>
    private static bool ValidBranch(string? value) =>
        value is not null && !string.IsNullOrWhiteSpace(value) && value == value.Trim() &&
        value.Length <= 128 && !value.Any(char.IsControl);

    /// <summary>The masked customer record is display/identity only: bounded text and a non-blank id. The Server keeps
    /// the real record and does any accrual itself, so this grants the Client nothing.</summary>
    private static bool ValidCustomer(CustomerSnapshot customer) =>
        Identifier(customer.Id, 128) && Text(customer.DisplayName, 128) &&
        Text(customer.MaskedPhone, 40) && Text(customer.TierName, 64);

    /// <summary>A Server-computed price: defined channel, non-negative money, coherent rule identity.</summary>
    private static bool ValidAppliedPrices(IReadOnlyList<AppliedPriceRuleSnapshot> prices) =>
        prices.Count <= 64 && prices.All(price => price is not null &&
            Identifier(price.RuleId, 128) && Text(price.RuleCode, 64) && Text(price.RuleName, 120) &&
            price.RuleVersion >= 0 && Identifier(price.ProductId, 128) &&
            price.CatalogUnitPrice is >= 0m and <= 1_000_000_000m &&
            price.AppliedUnitPrice is >= 0m and <= 1_000_000_000m &&
            Enum.IsDefined(price.Channel) && Text(price.BranchId, 128));

    /// <summary>A Server-computed service charge: defined kind/VAT treatment, non-negative money, bounded rules.</summary>
    private static bool ValidAppliedServiceCharges(IReadOnlyList<AppliedServiceChargeSnapshot> charges) =>
        charges.Count <= 16 && charges.All(charge => charge is not null &&
            Identifier(charge.RuleId, 128) && Text(charge.RuleCode, 64) && Text(charge.RuleName, 120) &&
            charge.RuleVersion >= 0 && Enum.IsDefined(charge.Kind) && Enum.IsDefined(charge.VatTreatment) &&
            charge.RequestedValue is >= 0m and <= 1_000_000_000m &&
            charge.Amount is >= 0m and <= 1_000_000_000m &&
            Enum.IsDefined(charge.Channel) && Text(charge.BranchId, 128));

    /// <summary>A Server-computed discount: defined kinds, bounded text, a positive amount and coherent allocations.</summary>
    private static bool ValidAdjustment(PriceAdjustment adjustment) =>
        Enum.IsDefined(adjustment.Source) && Enum.IsDefined(adjustment.Kind) &&
        adjustment.Amount > 0m && adjustment.Amount <= 1_000_000_000m &&
        adjustment.RequestedValue is >= 0m and <= 1_000_000_000m && adjustment.RuleVersion >= 0 &&
        Text(adjustment.Label, 120) && Text(adjustment.Reason, 500) &&
        Optional(adjustment.ActorId, 128) && Optional(adjustment.ApproverId, 128) &&
        Optional(adjustment.RuleId, 128) && Optional(adjustment.CouponCodeMasked, 128) &&
        adjustment.Allocations is { Count: <= 32 } &&
        adjustment.Allocations.All(allocation => allocation is not null && Identifier(allocation.LineId, 128) &&
            allocation.Amount > 0m && allocation.Amount <= 2_000_000_000m);

    /// <summary>The booking is display/identity only: bounded text, a non-negative balance and no side effects.</summary>
    private static bool ValidReservation(ReservationSnapshot reservation) =>
        Identifier(reservation.Id, 128) && Text(reservation.CustomerName, 128) && Text(reservation.MaskedPhone, 40) &&
        Optional(reservation.TableId, 128) && Optional(reservation.TableName, 128) &&
        Optional(reservation.AreaId, 128) && Optional(reservation.AreaName, 128) &&
        reservation.DepositBalance >= 0m && reservation.DepositBalance <= 1_000_000_000m;

    /// <summary>A blank identifier is not an identifier, even though it has length.</summary>
    private static bool Identifier(string? value, int maximum) =>
        value is not null && !string.IsNullOrWhiteSpace(value) && value == value.Trim() &&
        value.Length <= maximum && !value.Any(char.IsControl);


    private static bool Text(string? value, int maximum) =>
        value is not null && value.Length <= maximum && !value.Any(char.IsControl);

    private static bool Optional(string? value, int maximum) => value is null || Text(value, maximum);
}
