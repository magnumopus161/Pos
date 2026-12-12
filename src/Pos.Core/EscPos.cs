using System.Globalization;
using System.Text;

namespace Pos.Core;

/// <summary>
/// Packs receipt content into an ESC/POS byte stream.
/// It never opens a port and never talks to the device - that is the job of
/// <see cref="IReceiptPrinter"/> on each platform.
/// </summary>
public static class EscPos
{
    private const byte ESC = 0x1B;
    private const byte GS = 0x1D;

    public static readonly byte[] Init = [ESC, (byte)'@'];
    public static readonly byte[] AlignLeft = [ESC, (byte)'a', 0];
    public static readonly byte[] AlignCenter = [ESC, (byte)'a', 1];
    public static readonly byte[] Feed3 = [ESC, (byte)'d', 3];

    /// <summary>Partial paper cut - leaves a margin so the bill does not drop to the floor.</summary>
    public static readonly byte[] PartialCut = [GS, (byte)'V', 1];

    /// <summary>Kicks the cash drawer open through pin 2 of the printer RJ11 port.</summary>
    public static readonly byte[] OpenDrawer = [ESC, (byte)'p', 0, 25, 250];

    /// <summary>
    /// Code table number of the <c>ESC t n</c> command. Without this command the printer uses the
    /// firmware default table (usually PC437/PC850), so CP1258 Vietnamese bytes come out as garbage
    /// even though the rest works. Numbers follow the Epson ESC/POS table; clone firmware can differ, test on the real device.
    /// </summary>
    private static readonly Dictionary<int, byte> CodeTableIndex = new()
    {
        [437] = 0,
        [850] = 2,
        [860] = 3,
        [863] = 4,
        [865] = 5,
        [737] = 14,
        [1252] = 16,
        [866] = 17,
        [852] = 18,
        [858] = 19,
        [874] = 21,
        [1250] = 45,
        [1251] = 46,
        [1253] = 47,
        [1254] = 48,
        [1255] = 49,
        [1256] = 50,
        [1257] = 51,
        [1258] = 54
    };

    /// <summary>Code table selection for the configured encoding; empty when the code page has no known number.</summary>
    public static byte[] SelectCodeTable(Encoding encoding) =>
        CodeTableIndex.TryGetValue(encoding.CodePage, out var index) ? [ESC, (byte)'t', index] : [];

    /// <summary>
    /// Thermal printers do not speak UTF-8. Printers sold in Vietnam usually accept CP1258; a few
    /// models only have their own code table, so the real shop device has to be tried.
    /// The encoding is passed in so this layer never has to guess.
    /// </summary>
    public static byte[] Build(Order order, string shopName, Encoding encoding,
                               int width = Receipt.Width58, bool openDrawer = false) =>
        Build(ReceiptSnapshot.FromOrder(order, ReceiptInvoiceSettings.Default with { Seller = new SellerSnapshot(shopName), Printer = new PrinterProfile(PaperWidth: width) }),
            encoding,
            openDrawer && (order.Method == PaymentMethod.Cash || order.Payments.Any(line => line.IsCash && line.Status == PaymentLineStatus.Succeeded)));

    public static byte[] Build(ReceiptSnapshot snapshot, Encoding encoding, bool openDrawer = false, bool isReprint = false, int reprintCount = 0)
    {
        var text = Receipt.Render(snapshot, isReprint, reprintCount);
        var normalized = Normalize(text, encoding);
        var body = CanEncode(normalized, encoding) ? normalized : ToAscii(text);

        var bytes = new List<byte>();
        bytes.AddRange(Init);
        bytes.AddRange(SelectCodeTable(encoding));
        bytes.AddRange(AlignLeft);
        bytes.AddRange(encoding.GetBytes(body));
        bytes.AddRange(Feed3);
        bytes.AddRange(PartialCut);

        // Only kick the drawer once the caller confirmed the sale carries cash.
        if (CashDrawerFeature.Enabled && openDrawer)
            bytes.AddRange(OpenDrawer);

        return [.. bytes];
    }

    /// <summary>Letter modifiers: circumflex (e o a), breve (a), horn (o u).</summary>
    private static readonly char[] LetterModifiers = ['̂', '̆', '̛'];

    /// <summary>
    /// Whether the printer code page can encode the whole content. A code page without Vietnamese
    /// diacritics (PC437/PC850...) prints question marks for accented text, so accents are stripped first.
    /// </summary>
    public static bool CanEncode(string text, Encoding encoding)
    {
        try
        {
            return encoding.GetString(encoding.GetBytes(text)) == text;
        }
        catch (Exception ex) when (ex is ArgumentException or EncoderFallbackException)
        {
            return false;
        }
    }

    /// <summary>Folds Vietnamese to ASCII (d, u) for printers that only have a basic Latin code page.</summary>
    public static string ToAscii(string text)
    {
        var folded = text.Replace('đ', 'd').Replace('Đ', 'D').Replace('₫', 'd').Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(folded.Length);
        foreach (var c in folded)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                sb.Append(c);
        }

        return sb.ToString();
    }

    /// <summary>
    /// CP1258 has no cell for a precomposed two-mark letter - "u with horn and tilde", "a with breve
    /// and acute", "e with circumflex and hook" all come out as '?'.
    ///
    /// Full NFD breaks too: this code page only has separated **tone** marks
    /// (grave, acute, hook, tilde, dot below) and no circumflex or horn. So the split has to be
    /// one-sided: keep precomposed e/o/a/o/u and push only the tone mark behind.
    /// </summary>
    public static string Normalize(string text, Encoding encoding)
    {
        // Any other code page: keep precomposed letters (CP1252/UTF-8 encode most of them).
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
    /// <summary>Prints the receipt. Throws when the printer cannot be reached - callers must catch.</summary>
    Task PrintAsync(Order order);

    /// <summary>
    /// Sends raw ESC/POS bytes that are not a receipt (for example a drawer kick) to the configured
    /// printer. Adapters without raw support must fail closed instead of silently succeeding.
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
