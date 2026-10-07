namespace Pos.Core;

/// <summary>Purpose-bound sales hydration for the bounded base-price/options/VAT draft tranche.
/// Not a write payload, price proof for future commands, paid receipt or general CartJson export.</summary>
public sealed record LanSalesBillLine(Product Product, int Quantity,
    IReadOnlyList<CartSelectedOption> SelectedOptions, string Note);
public sealed record LanSalesBillSnapshot(string BillId, string OrderCode, int Revision,
    OpenBillState State, IReadOnlyList<LanSalesBillLine> Lines, decimal VatRate, decimal Total,
    DiningTableSnapshot? DiningTable = null, ReservationSnapshot? Reservation = null,
    IReadOnlyList<PriceAdjustment>? Adjustments = null)
{
    public static LanSalesBillSnapshot? FromBill(OpenBill bill)
    {
        if (bill.State is not (OpenBillState.Open or OpenBillState.PaymentInProgress)) return null;
        var cart = bill.RestoreCart();
        if (cart.CustomerSnapshot is not null ||
            cart.AppliedPrices.Count != 0 || cart.AppliedServiceCharges.Count != 0 ||
            cart.Source != OrderSource.Counter || cart.BranchId != "*" ||
            cart.SalesChannel is not (SalesChannel.Takeaway or SalesChannel.DineIn) ||
            cart.Lines.Any(line => line.IsCombo || line.OverrideUnitPrice is not null ||
                line.ScheduledUnitPrice is not null || line.PriceOverride is not null || line.InventoryOverride is not null ||
                line.PreparationStatus != PreparationLineStatus.New)) return null;
        // A booking is carried through: the Client cannot price or decide anything with it, but it must be able to
        // name the booking on a deposit command, and the projection must reproduce the same payment snapshot key.
        // Discounts travel the same way: the Server computed them, and the Client only displays them.
        return new(bill.Id, bill.OrderCode, bill.Revision, bill.State,
            cart.Lines.Select(line => new LanSalesBillLine(line.Product, line.Quantity, line.SelectedOptions, line.Note)).ToArray(),
            cart.VatRate, cart.Total, cart.DiningTable, cart.Reservation, cart.Adjustments.ToArray());
    }

    public OpenBill RestoreBill()
    {
        if (string.IsNullOrWhiteSpace(BillId) || string.IsNullOrWhiteSpace(OrderCode) || Revision < 0 ||
            State is not (OpenBillState.Open or OpenBillState.PaymentInProgress) ||
            Lines is null or { Count: < 1 or > 32 } || VatRate is < 0 or > 1 || Total < 0)
            throw new InvalidOperationException("Dữ liệu bill từ máy chủ không hợp lệ.");
        if (Reservation is { } reservation && !ValidReservation(reservation))
            throw new InvalidOperationException("Dữ liệu booking từ máy chủ không hợp lệ.");
        var cart = new Cart();
        cart.SetVatRate(VatRate);
        foreach (var line in Lines)
        {
            if (line is null || line.Product is null || line.Product.Price < 0 || line.Quantity is < 1 or > 100 ||
                line.SelectedOptions is null or { Count: > 64 } || line.Note is null or { Length: > 500 } ||
                line.SelectedOptions.Any(option => option is null))
                throw new InvalidOperationException("Dữ liệu dòng món từ máy chủ không hợp lệ.");
            cart.AddConfigured(line.Product, line.SelectedOptions, line.Note, line.Quantity);
        }
        if (DiningTable is not null) cart.AttachDiningTable(DiningTable);
        if (Reservation is not null) cart.AttachReservation(Reservation);
        // Discounts are replayed exactly as the Server computed them: the cart stores the adjustment as given, so the
        // payment snapshot key survives the round trip and a later settle still describes the same money.
        if (Adjustments is { Count: > 0 } adjustments)
        {
            if (adjustments.Count > 8 || adjustments.Any(adjustment => adjustment is null || !ValidAdjustment(adjustment)))
                throw new InvalidOperationException("Dữ liệu giảm giá từ máy chủ không hợp lệ.");
            foreach (var adjustment in adjustments) cart.ApplyAdjustment(adjustment);
        }
        cart.AssignOrderCode(OrderCode);
        if (cart.Total != Total) throw new InvalidOperationException("Tổng bill không khớp dữ liệu máy chủ.");
        return OpenBill.Capture(BillId, cart, Revision) with { State = State };
    }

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
