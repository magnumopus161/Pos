using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Pos.Core;

namespace Pos.Data;

/// <summary>Production payOS payment-link adapter. Secrets are resolved from protected references only.</summary>
public sealed class PayOsPaymentProvider(
    PaymentSettings settings,
    HttpClient httpClient,
    IPaymentSecretResolver secrets,
    Func<DateTimeOffset>? now = null) : IPaymentProvider, IPaymentProviderTransactionSource, IPaymentProviderReferenceTransactionSource
{
    // PayOS requires redirect fields even though the desktop QR flow never opens its hosted checkout page.
    private const string ReturnUrl = "https://payos.vn";
    private const string CancelUrl = "https://payos.vn";
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.Now);
    // payOS signs JSON.stringify(array) output. The default .NET JSON encoder escapes
    // Vietnamese bank names, while JavaScript leaves those characters as UTF-8.
    private static readonly JsonSerializerOptions SignatureJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    public string Key => "PayOS";

    public async Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
    {
        PaymentRules.RequireVnd(request.Amount, nameof(request.Amount), positive: true);
        if (!string.Equals(request.Currency, "VND", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("PayOS chỉ hỗ trợ thanh toán VND.");
        ValidateConfiguration();

        var orderCode = CreateOrderCode(request.IdempotencyKey);
        var description = CreateDescription(request.OrderCode);
        var amount = decimal.ToInt64(request.Amount);
        var signatureData = $"amount={amount}&cancelUrl={CancelUrl}&description={description}&orderCode={orderCode}&returnUrl={ReturnUrl}";
        var payload = new
        {
            orderCode,
            amount,
            description,
            cancelUrl = CancelUrl,
            returnUrl = ReturnUrl,
            signature = Sign(signatureData)
        };
        using var response = await SendAsync(HttpMethod.Post, "/v2/payment-requests", JsonContent.Create(payload), cancellationToken);
        using var document = await ReadResponseAsync(response, cancellationToken);
        var data = RequiredData(document.RootElement);
        VerifyResponseSignature(document.RootElement, data);
        var reference = RequiredString(data, "paymentLinkId");
        var qrCode = RequiredString(data, "qrCode");
        var returnedAmount = Decimal(data, "amount");
        if (returnedAmount != request.Amount) throw new InvalidOperationException("PayOS trả số tiền không khớp yêu cầu.");
        return new(PaymentAttemptStatus.Pending, reference, QrPayload: qrCode,
            ExpiresAt: null, Amount: request.Amount, Currency: "VND",
            SafeMetadata: new Dictionary<string, string>
            {
                ["orderCode"] = orderCode.ToString(CultureInfo.InvariantCulture),
                ["mode"] = "payos-payment-link"
            });
    }

    public async Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default)
    {
        try
        {
            using var document = await GetPaymentAsync(providerReference, cancellationToken);
            var data = RequiredData(document.RootElement);
            VerifyResponseSignature(document.RootElement, data);
            return ParseStatus(data, providerReference);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "PROVIDER_TIMEOUT", FailureMessage: "PayOS quá thời gian phản hồi; chưa thể xác nhận thanh toán.");
        }
        catch (HttpRequestException ex) when (ex.StatusCode is { } status)
        {
            // Report only the HTTP status, never provider response text or credential material.
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: $"PROVIDER_HTTP_{(int)status}",
                FailureMessage: $"PayOS trả HTTP {(int)status} khi tra cứu. Giữ nguyên yêu cầu và kiểm tra lại trên cổng PayOS.");
        }
        catch (HttpRequestException)
        {
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "PROVIDER_NETWORK",
                FailureMessage: "Không kết nối được PayOS khi tra cứu. Giữ nguyên yêu cầu và kiểm tra mạng/TLS.");
        }
        catch (JsonException)
        {
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "PROVIDER_RESPONSE_FORMAT",
                FailureMessage: "Phản hồi tra cứu PayOS không đúng định dạng. Giữ nguyên yêu cầu để đối soát.");
        }
        catch (PayOsApiException ex)
        {
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "PROVIDER_API_REJECTED",
                FailureMessage: $"PayOS từ chối tra cứu (mã {ex.SafeCode}). Giữ nguyên yêu cầu để đối soát.");
        }
        catch (InvalidOperationException)
        {
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "PROVIDER_RESPONSE_REJECTED",
                FailureMessage: "Dữ liệu tra cứu PayOS không hợp lệ. Giữ nguyên yêu cầu để đối soát.");
        }
    }

    public async Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await SendAsync(HttpMethod.Post, $"/v2/payment-requests/{Uri.EscapeDataString(providerReference)}/cancel",
                JsonContent.Create(new { cancellationReason = "Cancelled from POS" }), cancellationToken);
            using var document = await ReadResponseAsync(response, cancellationToken);
            var data = RequiredData(document.RootElement);
            VerifyResponseSignature(document.RootElement, data);
            return ParseStatus(data, providerReference);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "CANCEL_UNKNOWN", FailureMessage: "PayOS chưa xác nhận hủy; phải kiểm tra lại trạng thái trước khi tạo yêu cầu khác.");
        }
    }

    public Task<IReadOnlyList<ProviderTransactionEvidence>> TransactionsAsync(DateOnly businessDate, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("PayOS yêu cầu đối soát theo payment-link reference của POS.");

    public async Task<IReadOnlyList<ProviderTransactionEvidence>> TransactionsForReferencesAsync(
        DateOnly businessDate,
        IReadOnlyList<string> providerReferences,
        CancellationToken cancellationToken = default)
    {
        var result = new List<ProviderTransactionEvidence>();
        foreach (var reference in providerReferences.Distinct(StringComparer.Ordinal))
        {
            using var document = await GetPaymentAsync(reference, cancellationToken);
            var data = RequiredData(document.RootElement);
            VerifyResponseSignature(document.RootElement, data);
            if (!string.Equals(String(data, "status"), "PAID", StringComparison.OrdinalIgnoreCase)) continue;
            LookupReference(data, reference);
            var evidence = ParseEvidence(data, PaymentVerificationLevel.ProviderApi, reference);
            if (DateOnly.FromDateTime(evidence.OccurredAt.LocalDateTime) == businessDate) result.Add(evidence);
        }
        return result;
    }

    public ProviderTransactionEvidence VerifyAndParseCallback(PaymentWebhookEnvelope envelope)
    {
        if (!string.Equals(envelope.Provider, Key, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Provider callback không khớp.");
        ValidateConfiguration();
        using var document = JsonDocument.Parse(envelope.RawBody);
        var root = document.RootElement;
        var data = RequiredData(root);
        VerifyResponseSignature(root, data);
        if ((root.TryGetProperty("success", out var success) && success.ValueKind == JsonValueKind.False)
            || (!string.IsNullOrWhiteSpace(String(data, "code")) && !string.Equals(String(data, "code"), "00", StringComparison.Ordinal)))
            throw new InvalidOperationException("PayOS callback không phải giao dịch thành công.");
        return ParseEvidence(data, PaymentVerificationLevel.SignedWebhook);
    }

    private PaymentProviderResult ParseStatus(JsonElement data, string fallbackReference)
    {
        // The GET endpoint returns data.id, unlike POST creation/webhook data.paymentLinkId.
        // Keep an orderCode intent reference when queried by orderCode; do not silently bind
        // an unrelated signed payment link to the current bill.
        var reference = LookupReference(data, fallbackReference);
        var status = String(data, "status").ToUpperInvariant();
        if (status == "PAID")
        {
            var evidence = ParseEvidence(data, PaymentVerificationLevel.ProviderApi, reference);
            return new(PaymentAttemptStatus.Succeeded, reference, evidence.TransactionId,
                Amount: evidence.Amount, Currency: evidence.Currency, SafeMetadata: evidence.SafeMetadata,
                Verification: PaymentVerificationLevel.ProviderApi);
        }
        if (status == "CANCELLED") return new(PaymentAttemptStatus.Cancelled, reference, FailureCode: "CANCELLED", FailureMessage: "Yêu cầu PayOS đã bị hủy.");
        if (status == "EXPIRED") return new(PaymentAttemptStatus.Expired, reference, FailureCode: "EXPIRED", FailureMessage: "Yêu cầu PayOS đã hết hạn.");
        return new(PaymentAttemptStatus.Pending, reference, Amount: Decimal(data, "amount"), Currency: "VND", FailureCode: "NOT_PAID", FailureMessage: "PayOS chưa ghi nhận thanh toán thành công.");
    }

    private static string LookupReference(JsonElement data, string requestedReference)
    {
        var linkId = String(data, "id", "paymentLinkId");
        var orderCode = String(data, "orderCode");
        if (!string.Equals(linkId, requestedReference, StringComparison.Ordinal)
            && !string.Equals(orderCode, requestedReference, StringComparison.Ordinal))
            throw new InvalidOperationException("PayOS trả dữ liệu của payment link khác yêu cầu.");
        return requestedReference;
    }

    private ProviderTransactionEvidence ParseEvidence(JsonElement data, PaymentVerificationLevel verification, string? lookupReference = null)
    {
        var reference = lookupReference ?? RequiredString(data, "paymentLinkId");
        var amountPaid = Decimal(data, "amountPaid");
        var amount = amountPaid > 0 ? amountPaid : Decimal(data, "amount");
        var transactionId = reference;
        DateTimeOffset? providerOccurredAt = null;
        if (data.TryGetProperty("transactions", out var transactions) && transactions.ValueKind == JsonValueKind.Array)
        {
            var rows = transactions.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.Object).ToArray();
            if (rows.Length == 1)
            {
                var candidate = String(rows[0], "reference");
                if (!string.IsNullOrWhiteSpace(candidate)) transactionId = candidate;
                var transactionAmount = Decimal(rows[0], "amount");
                if (amountPaid <= 0 && transactionAmount > 0) amount = transactionAmount;
            }
            foreach (var row in rows)
                if (DateTimeOffset.TryParse(String(row, "transactionDateTime"), CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeLocal, out var parsed) && (providerOccurredAt is null || parsed > providerOccurredAt.Value))
                    providerOccurredAt = parsed;
        }
        var occurredAt = providerOccurredAt ?? (DateTimeOffset.TryParse(String(data, "transactionDateTime"), CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeLocal, out var directOccurredAt) ? directOccurredAt : _now());
        PaymentRules.RequireVnd(amount, nameof(amount), positive: true);
        return new(Key, transactionId, occurredAt, amount, "VND", "in", reference, settings.ProviderBankAccountId.Trim(),
            new Dictionary<string, string>
            {
                ["verification"] = verification.ToString(),
                ["orderCode"] = String(data, "orderCode"),
                ["mode"] = "payos-payment-link"
            });
    }

    private async Task<JsonDocument> GetPaymentAsync(string reference, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, $"/v2/payment-requests/{Uri.EscapeDataString(reference.Trim())}", null, cancellationToken);
        // An error page (proxy, auth, 404) may not be JSON. Keep status but never surface its body.
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException("PayOS status lookup failed.", null, response.StatusCode);
        return await ReadResponseAsync(response, cancellationToken);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
    {
        ValidateConfiguration();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var request = new HttpRequestMessage(method, settings.ProviderApiBaseUrl.TrimEnd('/') + path) { Content = content };
        request.Headers.TryAddWithoutValidation("x-client-id", settings.ProviderBankAccountId.Trim());
        request.Headers.TryAddWithoutValidation("x-api-key", secrets.Resolve(settings.ProviderApiTokenReference));
        try { return await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token); }
        finally { request.Dispose(); }
    }

    private static async Task<JsonDocument> ReadResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var message = String(document.RootElement, "desc");
            document.Dispose();
            throw new HttpRequestException(string.IsNullOrWhiteSpace(message) ? $"PayOS API lỗi HTTP {(int)response.StatusCode}." : message, null, response.StatusCode);
        }
        if (!string.Equals(String(document.RootElement, "code"), "00", StringComparison.Ordinal))
        {
            var safeCode = SafeApiCode(String(document.RootElement, "code"));
            document.Dispose();
            throw new PayOsApiException(safeCode);
        }
        return document;
    }

    // Provider descriptions can contain arbitrary text. Only a short ASCII API code is safe for support triage.
    private static string SafeApiCode(string code) => code.Length is > 0 and <= 16 && code.All(char.IsAsciiLetterOrDigit)
        ? code : "unknown";

    private sealed class PayOsApiException(string safeCode) : InvalidOperationException("PayOS API rejected request.")
    {
        public string SafeCode { get; } = safeCode;
    }

    private void VerifyResponseSignature(JsonElement root, JsonElement data)
    {
        var provided = String(root, "signature").Trim().ToLowerInvariant();
        if (provided.Length != 64) throw new UnauthorizedAccessException("PayOS thiếu chữ ký dữ liệu hợp lệ.");
        var expected = Sign(CanonicalData(data));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(provided), Encoding.ASCII.GetBytes(expected)))
            throw new UnauthorizedAccessException("Chữ ký PayOS không hợp lệ.");
    }

    private string Sign(string data) =>
        Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secrets.Resolve(settings.ProviderMerchantAccountReference)),
            Encoding.UTF8.GetBytes(data))).ToLowerInvariant();

    private static string CanonicalData(JsonElement data) => string.Join('&', data.EnumerateObject()
        .OrderBy(property => property.Name, StringComparer.Ordinal)
        .Select(property => $"{property.Name}={CanonicalValue(property.Value)}"));

    private static string CanonicalValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => "",
        JsonValueKind.String => value.GetString() is "null" or "undefined" ? "" : value.GetString() ?? "",
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.Array => "[" + string.Join(',', value.EnumerateArray().Select(item => CanonicalJson(item, sortObjectKeys: true))) + "]",
        JsonValueKind.Object => "[object Object]", // JavaScript String(object) for a non-array top-level value.
        _ => value.ToString()
    };

    private static string CanonicalJson(JsonElement value, bool sortObjectKeys = false) => value.ValueKind switch
    {
        JsonValueKind.Array => "[" + string.Join(',', value.EnumerateArray().Select(item => CanonicalJson(item, sortObjectKeys: true))) + "]",
        JsonValueKind.Object => "{" + string.Join(',', (sortObjectKeys
                ? value.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal)
                : value.EnumerateObject().AsEnumerable())
            .Select(x => JsonSerializer.Serialize(x.Name, SignatureJsonOptions) + ":" + CanonicalJson(x.Value))) + "}",
        JsonValueKind.String => JsonSerializer.Serialize(value.GetString(), SignatureJsonOptions),
        JsonValueKind.Null or JsonValueKind.Undefined => "null",
        _ => value.GetRawText()
    };

    private void ValidateConfiguration()
    {
        settings.Validate();
        if (!string.Equals(settings.QrProvider, Key, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Provider QR không phải PayOS.");
    }

    public static long CreateOrderCode(string idempotencyKey)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey));
        var value = BitConverter.ToUInt64(bytes, 0) & 0x7FFF_FFFF_FFFF_FFFFUL;
        return checked((long)(100_000_000_000_000UL + value % 900_000_000_000_000UL));
    }

    private static string CreateDescription(string orderCode)
    {
        var clean = new string(orderCode.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        return "POS " + new string(clean.TakeLast(Math.Min(21, clean.Length)).ToArray());
    }

    private static JsonElement RequiredData(JsonElement root) =>
        root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
            ? data
            : throw new JsonException("PayOS thiếu object data.");

    private static string RequiredString(JsonElement value, params string[] names)
    {
        var result = String(value, names);
        return string.IsNullOrWhiteSpace(result) ? throw new JsonException($"PayOS thiếu trường {names[0]}.") : result;
    }

    private static string String(JsonElement value, params string[] names)
    {
        foreach (var name in names)
            if (value.TryGetProperty(name, out var property) && property.ValueKind != JsonValueKind.Null)
                return property.ValueKind == JsonValueKind.String ? property.GetString() ?? "" : property.ToString();
        return "";
    }

    private static decimal Decimal(JsonElement value, params string[] names)
    {
        foreach (var name in names)
            if (value.TryGetProperty(name, out var property))
                return property.ValueKind == JsonValueKind.Number && property.TryGetDecimal(out var number)
                    ? number
                    : decimal.TryParse(property.ToString(), CultureInfo.InvariantCulture, out number) ? number : 0m;
        return 0m;
    }
}
