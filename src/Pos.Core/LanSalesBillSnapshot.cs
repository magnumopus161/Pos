namespace Pos.Core;

/// <summary>Purpose-bound sales hydration for the bounded base-price/options/VAT draft tranche.
/// Not a write payload, price proof for future commands, paid receipt or general CartJson export.</summary>
public sealed record LanSalesBillLine(Product Product, int Quantity,
    IReadOnlyList<CartSelectedOption> SelectedOptions, string Note);
public sealed record LanSalesBillSnapshot(string BillId, string OrderCode, int Revision,
    OpenBillState State, IReadOnlyList<LanSalesBillLine> Lines, decimal VatRate, decimal Total,
    DiningTableSnapshot? DiningTable = null)
{
    public static LanSalesBillSnapshot? FromBill(OpenBill bill)
    {
        if (bill.State is not (OpenBillState.Open or OpenBillState.PaymentInProgress)) return null;
        var cart = bill.RestoreCart();
        if (cart.CustomerSnapshot is not null || cart.Reservation is not null || cart.Adjustments.Count != 0 ||
            cart.AppliedPrices.Count != 0 || cart.AppliedServiceCharges.Count != 0 ||
            cart.Source != OrderSource.Counter || cart.BranchId != "*" ||
            cart.SalesChannel is not (SalesChannel.Takeaway or SalesChannel.DineIn) ||
            cart.Lines.Any(line => line.IsCombo || line.OverrideUnitPrice is not null ||
                line.ScheduledUnitPrice is not null || line.PriceOverride is not null || line.InventoryOverride is not null ||
                line.PreparationStatus != PreparationLineStatus.New)) return null;
        return new(bill.Id, bill.OrderCode, bill.Revision, bill.State,
            cart.Lines.Select(line => new LanSalesBillLine(line.Product, line.Quantity, line.SelectedOptions, line.Note)).ToArray(),
            cart.VatRate, cart.Total, cart.DiningTable);
    }

    public OpenBill RestoreBill()
    {
        if (string.IsNullOrWhiteSpace(BillId) || string.IsNullOrWhiteSpace(OrderCode) || Revision < 0 ||
            State is not (OpenBillState.Open or OpenBillState.PaymentInProgress) ||
            Lines is null or { Count: < 1 or > 32 } || VatRate is < 0 or > 1 || Total < 0)
            throw new InvalidOperationException("Dữ liệu bill từ máy chủ không hợp lệ.");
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
        cart.AssignOrderCode(OrderCode);
        if (cart.Total != Total) throw new InvalidOperationException("Tổng bill không khớp dữ liệu máy chủ.");
        return OpenBill.Capture(BillId, cart, Revision) with { State = State };
    }
}
