using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pos.Portal.Web;

/// <summary>Where the buyer has to go to pay, and what to tell them meanwhile.</summary>
public sealed record PortalPaymentIntent(string Provider, string? CheckoutUrl, string? Instructions);

/// <summary>
/// Payment provider for a purchase. Implementations only create a payment request; confirming that the
/// money arrived is always the provider webhook plus the order state machine, never the browser redirect.
/// </summary>
public interface IPortalPaymentGateway
{
    string Name { get; }

    Task<PortalPaymentIntent> CreateAsync(PortalOrder order, CancellationToken cancellationToken = default);

    /// <summary>Verifies and parses a provider notification. Throws when the notification is not authentic.</summary>
    PortalPaymentNotification ParseNotification(string body);
}

/// <summary>A verified provider notification about one order.</summary>
public sealed record PortalPaymentNotification(long ProviderOrderCode, int AmountVnd, bool Succeeded,
    string? PaymentLinkId, string? TransactionReference, string? FailureReason);

/// <summary>
/// Fallback used when no gateway is configured: the order is recorded, the buyer is told to transfer the
/// money, and the operator confirms it at /admin. Keeps the shop sellable without a payment account.
/// </summary>
public sealed class ManualTransferPaymentGateway(PortalOptions options) : IPortalPaymentGateway
{
    public string Name => PortalOptions.ManualProvider;

    public Task<PortalPaymentIntent> CreateAsync(PortalOrder order, CancellationToken cancellationToken = default) =>
        Task.FromResult(new PortalPaymentIntent(Name, null, BuildInstructions(order)));

    public PortalPaymentNotification ParseNotification(string body) =>
        throw new InvalidOperationException("Chưa bật cổng thanh toán tự động nên không nhận thông báo thanh toán.");

    string BuildInstructions(PortalOrder order)
    {
        var amount = string.Create(CultureInfo.GetCultureInfo("vi-VN"), $"{order.AmountVnd:N0} đ");
        var bank = string.IsNullOrWhiteSpace(options.BankTransferInfo)
            ? "Thông tin tài khoản nhận chuyển khoản được cấp khi đặt hàng."
            : options.BankTransferInfo.Trim();
        return $"""
            Chuyển khoản {amount} cho gói {order.PlanName}.
            Nội dung chuyển khoản: {order.Reference}
            {bank}
            Sau khi nhận được tiền, license sẽ được phát hành vào đơn {order.Reference}.
            """;
    }
}

/// <summary>
/// PayOS gateway: creates a hosted checkout link and verifies webhook signatures. PayOS is the default
/// because it reconciles Vietnamese bank transfers automatically, which is what a small shop actually pays with.
/// </summary>
public sealed class PayOsPaymentGateway(HttpClient http, PortalOptions options) : IPortalPaymentGateway
{
    public const string DefaultEndpoint = "https://api-merchant.payos.vn";

    public string Name => PortalOptions.PayOsProvider;

