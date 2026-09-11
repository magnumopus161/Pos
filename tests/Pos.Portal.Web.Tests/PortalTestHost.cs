using System.Security.Cryptography;
using Pos.Portal.Web;

namespace Pos.Portal.Web.Tests;

/// <summary>
/// Builds a real checkout stack (temp SQLite orders database, generated P-256 signing key, real
/// gateways) so the tests exercise the same code the website runs, not a stand-in.
/// </summary>
public sealed class PortalTestHost : IDisposable
{
    public PortalTestHost(string provider = PortalOptions.ManualProvider, string checksumKey = "checksum-key")
    {
        ECDsaKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        DataDirectory = Path.Combine(Path.GetTempPath(), "pos-portal-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(DataDirectory);

        Options = new PortalOptions
        {
            DataDirectory = DataDirectory,
            Provider = provider,
            PayOsClientId = "client-id",
            PayOsApiKey = "api-key",
            PayOsChecksumKey = checksumKey,
            PayOsEndpoint = "https://payos.invalid",
            LicensePrivateKeyPem = ECDsaKey.ExportECPrivateKeyPem(),
            LicensePublicKeyPem = ECDsaKey.ExportSubjectPublicKeyInfoPem(),
            AdminToken = "admin-token",
            PublicBaseUrl = "https://portal.example",
        };

        Store = new PortalOrderStore(Options);
        Signer = new PortalLicenseSigner(Options);
        PayOs = new PayOsPaymentGateway(new HttpClient(), Options);
        Manual = new ManualTransferPaymentGateway(Options);
        Checkout = new PortalCheckoutService(Options, Store, Signer, [Manual, PayOs]);
        PayOsChecksumKey = checksumKey;
    }

    public ECDsa ECDsaKey { get; }
    public string DataDirectory { get; }
    public PortalOptions Options { get; }
    public PortalOrderStore Store { get; }
    public PortalLicenseSigner Signer { get; }
    public PortalCheckoutService Checkout { get; }
    public PayOsPaymentGateway PayOs { get; }
    public ManualTransferPaymentGateway Manual { get; }
    public string PayOsChecksumKey { get; }

    public string PublicKeyPem => ECDsaKey.ExportSubjectPublicKeyInfoPem();

    /// <summary>A complete, valid purchase as the browser would post it.</summary>
    public PortalPurchaseRequest ValidRequest(string planCode = "standard", string phone = "0905123456") =>
        new(planCode, "Nguyễn Văn A", phone, "a@example.com", "Cafe Sáng Tạo");

    public async Task<PortalOrder> CreatePaidOrderAsync(string planCode = "standard")
    {
        var result = await Checkout.PurchaseAsync(ValidRequest(planCode));
        Assert.NotNull(result.Order);
        var paid = await Checkout.ConfirmPaymentAsync(result.Order!.Reference, null);
        Assert.NotNull(paid);
        Assert.True(paid!.IsPaid);
        return paid;
    }

    /// <summary>Builds the JSON body PayOS posts for a successful payment, signed the way PayOS signs it.</summary>
    public string PayOsWebhookBody(PortalOrder order, int? amount = null, string statusCode = "00")
    {
        var data = $$"""
            {"orderCode":{{order.ProviderOrderCode}},"amount":{{amount ?? order.AmountVnd}},"description":"Pos {{order.Reference}}",
             "accountNumber":"0071000000000","reference":"FT24000","transactionDateTime":"2026-09-11 10:00:00",
             "currency":"VND","paymentLinkId":"link-1","code":"{{statusCode}}","desc":"success"}
            """;
        using var document = System.Text.Json.JsonDocument.Parse(data);
        var signature = PayOsSignature.SignData(PayOsSignature.BuildDataString(document.RootElement), PayOsChecksumKey);
        return $$"""{"code":"00","desc":"success","success":true,"signature":"{{signature}}","data":{{data}}}""";
    }

    public void Dispose()
    {
        ECDsaKey.Dispose();
        try { Directory.Delete(DataDirectory, true); } catch (IOException) { /* sqlite keeps a handle in some runs */ }
        catch (UnauthorizedAccessException) { }
    }
}
