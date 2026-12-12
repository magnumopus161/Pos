using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Pos.Core;

namespace Pos.Data;

/// <summary>
/// Sends the ESC/POS bytes to a Windows print queue with the RAW datatype, which is how a USB print-class
/// receipt printer (for example a POS-80C bound to the usbprint driver) is driven: the spooler passes the
/// bytes through untouched instead of re-rendering them through a page driver.
/// </summary>
public sealed class WindowsRawReceiptPrinter : IReceiptPrinter
{
    private readonly FilePreviewReceiptPrinter _preview;

    public WindowsRawReceiptPrinter(FilePreviewReceiptPrinter preview) => _preview = preview;

    public Task PrintAsync(Order order) => _preview.PrintAsync(order);

    public async Task<PrinterSendResult> SendAsync(
        PrintJob job,
        ReceiptSnapshot snapshot,
        PrinterProfile profile,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return PrinterSendResult.Failed("Máy in qua hàng đợi Windows chỉ dùng được trên Windows.");
        }

        var queue = (profile.DeviceName ?? string.Empty).Trim();
        if (queue.Length == 0)
        {
            return PrinterSendResult.Failed("Chưa nhập tên hàng đợi in Windows (ví dụ POS-80C).");
        }

        if (!TryBuildWindowsRasterPayload(job, snapshot, profile, out var payload, out var error))
        {
            return PrinterSendResult.Failed(error);
        }

