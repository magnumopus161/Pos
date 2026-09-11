using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Portal.Web;

namespace Pos.Portal.Web.Tests;

/// <summary>
/// PayOS signs with HMAC-SHA256 over sorted key=value pairs. Both directions depend on the exact string,
/// so it is checked against an independently computed HMAC rather than against our own helper.
/// </summary>
public sealed class PayOsSignatureTests
{
    const string ChecksumKey = "test-checksum-key";

    static string IndependentHmac(string data, string key) =>
        Convert.ToHexStringLower(new HMACSHA256(Encoding.UTF8.GetBytes(key)).ComputeHash(Encoding.UTF8.GetBytes(data)));

    [Fact]
    public void Request_signature_is_hmac_sha256_over_alphabetically_sorted_fields()
    {
        var fields = new SortedDictionary<string, string?>(StringComparer.Ordinal)
        {
            ["returnUrl"] = "https://portal.example/don-hang/POS-ABC123",
            ["orderCode"] = "170000000000042",
            ["description"] = "Pos POS-ABC123",
            ["cancelUrl"] = "https://portal.example/don-hang/POS-ABC123?cancel=1",
            ["amount"] = "1490000",
        };

        var expectedData =
            "amount=1490000&cancelUrl=https://portal.example/don-hang/POS-ABC123?cancel=1&description=Pos POS-ABC123"
            + "&orderCode=170000000000042&returnUrl=https://portal.example/don-hang/POS-ABC123";

        Assert.Equal(expectedData, PayOsSignature.BuildDataString(fields.Select(pair => (pair.Key, pair.Value))));
        Assert.Equal(IndependentHmac(expectedData, ChecksumKey), PayOsSignature.Sign(fields, ChecksumKey));
    }

    [Fact]
    public void Webhook_signature_is_rebuilt_from_the_raw_json_and_verified_in_constant_time()
    {
        using var document = JsonDocument.Parse("""
            {"orderCode":170000000000042,"amount":1490000,"description":"Pos POS-ABC123","reference":"FT24000",
             "paymentLinkId":"link-1","code":"00","counterAccountNumber":null}
            """);
        var data = document.RootElement;
        var expectedData = "amount=1490000&code=00&counterAccountNumber=&description=Pos POS-ABC123"
            + "&orderCode=170000000000042&paymentLinkId=link-1&reference=FT24000";

        Assert.Equal(expectedData, PayOsSignature.BuildDataString(data));
        var signature = IndependentHmac(expectedData, ChecksumKey);
        Assert.True(PayOsSignature.Verify(data, signature, ChecksumKey));
        Assert.True(PayOsSignature.Verify(data, signature.ToUpperInvariant(), ChecksumKey), "signature comparison is case-insensitive");
    }

    [Fact]
    public void Tampered_amount_wrong_key_and_missing_signature_are_all_rejected()
    {
        using var document = JsonDocument.Parse("""{"orderCode":1,"amount":690000,"code":"00"}""");
        var data = document.RootElement;
        var signature = PayOsSignature.SignData(PayOsSignature.BuildDataString(data), ChecksumKey);

        using var tampered = JsonDocument.Parse("""{"orderCode":1,"amount":1,"code":"00"}""");
        Assert.False(PayOsSignature.Verify(tampered.RootElement, signature, ChecksumKey));
        Assert.False(PayOsSignature.Verify(data, signature, "another-key"));
        Assert.False(PayOsSignature.Verify(data, null, ChecksumKey));
        Assert.False(PayOsSignature.Verify(data, "", ChecksumKey));
        Assert.False(PayOsSignature.Verify(data, signature, ""));
    }

    [Fact]
    public async Task Gateway_reads_order_code_amount_and_status_from_a_signed_notification()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider);
        var order = Assert.IsType<PortalOrder>((await host.Checkout.PurchaseAsync(host.ValidRequest("mini"))).Order);

        var notification = host.PayOs.ParseNotification(host.PayOsWebhookBody(order));

        Assert.Equal(order.ProviderOrderCode, notification.ProviderOrderCode);
        Assert.Equal(PortalPlanCatalog.Mini.OneTimePriceVnd, notification.AmountVnd);
        Assert.True(notification.Succeeded);
        Assert.Equal("link-1", notification.PaymentLinkId);
        Assert.Equal("FT24000", notification.TransactionReference);
    }

    [Fact]
    public async Task Gateway_rejects_a_notification_that_is_not_signed_by_the_merchant_checksum_key()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider, checksumKey: "real-key");
        var order = Assert.IsType<PortalOrder>((await host.Checkout.PurchaseAsync(host.ValidRequest())).Order);
        var body = host.PayOsWebhookBody(order).Replace("\"signature\":\"", "\"signature\":\"00", StringComparison.Ordinal);

        var exception = Assert.Throws<InvalidDataException>(() => host.PayOs.ParseNotification(body));
        Assert.Contains("Chữ ký", exception.Message);
    }

    [Fact]
    public void Notification_without_data_is_rejected()
    {
        using var host = new PortalTestHost(PortalOptions.PayOsProvider);
        var exception = Assert.Throws<InvalidDataException>(() => host.PayOs.ParseNotification("""{"code":"00","data":null}"""));
        Assert.Contains("không có dữ liệu", exception.Message);
    }
}
