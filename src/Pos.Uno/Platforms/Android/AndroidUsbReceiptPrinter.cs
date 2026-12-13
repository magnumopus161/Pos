using Android.App;
using Android.Content;
using Android.Graphics;
using Android.Hardware.Usb;
using Android.OS;
using Pos.Core;
using Pos.Data;

namespace Pos.Uno.Platforms.Android;

/// <summary>ESC/POS receipt transport for USB host printers on Android.</summary>
public sealed class AndroidUsbReceiptPrinter : IReceiptPrinter
{
    private const string PermissionAction = "com.orkoi.pos.USB_PRINTER_PERMISSION";
    private readonly ProfileReceiptPrinter _fallback = new(
        System.IO.Path.Combine(global::Android.App.Application.Context.GetExternalFilesDir(null)?.AbsolutePath ?? global::Android.App.Application.Context.FilesDir?.AbsolutePath ?? ".", "receipts"),
        "ORKOI POS");

    public Task PrintAsync(Order order) => _fallback.PrintAsync(order);

    public async Task<PrinterSendResult> SendAsync(PrintJob job, ReceiptSnapshot snapshot, PrinterProfile profile, CancellationToken cancellationToken = default)
    {
        if (profile.AdapterType != PrinterAdapterType.UsbCom)
            return await _fallback.SendAsync(job, snapshot, profile, cancellationToken).ConfigureAwait(false);

        var payload = BuildRasterPayload(job, snapshot, profile);
        return await SendUsbAsync(payload, cancellationToken).ConfigureAwait(false);
    }

    public Task<PrinterSendResult> SendRawAsync(byte[] payload, PrinterProfile profile, string documentName, CancellationToken cancellationToken = default)
        => profile.AdapterType == PrinterAdapterType.UsbCom
            ? SendUsbAsync(payload, cancellationToken)
            : _fallback.SendRawAsync(payload, profile, documentName, cancellationToken);

