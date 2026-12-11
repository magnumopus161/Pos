using System.Text;
using Pos.Core;

namespace Pos.Data;

/// <summary>
/// Ghi hoá đơn ra file thay vì đẩy ra máy in.
///
/// ponytail: đây là bản in duy nhất kiểm chứng được nếu không có phần cứng.
/// Nội dung và luồng byte ESC/POS đã đúng và có test; thứ còn thiếu là
/// **đường truyền** tới máy in, mà nó phụ thuộc máy thật:
///   - Windows: mở cổng COM ảo của driver, hoặc ghi thẳng vào share máy in.
///   - Android: SPP Bluetooth (BluetoothSocket) hoặc USB Host.
///   - Máy in mạng: TCP tới cổng 9100.
/// Thay lớp này bằng lớp mở đúng cổng đó là in được, không phải sửa gì ở trên.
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

        // Máy in nhiệt bán ở Việt Nam thường nhận CP1258. .NET không nạp sẵn
        // các bảng mã cũ nên phải đăng ký; máy nào không nhận thì lùi về UTF-8.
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
