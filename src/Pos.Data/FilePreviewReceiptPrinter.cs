using System.Text;
using Pos.Core;

namespace Pos.Data;

/// <summary>
/// Writes the receipt to a file instead of pushing it to a printer.
///
/// This is the only provable print path without hardware.
/// The content and the ESC/POS byte stream are correct and tested; what is missing is the
/// **transport** to the printer, which depends on the real device:
///   - Windows: open the driver's virtual COM port, or write straight to the printer share.
///   - Android: Bluetooth SPP (BluetoothSocket) or USB Host.
///   - Network printer: TCP to port 9100.
/// Replace this class with one that opens that port and printing works, with no change above.
/// </summary>
public sealed class FilePreviewReceiptPrinter : IReceiptPrinter
{
    private readonly string _folder;
    private readonly string _shopName;
    private readonly Encoding _encoding;

    public FilePreviewReceiptPrinter(string folder, string shopName)
    {
        _folder = folder;
        _shopName = shopName;

        // Thermal printers sold in Vietnam usually accept CP1258. .NET does not load
        // legacy code pages by default, so they are registered; a printer without it falls back to UTF-8.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        _encoding = TryGet(1258) ?? Encoding.UTF8;
    }

    private static Encoding? TryGet(int codePage)
    {
        try { return Encoding.GetEncoding(codePage); }
        catch (NotSupportedException) { return null; }
        catch (ArgumentException) { return null; }
    }

    public Task PrintAsync(Order order) => SendLegacyAsync(order);

    public async Task<PrinterSendResult> SendRawAsync(byte[] payload, PrinterProfile profile, string documentName, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_folder);
        var safeName = string.Join("_", documentName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        var path = Path.Combine(_folder, $"{safeName}.raw.bin");
        await File.WriteAllBytesAsync(path, payload, cancellationToken).ConfigureAwait(false);
        return PrinterSendResult.Printed();
    }

    public async Task<PrinterSendResult> SendAsync(PrintJob job, ReceiptSnapshot snapshot, PrinterProfile profile, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(_folder);

        var name = $"{snapshot.OrderCode.Replace('/', '-')}-{job.Reason.ToString().ToLowerInvariant()}-{job.Attempts}";
        var encoding = TryGet(profile.CodePage) ?? _encoding;
        var reprint = job.Reason == PrintJobReason.Reprint;

        await File.WriteAllTextAsync(
            Path.Combine(_folder, $"{name}.txt"),
            EscPos.Normalize(Receipt.Render(snapshot, reprint, job.ReprintCount), encoding),
            encoding,
            cancellationToken);

        await File.WriteAllBytesAsync(
            Path.Combine(_folder, $"{name}.bin"),
            EscPos.Build(snapshot, encoding, profile.OpenCashDrawer, reprint, job.ReprintCount),
            cancellationToken);

        return PrinterSendResult.Printed();
    }

    private async Task SendLegacyAsync(Order order)
    {
        Directory.CreateDirectory(_folder);

        var name = order.Code.Replace('/', '-');
        var snapshot = ReceiptSnapshot.FromOrder(order, ReceiptInvoiceSettings.Default with { Seller = new SellerSnapshot(_shopName) });

        await File.WriteAllTextAsync(
            Path.Combine(_folder, $"{name}.txt"),
            EscPos.Normalize(Receipt.Render(snapshot), _encoding),
            _encoding);

        await File.WriteAllBytesAsync(
            Path.Combine(_folder, $"{name}.bin"),
            EscPos.Build(order, _shopName, _encoding, openDrawer: false));
    }
}
