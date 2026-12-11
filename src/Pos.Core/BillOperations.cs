namespace Pos.Core;

public sealed record BillRevision(string Id, int Revision);
public sealed record BillSplitResult(OpenBill Source, OpenBill Target);

public static class BillOperations
{
    public static BillSplitResult Split(OpenBill source, IReadOnlyDictionary<int, int> quantities, string targetCode)
    {
        RequireOpen(source);
        var cart = source.RestoreCart();
        RequirePortableDiscounts(cart);
        if (quantities.Count == 0 || quantities.Any(pair => pair.Key < 0 || pair.Key >= cart.Lines.Count
            || pair.Value < 0 || pair.Value > cart.Lines[pair.Key].Quantity))
            throw new InvalidOperationException("Số lượng tách không hợp lệ.");
        var remaining = new List<CartLine>();
        var moved = new List<CartLine>();
        for (var index = 0; index < cart.Lines.Count; index++)
        {
            var line = cart.Lines[index];
            var take = quantities.GetValueOrDefault(index);
            if (take > 0) moved.Add(Copy(line, take));
            if (take < line.Quantity) remaining.Add(Copy(line, line.Quantity - take));
        }
        if (moved.Count == 0 || remaining.Count == 0)
            throw new InvalidOperationException("Chọn ít nhất một món và giữ ít nhất một món ở bill gốc.");
        var ratio = cart.Subtotal == 0 ? (decimal)moved.Sum(line => line.Quantity) / cart.ItemCount
            : moved.Sum(line => line.LineTotal) / cart.Subtotal;
        var movedDiscounts = new List<PriceAdjustment>();
        var remainingDiscounts = new List<PriceAdjustment>();
        foreach (var discount in cart.Adjustments)
        {
            var amount = decimal.Floor(discount.Amount * ratio);
            if (amount > 0) movedDiscounts.Add(Allocate(discount, amount));
            if (discount.Amount - amount > 0) remainingDiscounts.Add(Allocate(discount, discount.Amount - amount));
        }
        // A split retains table/customer on the original. The new bill is takeaway until explicitly assigned.
        // An unassigned dine-in (`Tại chỗ`) bill splits into two `Tại chỗ` bills; a table bill keeps the old rule.
        var original = FromLines(source.Id, source.OrderCode, source.Revision, remaining, remainingDiscounts,
            cart.VatPolicy, cart.CustomerSnapshot, cart.DiningTable, cart.SalesChannel);
        var target = FromLines(targetCode, targetCode, 0, moved, movedDiscounts, cart.VatPolicy, cart.CustomerSnapshot, null,
            cart.DiningTable is null ? cart.SalesChannel : SalesChannel.Takeaway);
        return new(original, target);
    }

    public static OpenBill Merge(OpenBill target, IReadOnlyList<OpenBill> sources)
    {
        RequireOpen(target);
        if (sources.Count == 0 || sources.Select(bill => bill.Id).Append(target.Id).Distinct().Count() != sources.Count + 1)
            throw new InvalidOperationException("Chọn các bill nguồn khác nhau và khác bill đích.");
        var targetCart = target.RestoreCart();
        var carts = sources.Select(source => { RequireOpen(source); return source.RestoreCart(); }).Prepend(targetCart).ToArray();
        foreach (var cart in carts) RequirePortableDiscounts(cart);
        if (carts.Any(cart => cart.VatRate != targetCart.VatRate || cart.VatMode != targetCart.VatMode))
            throw new InvalidOperationException("Không gộp bill có thuế suất hoặc cách tính VAT khác nhau.");
        if (carts.Select(cart => cart.CustomerSnapshot?.Id).Where(id => id is not null).Distinct().Count() > 1)
            throw new InvalidOperationException("Các bill thuộc khách hàng khác nhau. Hãy xác nhận lại khách trước khi gộp.");
        return FromLines(target.Id, target.OrderCode, target.Revision,
            carts.SelectMany(cart => cart.Lines).Select(line => Copy(line, line.Quantity)).ToArray(),
            carts.SelectMany(cart => cart.Adjustments).Select(discount => Allocate(discount, discount.Amount)).ToArray(),
            targetCart.VatPolicy, carts.Select(cart => cart.CustomerSnapshot).FirstOrDefault(customer => customer is not null), targetCart.DiningTable,
            targetCart.SalesChannel);
    }

    private static PriceAdjustment Allocate(PriceAdjustment discount, decimal amount) => discount with
    { Id = Guid.NewGuid().ToString("N"), Amount = amount, RequestedValue = amount,
        Kind = PriceAdjustmentKind.FixedAmount, Allocations = [], Label = discount.Label + " (phân bổ)" };

    private static void RequirePortableDiscounts(Cart cart)
    {
        // External reservations cannot be duplicated across bills. Explicitly remove/reapply rather than silently losing them.
        if (cart.Adjustments.Any(discount => discount.Source is PriceAdjustmentSource.Coupon or PriceAdjustmentSource.Loyalty))
            throw new InvalidOperationException("Hãy bỏ coupon/đổi điểm trước khi tách hoặc gộp, rồi áp dụng lại trên bill nhận. Không nhân đôi reservation.");
    }

    public static void RequireOpen(OpenBill bill)
    {
        if (bill.State != OpenBillState.Open) throw new InvalidOperationException("Chỉ thao tác bill chưa thanh toán và không bị khóa.");
    }

    private static OpenBill FromLines(string id, string code, int revision, IReadOnlyList<CartLine> lines,
        IReadOnlyList<PriceAdjustment> discounts, VatPolicy vat, CustomerSnapshot? customer, DiningTableSnapshot? table,
        SalesChannel channel)
    {
        var cart = new Cart();
        // Split/merge keep the source bill's captured VAT policy and service mode; current Settings never reprice them.
        cart.RestoreOpenBill(new(lines, discounts, vat.Rate, customer, table, SalesChannel: table is not null ? SalesChannel.DineIn : channel,
            VatMode: vat.Mode, VatPolicyRevision: vat.Revision), code);
        return OpenBill.Capture(id, cart, revision);
    }

    private static CartLine Copy(CartLine line, int quantity) => new()
    { Product = line.Product, Quantity = quantity, Note = line.Note, SelectedOptions = line.SelectedOptions,
        ComboComponents = line.ComboComponents, PreparationStatus = line.PreparationStatus, OverrideUnitPrice = line.OverrideUnitPrice };
}
