using System.Text;

namespace Pos.Core;

/// <summary>
/// Dựng nội dung hoá đơn cho máy in nhiệt. Chỉ sinh chữ — không biết gì về
/// cổng USB, Bluetooth hay ESC/POS, nên test được mà không cần máy in.
/// </summary>
public static class Receipt
{
    /// <summary>Số ký tự một dòng: 32 cho giấy 58mm, 48 cho giấy 80mm.</summary>
    public const int Width58 = 32;
    public const int Width80 = 48;

    public static string Render(Order order, string shopName, int width = Width58)
    {
        var sb = new StringBuilder();

        sb.AppendLine(Center(shopName.ToUpperInvariant(), width));
        sb.AppendLine(Center("HOÁ ĐƠN BÁN HÀNG", width));
        sb.AppendLine(new string('-', width));

        sb.AppendLine(Pair(order.Code, order.PlacedAt.ToString("dd/MM/yyyy HH:mm"), width));
        if (!string.IsNullOrWhiteSpace(order.Customer))
            sb.AppendLine(Truncate($"Khách: {order.Customer}", width));
        sb.AppendLine(new string('-', width));

        foreach (var item in order.Items)
        {
            // Tên món chiếm cả dòng; dòng dưới mới là "sl x đơn giá" và thành tiền.
            // Gộp một dòng thì tên tiếng Việt dài sẽ bị cắt cụt.
            sb.AppendLine(Truncate(item.Name, width));
            sb.AppendLine(Pair(
                $"  {item.Quantity} x {Money.Amount(item.UnitPrice)}",
                Money.Amount(item.LineTotal), width));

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
        sb.AppendLine(Pair("Tam tinh", Money.Amount(order.Subtotal), width));
        sb.AppendLine(Pair($"Thue VAT {Vat.ToPercentage(order.VatRate):0.##}%", Money.Amount(order.Tax), width));
        sb.AppendLine(Pair("TONG CONG", Money.Amount(order.Total), width));

        if (order.Method == PaymentMethod.Cash)
        {
            sb.AppendLine(Pair("Khach dua", Money.Amount(order.Tendered), width));
            sb.AppendLine(Pair("Tien thoi", Money.Amount(order.Change), width));
        }
        else
        {
            sb.AppendLine(Pair("Thanh toan", MethodLabel(order.Method), width));
        }

        if (!string.IsNullOrWhiteSpace(order.Note))
        {
            sb.AppendLine(new string('-', width));
            sb.AppendLine(Truncate(order.Note, width));
        }

        sb.AppendLine(new string('-', width));
        sb.AppendLine(Center("Cam on quy khach!", width));

        return sb.ToString();
    }

    private static string SignedAmount(decimal amount) => amount > 0m ? $"+{Money.Amount(amount)}" : Money.Amount(amount);

    private static string MethodLabel(PaymentMethod m) => m switch
    {
        PaymentMethod.Card => "The",
        PaymentMethod.QrTransfer => "Chuyen khoan",
        PaymentMethod.EWallet => "Vi dien tu",
        _ => "Tien mat",
    };

    /// <summary>Nhãn bên trái, số bên phải, khoảng trắng lấp giữa. Quá dài thì cắt nhãn.</summary>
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
