using System.Text;

namespace Pos.Core;

/// <summary>
/// Renders receipt content for a thermal printer. Text only - it knows nothing about
/// a USB port, Bluetooth or ESC/POS, so it is testable without a printer.
/// </summary>
public static class Receipt
{
    /// <summary>Characters per line: 32 for 58mm paper, 48 for 80mm paper.</summary>
    public const int Width58 = 32;
    public const int Width80 = 48;

    public static string Render(Order order, string shopName, int width = Width58) =>
        Render(ReceiptSnapshot.FromOrder(order, ReceiptInvoiceSettings.Default with { Seller = new SellerSnapshot(shopName), Printer = new PrinterProfile(PaperWidth: width) }));

    public static string Render(ReceiptSnapshot snapshot, bool isReprint = false, int reprintCount = 0)
    {
        var width = snapshot.PaperWidth <= Width58 ? Width58 : Width80;
        var sb = new StringBuilder();

        if (!string.IsNullOrWhiteSpace(snapshot.Seller.DisplayName))
            sb.AppendLine(Center(snapshot.Seller.DisplayName.ToUpperInvariant(), width));
        if (!string.IsNullOrWhiteSpace(snapshot.Seller.Address)) sb.AppendLine(Center(snapshot.Seller.Address, width));
        if (!string.IsNullOrWhiteSpace(snapshot.Seller.TaxCode)) sb.AppendLine(Center($"MST: {snapshot.Seller.TaxCode}", width));
        if (!string.IsNullOrWhiteSpace(snapshot.Seller.Phone)) sb.AppendLine(Center($"ĐT: {snapshot.Seller.Phone}", width));
        sb.AppendLine(Center(isReprint ? $"BẢN IN LẠI #{reprintCount}" : "HOÁ ĐƠN BÁN HÀNG", width));
        sb.AppendLine(new string('-', width));

        sb.AppendLine(Pair(snapshot.OrderCode, snapshot.PaidAt.ToString("dd/MM/yyyy HH:mm"), width));
        if (!string.IsNullOrWhiteSpace(snapshot.CashierName)) sb.AppendLine(Truncate($"Thu ngân: {snapshot.CashierName}", width));
        if (!string.IsNullOrWhiteSpace(snapshot.Customer))
            sb.AppendLine(Truncate($"Khách: {snapshot.Customer}", width));
        // Service mode printed from the captured snapshot: `Mang đi`, `Tại chỗ`, `Giao hàng` or the table name.
        if (!string.IsNullOrWhiteSpace(snapshot.ServiceLabel))
            sb.AppendLine(Truncate($"Phục vụ: {snapshot.ServiceLabel}", width));
        sb.AppendLine(new string('-', width));

        foreach (var item in snapshot.Items)
        {
            // The item name owns the full line; the next line carries "qty x unit price" and the amount.
            // Folded into one line, a long Vietnamese name gets cut off.
            sb.AppendLine(Truncate(item.Name, width));
            sb.AppendLine(Pair(
                $"  {item.Quantity} x {Money.Amount(item.UnitPrice)}",
                Money.Format(item.LineTotal), width));

            foreach (var option in item.Options)
            {
                var price = option.PriceAdjustment == 0m ? "" : $" {SignedAmount(option.PriceAdjustment)}";
                sb.AppendLine(Truncate($"  - {option.GroupLabel}: {option.ValueLabel}{price}", width));
            }

            foreach (var component in item.ComboComponents)
            {
                var slotNumber = item.ComboComponents.Count(other => other.SlotId == component.SlotId) > 1 ? $" #{component.SlotIndex + 1}" : "";
                var surcharge = component.PriceAdjustment == 0m ? "" : $" {SignedAmount(component.PriceAdjustment)}";
                sb.AppendLine(Truncate($"  * {component.SlotLabel}{slotNumber}: {component.ProductName}{surcharge}", width));
                foreach (var option in component.Options)
                {
                    var price = option.PriceAdjustment == 0m ? "" : $" {SignedAmount(option.PriceAdjustment)}";
                    sb.AppendLine(Truncate($"    - {option.GroupLabel}: {option.ValueLabel}{price}", width));
                }
                if (!string.IsNullOrWhiteSpace(component.Note))
                    sb.AppendLine(Truncate($"    ({component.Note})", width));
            }

            if (!string.IsNullOrWhiteSpace(item.Note))
                sb.AppendLine(Truncate($"  ({item.Note})", width));
        }

        sb.AppendLine(new string('-', width));
        if (snapshot.BasePriceSubtotal > 0m && snapshot.BasePriceSubtotal != snapshot.Subtotal)
            sb.AppendLine(Pair("Giá niêm yết", Money.Format(snapshot.BasePriceSubtotal), width));
        sb.AppendLine(Pair("Tạm tính", Money.Format(snapshot.Subtotal), width));
        foreach (var adjustment in snapshot.Adjustments)
        {
            var label = adjustment.Source switch
            {
                PriceAdjustmentSource.Coupon when !string.IsNullOrWhiteSpace(adjustment.CouponCodeMasked) => $"Coupon {adjustment.CouponCodeMasked}",
                PriceAdjustmentSource.Promotion => "KM " + adjustment.Label,
                PriceAdjustmentSource.Loyalty => "Điểm thành viên",
                _ => adjustment.Label
            };
            sb.AppendLine(Pair(label, "-" + Money.Format(adjustment.Amount), width));
        }
        if (snapshot.DiscountTotal > 0m) sb.AppendLine(Pair("Tổng giảm", "-" + Money.Format(snapshot.DiscountTotal), width));
        foreach (var charge in snapshot.ServiceCharges)
            sb.AppendLine(Pair("Phụ thu " + charge.RuleName, Money.Format(charge.Amount), width));
        // A captured effective rate of exactly 0% omits the transactional VAT row (presentation only; data is kept).
        if (Vat.ShowTransactionalRow(snapshot.VatRate))
            sb.AppendLine(Pair(snapshot.VatMode == VatPricingMode.TaxInclusive
                ? $"Đã gồm VAT {Vat.ToPercentage(snapshot.VatRate):0.##}%"
                : $"Thuế VAT {Vat.ToPercentage(snapshot.VatRate):0.##}%", Money.Format(snapshot.Tax), width));
        sb.AppendLine(Pair("TỔNG CỘNG", Money.Format(snapshot.Total), width));

        if (snapshot.Payments.Count > 0)
        {
            sb.AppendLine(new string('-', width));
            foreach (var payment in snapshot.Payments)
            {
                sb.AppendLine(Pair(payment.Label, Money.Format(payment.Amount), width));
                if (payment.Tendered > 0m)
                {
                    sb.AppendLine(Pair("  Khách đưa", Money.Format(payment.Tendered), width));
                    sb.AppendLine(Pair("  Tiền thối", Money.Format(payment.Change), width));
                }
                if (!string.IsNullOrWhiteSpace(payment.SafeReference))
                    sb.AppendLine(Truncate($"  Mã: {payment.SafeReference}", width));
            }
        }

        if (!string.IsNullOrWhiteSpace(snapshot.Note))
        {
            sb.AppendLine(new string('-', width));
            sb.AppendLine(Truncate(snapshot.Note, width));
        }

        if (!string.IsNullOrWhiteSpace(snapshot.Footer.ContactLabel) || !string.IsNullOrWhiteSpace(snapshot.ContactQrPayload))
        {
            sb.AppendLine(new string('-', width));
            if (!string.IsNullOrWhiteSpace(snapshot.Footer.ContactLabel)) sb.AppendLine(Truncate(snapshot.Footer.ContactLabel, width));
            if (!string.IsNullOrWhiteSpace(snapshot.ContactQrPayload)) sb.AppendLine(Truncate($"QR LH: {snapshot.ContactQrPayload}", width));
        }

        sb.AppendLine(new string('-', width));
        sb.AppendLine(Center(string.IsNullOrWhiteSpace(snapshot.Footer.ThankYouText) ? "Cam on quy khach!" : snapshot.Footer.ThankYouText, width));

        return sb.ToString();
    }

    private static string SignedAmount(decimal amount) => amount > 0m ? $"+{Money.Format(amount)}" : Money.Format(amount);


    /// <summary>Left label, right amount, padding in between. A label that does not fit is truncated.</summary>
    internal static string Pair(string left, string right, int width)
    {
        if (right.Length >= width) return Truncate(right, width);

        var room = width - right.Length - 1;
        if (room < 1) return Truncate(right, width);

        var l = left.Length > room ? left[..room] : left;
        return l.PadRight(width - right.Length) + right;
    }

    internal static string Center(string text, int width)
    {
        var t = Truncate(text, width);
        var pad = (width - t.Length) / 2;
        return new string(' ', pad) + t;
    }

    internal static string Truncate(string text, int width) =>
        text.Length <= width ? text : text[..width];
}