        return await SendRawAsync(payload, profile, job.OrderCode, cancellationToken).ConfigureAwait(false);
    }

    internal static bool TryBuildWindowsRasterPayload(
        PrintJob job,
        ReceiptSnapshot snapshot,
        PrinterProfile profile,
        out byte[] payload,
        out string error)
    {
        if (!OperatingSystem.IsWindows())
        {
            payload = [];
            error = "Máy in qua hàng đợi Windows chỉ dùng được trên Windows.";
            return false;
        }

        try
        {
            var isReprint = job.Reason == PrintJobReason.Reprint;
            var single = WindowsReceiptRasterizer.Build(
                snapshot,
                isReprint,
                job.ReprintCount,
                profile.FeedAndCut,
                profile.OpenCashDrawer);
            payload = RepeatCopies(single, profile.Copies);
            error = string.Empty;
            return true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            // Fall back to CP1258 text stream only if GDI font/DIB creation fails unexpectedly.
            return TryBuildEscPosPayload(job, snapshot, profile, out payload, out error);
        }
    }

    internal static bool TryBuildEscPosPayload(
        PrintJob job,
        ReceiptSnapshot snapshot,
        PrinterProfile profile,
        out byte[] payload,
        out string error)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        try
        {
            var encoding = Encoding.GetEncoding(profile.CodePage);
            var isReprint = job.Reason == PrintJobReason.Reprint;
            var single = EscPos.Build(snapshot, encoding, profile.OpenCashDrawer, isReprint, job.ReprintCount);
            payload = RepeatCopies(single, profile.Copies);
            error = string.Empty;
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException)
        {
            payload = [];
            error = "Bảng mã máy in không hợp lệ.";
            return false;
        }
    }

    private static byte[] RepeatCopies(byte[] single, int requestedCopies)
    {
        var copies = Math.Clamp(requestedCopies, 1, 3);
        if (copies == 1)
        {
            return single;
        }

        var combined = new List<byte>(single.Length * copies);
        for (var i = 0; i < copies; i++)
        {
            combined.AddRange(single);
        }

        return [.. combined];
    }

    /// <summary>Spools an arbitrary ESC/POS payload (drawer pulse, buzzer) with the RAW datatype.</summary>
    public async Task<PrinterSendResult> SendRawAsync(byte[] payload, PrinterProfile profile, string documentName, CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            return PrinterSendResult.Failed("Máy in qua hàng đợi Windows chỉ dùng được trên Windows.");
        }

        var queue = (profile.DeviceName ?? string.Empty).Trim();
        if (queue.Length == 0)
        {
            return PrinterSendResult.Failed("Chưa nhập tên hàng đợi in Windows (ví dụ POS-80C).");
        }

        var timeout = TimeSpan.FromSeconds(Math.Clamp(profile.TimeoutSeconds, 2, 30));
        try
        {
            var written = await Task.Run(
                    () => Spool(queue, payload, documentName, timeout, cancellationToken),
                    cancellationToken)
                .ConfigureAwait(false);

            if (written < 0)
            {
                return PrinterSendResult.Failed(DescribeFailure(queue, written));
            }

            return PrinterSendResult.Printed();
        }
        catch (OperationCanceledException)
        {
            return PrinterSendResult.Unknown("Hết thời gian chờ máy in; cần kiểm tra giấy/máy trước khi in lại để tránh in trùng.");
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or Win32Exception)
        {
            return PrinterSendResult.Failed("Không gửi được lệnh in: " + ex.Message);
        }
    }

    /// <summary>Returns the number of bytes accepted by the spooler, or a negative code for a mapped failure.</summary>
    private static int Spool(string queue, byte[] payload, string documentName, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (!NativeMethods.OpenPrinter(queue, out var handle, IntPtr.Zero))
        {
            return -Marshal.GetLastWin32Error();
        }

        try
        {
            var doc = new NativeMethods.DOCINFOA
            {
                pDocName = documentName,
                pDataType = "RAW"
            };

            if (!NativeMethods.StartDocPrinter(handle, 1, doc))
            {
                return -Marshal.GetLastWin32Error();
            }

            try
            {
                if (!NativeMethods.StartPagePrinter(handle))
                {
                    return -Marshal.GetLastWin32Error();
                }

                try
                {
                    var deadline = DateTime.UtcNow + timeout;
                    var written = NativeMethods.WritePrinter(handle, payload, payload.Length, out var total);
                    while (written && total < payload.Length && DateTime.UtcNow < deadline)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var offset = total;
                        written = NativeMethods.WritePrinter(handle, payload[offset..], payload.Length - offset, out var chunk);
                        total += chunk;
                    }

                    return written && total >= payload.Length ? total : -Marshal.GetLastWin32Error();
                }
                finally
                {
                    NativeMethods.EndPagePrinter(handle);
                }
            }
            finally
            {
                NativeMethods.EndDocPrinter(handle);
            }
        }
        finally
        {
            NativeMethods.ClosePrinter(handle);
        }
    }

    private static string DescribeFailure(string queue, int negativeError)
    {
        var code = -negativeError;
        return code switch
        {
            0 => $"Máy in '{queue}' không nhận dữ liệu. Kiểm tra nguồn và cáp USB.",
            2 => $"Không tìm thấy hàng đợi in '{queue}'. Kiểm tra lại tên trong Cài đặt → Máy in & HĐĐT.",
            5 => $"Không đủ quyền gửi lệnh in tới '{queue}'.",
            1801 => $"Tên hàng đợi in '{queue}' không hợp lệ.",
            _ when code > 0 => $"Không gửi được lệnh in tới '{queue}' (Windows error {code}).",
            _ => $"Không gửi được lệnh in tới '{queue}'."
        };
    }

    private static class NativeMethods
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal sealed class DOCINFOA
        {
            [MarshalAs(UnmanagedType.LPWStr)] public string? pDocName;
            [MarshalAs(UnmanagedType.LPWStr)] public string? pOutputFile;
            [MarshalAs(UnmanagedType.LPWStr)] public string? pDataType;
        }

        [DllImport("winspool.drv", EntryPoint = "OpenPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool OpenPrinter(string src, out IntPtr hPrinter, IntPtr pd);

        [DllImport("winspool.drv", EntryPoint = "ClosePrinter", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool ClosePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "StartDocPrinterW", SetLastError = true, CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool StartDocPrinter(IntPtr hPrinter, int level, DOCINFOA di);

        [DllImport("winspool.drv", EntryPoint = "EndDocPrinter", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EndDocPrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "StartPagePrinter", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool StartPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "EndPagePrinter", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EndPagePrinter(IntPtr hPrinter);

        [DllImport("winspool.drv", EntryPoint = "WritePrinter", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool WritePrinter(IntPtr hPrinter, byte[] pBytes, int dwCount, out int dwWritten);
    }
}
