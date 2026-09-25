using Pos.Core;

namespace Pos.Data;

/// <summary>New issuance uses Xinvoice only. Historical SePay rows stay persisted for manual reconciliation.</summary>
public sealed class ConfiguredEInvoiceProvider(
    XinvoiceEInvoiceProvider xinvoice,
    SandboxEInvoiceProvider sandbox) : IEInvoiceProvider
{
    private IEInvoiceProvider Select(ReceiptInvoiceSettings settings) => settings.Invoice.Provider.Trim().ToUpperInvariant() switch
    {
        "XINVOICE" => xinvoice,
        "SANDBOX" => sandbox,
        _ => throw new InvalidOperationException("Provider HĐĐT cũ không còn hỗ trợ tự động; đối soát chứng từ cũ trên cổng nhà cung cấp.")
    };

    public Task<EInvoiceProviderResult> IssueAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings).IssueAsync(request, snapshot, settings, cancellationToken);

    public Task<EInvoiceProviderResult> GetStatusAsync(EInvoiceRequest request, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings).GetStatusAsync(request, snapshot, settings, cancellationToken);

    public Task<EInvoiceDelivery> SendToBuyerAsync(EInvoiceRecord record, EInvoiceDeliveryChannel channel, string destination, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        record.ProviderReference.StartsWith("SANDBOX-", StringComparison.OrdinalIgnoreCase)
            ? sandbox.SendToBuyerAsync(record, channel, destination, settings, cancellationToken)
            : xinvoice.SendToBuyerAsync(record, channel, destination, settings, cancellationToken);

    public Task<EInvoiceCorrectionProviderResult> CorrectAsync(EInvoiceCorrectionWork correction, EInvoiceRecord original, ReceiptSnapshot snapshot, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings).CorrectAsync(correction, original, snapshot, settings, cancellationToken);

    public Task<EInvoiceCorrectionProviderResult> GetCorrectionStatusAsync(EInvoiceCorrectionWork correction, ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings).GetCorrectionStatusAsync(correction, settings, cancellationToken);

    public Task<EInvoiceProviderHealth> TestConfigurationAsync(ReceiptInvoiceSettings settings, CancellationToken cancellationToken = default) =>
        Select(settings).TestConfigurationAsync(settings, cancellationToken);
}