    public async Task<PortalPaymentIntent> CreateAsync(PortalOrder order, CancellationToken cancellationToken = default)
    {
        var description = $"Pos {order.Reference}";
        var subscription = !string.IsNullOrWhiteSpace(order.SubscriptionId);
        var returnUrl = options.AbsoluteUrl(subscription ? "/account?status=payment-returned" : $"/don-hang/{order.Reference}");
        var cancelUrl = options.AbsoluteUrl(subscription ? "/account?status=payment-cancelled" : $"/don-hang/{order.Reference}?cancel=1");

        var fields = new SortedDictionary<string, string?>(StringComparer.Ordinal)
        {
            ["amount"] = order.AmountVnd.ToString(CultureInfo.InvariantCulture),
            ["cancelUrl"] = cancelUrl,
            ["description"] = description,
            ["orderCode"] = order.ProviderOrderCode.ToString(CultureInfo.InvariantCulture),
            ["returnUrl"] = returnUrl,
        };

        var request = new Dictionary<string, object?>
        {
            ["orderCode"] = order.ProviderOrderCode,
            ["amount"] = order.AmountVnd,
            ["description"] = description,
            ["cancelUrl"] = cancelUrl,
            ["returnUrl"] = returnUrl,
            ["buyerName"] = order.BuyerName,
            ["buyerPhone"] = order.BuyerPhone,
            ["items"] = new[]
            {
                new { name = order.PlanName, quantity = 1, price = order.AmountVnd },
            },
            ["signature"] = PayOsSignature.Sign(fields, options.PayOsChecksumKey),
        };

        using var message = new HttpRequestMessage(HttpMethod.Post, $"{Endpoint()}/v3/payment-requests")
        {
            Content = new StringContent(JsonSerializer.Serialize(request), Encoding.UTF8, "application/json"),
        };
        message.Headers.Add("x-client-id", options.PayOsClientId);
        message.Headers.Add("x-api-key", options.PayOsApiKey);

        using var response = await http.SendAsync(message, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Cổng thanh toán trả về lỗi {(int)response.StatusCode}.");

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        var code = root.TryGetProperty("code", out var codeElement) ? codeElement.GetString() : null;
        if (!string.Equals(code, "00", StringComparison.Ordinal) || !root.TryGetProperty("data", out var data))
        {
            var desc = root.TryGetProperty("desc", out var descElement) ? descElement.GetString() : null;
            throw new InvalidOperationException($"Cổng thanh toán từ chối yêu cầu: {desc ?? code ?? "không rõ lý do"}.");
        }

        var checkoutUrl = data.TryGetProperty("checkoutUrl", out var checkoutElement) ? checkoutElement.GetString() : null;
        return new PortalPaymentIntent(Name, checkoutUrl, null);
    }

    public PortalPaymentNotification ParseNotification(string body)
    {
        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Thông báo thanh toán không có dữ liệu.");

        var signature = root.TryGetProperty("signature", out var signatureElement) ? signatureElement.GetString() : null;
        if (!PayOsSignature.Verify(data, signature, options.PayOsChecksumKey))
            throw new InvalidDataException("Chữ ký thông báo thanh toán không hợp lệ.");

        var orderCode = data.TryGetProperty("orderCode", out var orderCodeElement) && orderCodeElement.TryGetInt64(out var parsedOrderCode)
            ? parsedOrderCode
            : throw new InvalidDataException("Thông báo thanh toán thiếu mã đơn hàng.");
        var amount = data.TryGetProperty("amount", out var amountElement) && amountElement.TryGetInt32(out var parsedAmount)
            ? parsedAmount
            : 0;
        var statusCode = data.TryGetProperty("code", out var statusElement) ? statusElement.GetString() : null;
        var paymentLinkId = data.TryGetProperty("paymentLinkId", out var linkElement) ? linkElement.GetString() : null;
        var reference = data.TryGetProperty("reference", out var referenceElement) ? referenceElement.GetString() : null;

        return new PortalPaymentNotification(orderCode, amount,
            Succeeded: string.Equals(statusCode, "00", StringComparison.Ordinal),
            paymentLinkId, reference, FailureReason: string.Equals(statusCode, "00", StringComparison.Ordinal) ? null : statusCode);
    }

    string Endpoint() => string.IsNullOrWhiteSpace(options.PayOsEndpoint)
        ? DefaultEndpoint
        : options.PayOsEndpoint.TrimEnd('/');
}

/// <summary>
/// PayOS signature rules, kept in one place because both directions depend on them:
/// sorted <c>key=value</c> pairs joined with '&amp;' and HMAC-SHA256 with the merchant checksum key.
/// </summary>
public static class PayOsSignature
{
    public static string Sign(IReadOnlyDictionary<string, string?> fields, string checksumKey) =>
        SignData(BuildDataString(fields.Select(pair => (pair.Key, pair.Value))), checksumKey);

    public static string BuildDataString(IEnumerable<(string Key, string? Value)> fields) =>
        string.Join('&', fields
            .OrderBy(field => field.Key, StringComparer.Ordinal)
            .Select(field => $"{field.Key}={field.Value ?? ""}"));

    public static string SignData(string data, string checksumKey)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(checksumKey));
        return Convert.ToHexStringLower(hmac.ComputeHash(Encoding.UTF8.GetBytes(data)));
    }

    /// <summary>
    /// Rebuilds the signed string from the raw webhook <c>data</c> object. PayOS signs the sorted top-level
    /// fields with their raw values, so strings are used without quotes and nulls become empty.
    /// </summary>
    public static string BuildDataString(JsonElement data)
    {
        var fields = new List<(string Key, string? Value)>();
        foreach (var property in data.EnumerateObject())
            fields.Add((property.Name, RawValue(property.Value)));
        return BuildDataString(fields);
    }

    public static bool Verify(JsonElement data, string? signature, string checksumKey)
    {
        if (string.IsNullOrWhiteSpace(signature) || string.IsNullOrWhiteSpace(checksumKey)) return false;
        var expected = SignData(BuildDataString(data), checksumKey);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(signature.Trim().ToLowerInvariant()));
    }

    static string? RawValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        JsonValueKind.String => value.GetString(),
        JsonValueKind.Object or JsonValueKind.Array => value.GetRawText(),
        _ => value.GetRawText(),
    };
}
