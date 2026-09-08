using Pos.Core;

namespace Pos.Data;

/// <summary>Selects the explicitly persisted provider; never silently substitutes sandbox for SePay.</summary>
public sealed class ConfiguredEInvoiceProvider(
    SePayEInvoiceProvider sePay,
    SandboxEInvoiceProvider sandbox) : IEInvoiceProvider
{
    private static IEInvoiceProvider Select(ReceiptInvoiceSettings settings, SePayEInvoiceProvider sePay, SandboxEInvoiceProvider sandbox) =>
        settings.Invoice.Provider.Trim().ToUpperInvariant() switch
        {
            "SEPAY" => sePay,
            "SANDBOX" => sandbox,
            _ => throw new InvalidOperationException("Provider HĐĐT chưa được hỗ trợ.")
        };

    public Task<EInvoiceProviderResult> IssueAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings, sePay, sandbox).IssueAsync(request, snapshot, settings, cancellationToken);

    public Task<EInvoiceProviderResult> GetStatusAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings, sePay, sandbox).GetStatusAsync(request, snapshot, settings, cancellationToken);

    public Task<EInvoiceDelivery> SendToBuyerAsync(EInvoiceRecord record, EInvoiceDeliveryChannel channel, string destination, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        // Delivery is meaningful only after an issued record; ProviderReference prefix identifies legacy sandbox rows.
        record.ProviderReference.StartsWith("SANDBOX-", StringComparison.OrdinalIgnoreCase)
            ? sandbox.SendToBuyerAsync(record, channel, destination, settings, cancellationToken)
            : sePay.SendToBuyerAsync(record, channel, destination, settings, cancellationToken);

    public Task<EInvoiceCorrectionProviderResult> CorrectAsync(EInvoiceCorrectionWork correction, EInvoiceRecord original, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings, sePay, sandbox).CorrectAsync(correction, original, snapshot, settings, cancellationToken);

    public Task<EInvoiceCorrectionProviderResult> GetCorrectionStatusAsync(EInvoiceCorrectionWork correction, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings, sePay, sandbox).GetCorrectionStatusAsync(correction, settings, cancellationToken);

    public Task<EInvoiceProviderHealth> TestConfigurationAsync(ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings, sePay, sandbox).TestConfigurationAsync(settings, cancellationToken);
}
