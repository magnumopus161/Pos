using Pos.Core;

namespace Pos.Data;

/// <summary>
/// Opens the cash drawer through the configured receipt printer: a drawer wired to the printer's RJ11 port
/// fires on the ESC/POS pulse <c>ESC p 0 25 250</c>, which travels with the same transport as the receipt.
/// Every call is an explicit, audited operator action (the caller wraps it in <see cref="AuditedCashDrawer"/>).
/// </summary>
public sealed class PrinterCashDrawer(ISettingsStore settings, IReceiptPrinter printer) : ICashDrawer
{
    private static readonly byte[] Pulse = [0x1B, (byte)'p', 0, 25, 250];

    public async Task<CashDrawerResult> OpenAsync(
        string orderCode,
        string actorId,
        string workSessionId,
        CashDrawerReason reason,
        CancellationToken cancellationToken = default)
    {
        if (!CashDrawerFeature.Enabled)
        {
            return new CashDrawerResult(false, "Chức năng két tiền chưa được bật trên thiết bị này.");
        }

        ReceiptInvoiceSettings configuration;
        try
        {
            configuration = await settings.GetReceiptInvoiceSettingsAsync().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return new CashDrawerResult(false, "Không đọc được cấu hình máy in để mở két: " + ex.Message);
        }

        var profile = configuration.Printer;
        if (profile.AdapterType == PrinterAdapterType.FilePreview)
        {
            return new CashDrawerResult(false, "Máy in đang ở chế độ xem trước nên không mở được két thật.");
        }

        var document = string.IsNullOrWhiteSpace(orderCode) ? "cash-drawer" : $"cash-drawer-{orderCode}";
        var result = await printer.SendRawAsync(Pulse, profile, document, cancellationToken).ConfigureAwait(false);
        return result.State switch
        {
            PrintJobState.Printed => new CashDrawerResult(true, "Đã mở két."),
            PrintJobState.Unknown => new CashDrawerResult(false, result.SafeMessage),
            _ => new CashDrawerResult(false, string.IsNullOrWhiteSpace(result.SafeMessage)
                ? "Không mở được két; kiểm tra máy in và cáp két."
                : result.SafeMessage)
        };
    }
}
