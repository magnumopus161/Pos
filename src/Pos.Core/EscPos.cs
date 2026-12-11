using System.Globalization;
using System.Text;

namespace Pos.Core;

/// <summary>
/// Đóng gói nội dung hoá đơn thành luồng byte ESC/POS.
/// Không mở cổng, không nói chuyện với thiết bị — phần đó là việc của
/// <see cref="IReceiptPrinter"/> trên từng nền tảng.
/// </summary>
public static class EscPos
{
    private const byte ESC = 0x1B;
    private const byte GS = 0x1D;

    public static readonly byte[] Init = [ESC, (byte)'@'];
    public static readonly byte[] AlignLeft = [ESC, (byte)'a', 0];
    public static readonly byte[] AlignCenter = [ESC, (byte)'a', 1];
    public static readonly byte[] Feed3 = [ESC, (byte)'d', 3];

    /// <summary>Cắt giấy một phần — chừa mép để tờ bill không rơi xuống sàn.</summary>
    public static readonly byte[] PartialCut = [GS, (byte)'V', 1];

    /// <summary>Đá mở ngăn kéo tiền qua chân 2 của cổng RJ11 trên máy in.</summary>
    public static readonly byte[] OpenDrawer = [ESC, (byte)'p', 0, 25, 250];

    /// <summary>
    /// Máy in nhiệt không nói UTF-8. Máy bán ở Việt Nam thường nhận CP1258;
    /// một số đời chỉ có bảng mã riêng, phải thử với đúng máy của quán.
    /// Truyền encoding vào để tầng này không phải đoán.
    /// </summary>
    public static byte[] Build(Order order, string shopName, Encoding encoding,
                               int width = Receipt.Width58, bool openDrawer = false) =>
        Build(ReceiptSnapshot.FromOrder(order, ReceiptInvoiceSettings.Default with { Seller = new SellerSnapshot(shopName), Printer = new PrinterProfile(PaperWidth: width) }),
            encoding,
            openDrawer && (order.Method == PaymentMethod.Cash || order.Payments.Any(line => line.IsCash && line.Status == PaymentLineStatus.Succeeded)));

    public static byte[] Build(ReceiptSnapshot snapshot, Encoding encoding, bool openDrawer = false, bool isReprint = false, int reprintCount = 0)
    {
        var body = Normalize(Receipt.Render(snapshot, isReprint, reprintCount), encoding);

        var bytes = new List<byte>();
        bytes.AddRange(Init);
        bytes.AddRange(AlignLeft);
        bytes.AddRange(encoding.GetBytes(body));
        bytes.AddRange(Feed3);
        bytes.AddRange(PartialCut);

        // Chỉ mở ngăn kéo khi tầng gọi đã xác nhận giao dịch có thành phần tiền mặt.
        if (CashDrawerFeature.Enabled && openDrawer)
            bytes.AddRange(OpenDrawer);

        return [.. bytes];
    }

    /// <summary>Dấu tạo chữ cái: mũ (ê ô â), á trăng (ă), móc (ơ ư).</summary>
    private static readonly char[] LetterModifiers = ['̂', '̆', '̛'];

    /// <summary>
    /// CP1258 không có ô cho ký tự dựng sẵn hai dấu — "ữ", "ắ", "ể" ra hết thành '?'.
    ///
    /// Nhưng NFD toàn phần cũng hỏng: bảng mã này chỉ có **dấu thanh** rời
    /// (huyền sắc hỏi ngã nặng), còn dấu mũ và dấu móc thì không. Nên phải tách
    /// đúng một nửa: giữ ê/ô/ă/ơ/ư dựng sẵn, chỉ đẩy dấu thanh ra sau.
    /// Đúng bằng cách Windows dựng tiếng Việt trên bảng mã này.
    /// </summary>
    public static string Normalize(string text, Encoding encoding)
    {
        if (encoding.CodePage != 1258) return text;

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposed.Length + 8);

        var i = 0;
        while (i < decomposed.Length)
        {
            var start = i++;
            while (i < decomposed.Length &&
                   CharUnicodeInfo.GetUnicodeCategory(decomposed[i]) == UnicodeCategory.NonSpacingMark)
            {
                i++;
            }

            var letter = new StringBuilder().Append(decomposed[start]);
            var tones = new StringBuilder();

            for (var k = start + 1; k < i; k++)
                (LetterModifiers.Contains(decomposed[k]) ? letter : tones).Append(decomposed[k]);

            sb.Append(letter.ToString().Normalize(NormalizationForm.FormC)).Append(tones);
        }

        return sb.ToString();
    }
}

public interface IReceiptPrinter
{
    /// <summary>In hoá đơn. Ném lỗi nếu không tới được máy in — gọi bên ngoài phải bắt.</summary>
    Task PrintAsync(Order order);

    /// <summary>
    /// Gửi byte ESC/POS thô không phải hoá đơn (ví dụ xung mở két) tới máy in đã cấu hình. Adapter không hỗ
    /// trợ lệnh thô phải fail closed thay vì im lặng thành công.
    /// </summary>
    Task<PrinterSendResult> SendRawAsync(byte[] payload, PrinterProfile profile, string documentName, CancellationToken cancellationToken = default)
        => Task.FromResult(PrinterSendResult.Failed("Adapter máy in này không hỗ trợ lệnh thô."));

    async Task<PrinterSendResult> SendAsync(PrintJob job, ReceiptSnapshot snapshot, PrinterProfile profile, CancellationToken cancellationToken = default)
    {
        var firstPayment = snapshot.Payments.Count > 0 ? snapshot.Payments[0] : null;
        await PrintAsync(new Order(snapshot.OrderCode, snapshot.PaidAt, snapshot.Items, snapshot.Subtotal, snapshot.VatRate, snapshot.Tax, snapshot.Total,
            PaymentMethod.Cash, firstPayment?.Tendered ?? snapshot.Total, firstPayment?.Change ?? 0m,
            OrderStatus.Paid, snapshot.Customer, snapshot.Note, CashierName: snapshot.CashierName, WorkSessionId: snapshot.WorkSessionId,
            DiscountTotal: snapshot.DiscountTotal, NetSubtotal: snapshot.Subtotal - snapshot.DiscountTotal, Adjustments: snapshot.Adjustments,
            SalesChannel: snapshot.SalesChannel, VatMode: snapshot.VatMode));
        return PrinterSendResult.Printed();
    }
}