    private static Task<PrinterSendResult> SendUsbAsync(byte[] payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var context = global::Android.App.Application.Context;
        var manager = context.GetSystemService(Context.UsbService) as UsbManager;
        if (manager is null)
            return Task.FromResult(PrinterSendResult.Failed("Android không khởi tạo được USB Host."));

        var device = manager.DeviceList?.Values.FirstOrDefault(IsPrinter);
        if (device is null)
            return Task.FromResult(PrinterSendResult.Failed("Không tìm thấy máy in USB. Kiểm tra cáp OTG và nguồn máy in."));

        if (!manager.HasPermission(device))
        {
            var intent = new Intent(PermissionAction).SetPackage(context.PackageName);
            var flags = PendingIntentFlags.UpdateCurrent;
            if (Build.VERSION.SdkInt >= BuildVersionCodes.S)
                flags |= PendingIntentFlags.Mutable;
            var pending = PendingIntent.GetBroadcast(context, 0, intent, flags);
            manager.RequestPermission(device, pending);
            return Task.FromResult(PrinterSendResult.Failed("Hãy cấp quyền USB trên POS, sau đó bấm In thử lại."));
        }

        using var connection = manager.OpenDevice(device);
        if (connection is null)
            return Task.FromResult(PrinterSendResult.Failed("Android không mở được máy in USB."));

        var usbInterface = Enumerable.Range(0, device.InterfaceCount)
            .Select(device.GetInterface)
            .FirstOrDefault(i => (int)i.InterfaceClass == 7);
        if (usbInterface is null || !connection.ClaimInterface(usbInterface, true))
            return Task.FromResult(PrinterSendResult.Failed("Không thể lấy giao diện in USB của thiết bị."));

        try
        {
            var activeInterface = usbInterface!;
            var endpoint = Enumerable.Range(0, activeInterface.EndpointCount)
                .Select(activeInterface.GetEndpoint)
                .FirstOrDefault(e => (int)e.Direction == 0 && (int)e.Type == 2);
            if (endpoint is null)
                return Task.FromResult(PrinterSendResult.Failed("Máy in USB không có cổng truyền dữ liệu Bulk OUT."));

            for (var offset = 0; offset < payload.Length; offset += 4096)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var count = Math.Min(4096, payload.Length - offset);
                var chunk = payload.AsSpan(offset, count).ToArray();
                var sent = connection.BulkTransfer(endpoint, chunk, count, 5000);
                if (sent != count)
                    return Task.FromResult(PrinterSendResult.Failed($"Máy in chỉ nhận {Math.Max(sent, 0)} / {count} byte dữ liệu."));
            }

            return Task.FromResult(PrinterSendResult.Printed());
        }
        finally
        {
            connection.ReleaseInterface(usbInterface);
        }
    }

    private static bool IsPrinter(UsbDevice device)
    {
        for (var i = 0; i < device.InterfaceCount; i++)
            if ((int)device.GetInterface(i).InterfaceClass == 7)
                return true;
        return false;
    }

    private static byte[] BuildRasterPayload(PrintJob job, ReceiptSnapshot snapshot, PrinterProfile profile)
    {
        var width = snapshot.PaperWidth <= Receipt.Width58 ? 384 : 576;
        var columns = snapshot.PaperWidth <= Receipt.Width58 ? Receipt.Width58 : Receipt.Width80;
        var lines = Receipt.Render(snapshot, job.Reason == PrintJobReason.Reprint, job.ReprintCount)
            .Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n').Split('\n');
        var textSize = width / (float)columns / 0.6f;
        using var paint = new Paint(PaintFlags.AntiAlias) { Color = Color.Black, TextSize = textSize };
        paint.SetTypeface(Typeface.Create("monospace", TypefaceStyle.Normal));
        var lineHeight = (int)Math.Ceiling(textSize * 1.35f);
        var height = Math.Max(lineHeight, lines.Length * lineHeight + 8);
        using var bitmap = Bitmap.CreateBitmap(width, height, Bitmap.Config.Argb8888!);
        using (var canvas = new global::Android.Graphics.Canvas(bitmap))
        {
            canvas.DrawColor(Color.White);
            var baseline = -paint.Ascent() + 2;
            foreach (var line in lines)
            {
                canvas.DrawText(line, 0, baseline, paint);
                baseline += lineHeight;
            }
        }

        var pixels = new int[width * height];
        bitmap.GetPixels(pixels, 0, width, 0, 0, width, height);
        var output = new List<byte>(width / 8 * height + 64);
        output.AddRange(EscPos.Init);
        var widthBytes = width / 8;
        for (var y = 0; y < height; y += 240)
        {
            var bandHeight = Math.Min(240, height - y);
            output.AddRange([0x1D, (byte)'v', (byte)'0', 0, (byte)widthBytes, (byte)(widthBytes >> 8), (byte)bandHeight, (byte)(bandHeight >> 8)]);
            for (var row = y; row < y + bandHeight; row++)
            for (var xByte = 0; xByte < widthBytes; xByte++)
            {
                byte bits = 0;
                for (var bit = 0; bit < 8; bit++)
                {
                    var color = pixels[row * width + xByte * 8 + bit];
                    var r = (color >> 16) & 0xff;
                    var g = (color >> 8) & 0xff;
                    var b = color & 0xff;
                    if ((29 * r + 150 * g + 77 * b) / 256 < 185)
                        bits |= (byte)(0x80 >> bit);
                }
                output.Add(bits);
            }
        }
        if (profile.FeedAndCut)
        {
            output.AddRange(EscPos.Feed3);
            output.AddRange(EscPos.PartialCut);
        }
        if (CashDrawerFeature.Enabled && profile.OpenCashDrawer)
            output.AddRange(EscPos.OpenDrawer);

        var single = output.ToArray();
        var copies = Math.Clamp(profile.Copies, 1, 3);
        if (copies == 1) return single;
        return Enumerable.Range(0, copies).SelectMany(_ => single).ToArray();
    }
}
