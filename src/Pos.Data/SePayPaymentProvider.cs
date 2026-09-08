using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Pos.Core;

namespace Pos.Data;

public sealed class EnvironmentPaymentSecretResolver : IPaymentSecretResolver
{
    private static readonly Regex AllowedReference = new("^[A-Z][A-Z0-9_]{2,127}$", RegexOptions.CultureInvariant);

    public string Resolve(string reference)
    {
        var key = reference.Trim();
        if (!AllowedReference.IsMatch(key))
            throw new InvalidOperationException("Tên biến môi trường credential không hợp lệ.");
        var value = Environment.GetEnvironmentVariable(key);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"Credential reference {key} chưa được cấu hình trong môi trường chạy.");
        return value.Trim();
    }
}

public sealed partial class SePayPaymentProvider(
    PaymentSettings settings,
    HttpClient httpClient,
    IPaymentSecretResolver secrets,
    Func<DateTimeOffset>? now = null) : IPaymentProvider, IPaymentProviderTransactionSource
{
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.Now);
    public string Key => "SePay";

    public Task<PaymentProviderResult> CreateAsync(PaymentProviderRequest request, CancellationToken cancellationToken = default)
    {
        PaymentRules.RequireVnd(request.Amount, nameof(request.Amount), positive: true);
        if (!string.Equals(request.Currency, "VND", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("SePay chỉ hỗ trợ đối soát VND.");
        ValidateConfiguration(requireWebhook: false);
        _ = secrets.Resolve(settings.ProviderApiTokenReference);
        var account = secrets.Resolve(settings.ProviderMerchantAccountReference);
        var reference = CreateReference(request.OrderCode, request.IdempotencyKey);
        var payload = $"https://qr.sepay.vn/img?acc={Uri.EscapeDataString(account)}&bank={Uri.EscapeDataString(settings.ProviderBankCode.Trim())}&amount={request.Amount:0}&des={Uri.EscapeDataString(reference)}";
        return Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Pending, reference, QrPayload: payload,
            ExpiresAt: _now().AddMinutes(5), Amount: request.Amount, Currency: "VND",
            SafeMetadata: new Dictionary<string, string>
            {
                ["merchantAccountMasked"] = MaskAccount(account),
                ["bankAccountIdSuffix"] = Suffix(settings.ProviderBankAccountId),
                ["mode"] = "sepay-api-v2"
            }));
    }

    public async Task<PaymentProviderResult> GetStatusAsync(string providerReference, CancellationToken cancellationToken = default)
    {
        try
        {
            var transactions = await QueryAsync(null, providerReference, cancellationToken);
            var exact = transactions.Where(x => string.Equals(x.ReferenceToken, providerReference, StringComparison.OrdinalIgnoreCase)).ToArray();
            return exact.Length switch
            {
                0 => new(PaymentAttemptStatus.Pending, providerReference, FailureCode: "NOT_RECEIVED", FailureMessage: "SePay chưa ghi nhận tiền vào khớp tham chiếu."),
                > 1 => new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "DUPLICATE_MATCH", FailureMessage: "Có nhiều giao dịch khớp tham chiếu; cần đối soát trước khi xác nhận."),
                _ => new(PaymentAttemptStatus.Succeeded, providerReference, exact[0].TransactionId,
                    Amount: exact[0].Amount, Currency: exact[0].Currency, SafeMetadata: exact[0].SafeMetadata,
                    Verification: PaymentVerificationLevel.ProviderApi)
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "PROVIDER_TIMEOUT", FailureMessage: "SePay quá thời gian phản hồi; chưa thể xác nhận thanh toán.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException)
        {
            return new(PaymentAttemptStatus.Unknown, providerReference, FailureCode: "PROVIDER_UNAVAILABLE", FailureMessage: "Không thể xác minh với SePay; giữ nguyên tham chiếu để kiểm tra lại.");
        }
    }

    public Task<PaymentProviderResult> CancelAsync(string providerReference, CancellationToken cancellationToken = default) =>
        Task.FromResult(new PaymentProviderResult(PaymentAttemptStatus.Unknown, providerReference,
            FailureCode: "CANCEL_NOT_SUPPORTED", FailureMessage: "Không thể hủy chuyển khoản ngân hàng; phải đối soát tham chiếu trước khi tạo giao dịch khác."));

    public Task<IReadOnlyList<ProviderTransactionEvidence>> TransactionsAsync(DateOnly businessDate, CancellationToken cancellationToken = default) =>
        QueryAsync(businessDate, null, cancellationToken);

    public ProviderTransactionEvidence VerifyAndParseCallback(PaymentWebhookEnvelope envelope)
    {
        if (!string.Equals(envelope.Provider, Key, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Provider callback không khớp.");
        ValidateConfiguration(requireWebhook: true);
        var timestamp = DateTimeOffset.FromUnixTimeSeconds(envelope.Timestamp);
        if (Math.Abs((_now() - timestamp).TotalMinutes) > 5)
            throw new InvalidOperationException("Callback đã hết cửa sổ chống replay.");
        var secret = secrets.Resolve(settings.ProviderWebhookSecretReference);
        var prefix = Encoding.UTF8.GetBytes($"{envelope.Timestamp}.");
        var signed = new byte[prefix.Length + envelope.RawBody.Length];
        prefix.CopyTo(signed, 0);
        envelope.RawBody.Span.CopyTo(signed.AsSpan(prefix.Length));
        var expected = Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), signed)).ToLowerInvariant();
        var provided = NormalizeSignature(envelope.Signature);
        if (provided.Length != expected.Length || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(provided), Encoding.ASCII.GetBytes(expected)))
            throw new UnauthorizedAccessException("Chữ ký callback không hợp lệ.");
        using var document = JsonDocument.Parse(envelope.RawBody);
        return ParseTransaction(document.RootElement, PaymentVerificationLevel.SignedWebhook);
    }

    private async Task<IReadOnlyList<ProviderTransactionEvidence>> QueryAsync(DateOnly? date, string? query, CancellationToken cancellationToken)
    {
        ValidateConfiguration(requireWebhook: false);
        var token = secrets.Resolve(settings.ProviderApiTokenReference);
        using var operationTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        operationTimeout.CancelAfter(TimeSpan.FromSeconds(30));
        var operationToken = operationTimeout.Token;
        var parameters = new List<string>
        {
            $"bank_account_id={Uri.EscapeDataString(settings.ProviderBankAccountId.Trim())}",
            "transfer_type=in",
            "per_page=100",
            "timestamp_format=iso8601"
        };
        if (date.HasValue)
        {
            parameters.Add($"transaction_date_from={Uri.EscapeDataString(date.Value.ToString("yyyy-MM-dd") + " 00:00:00")}");
            parameters.Add($"transaction_date_to={Uri.EscapeDataString(date.Value.ToString("yyyy-MM-dd") + " 23:59:59")}");
        }
        if (!string.IsNullOrWhiteSpace(query)) parameters.Add($"q={Uri.EscapeDataString(query.Trim())}");
        var result = new List<ProviderTransactionEvidence>();
        for (var page = 1; page <= 100; page++)
        {
            var endpoint = $"{settings.ProviderApiBaseUrl.TrimEnd('/')}/v2/transactions?{string.Join('&', parameters)}&page={page}";
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(operationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) throw new HttpRequestException("SePay API không khả dụng.", null, response.StatusCode);
            await using var body = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var document = await JsonDocument.ParseAsync(body, cancellationToken: timeout.Token);
            if (!document.RootElement.TryGetProperty("status", out var status) || status.GetString() != "success"
                || !document.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
                throw new JsonException("SePay API trả dữ liệu không hợp lệ.");
            result.AddRange(data.EnumerateArray().Select(x => ParseTransaction(x, PaymentVerificationLevel.ProviderApi)));
            var hasMore = document.RootElement.TryGetProperty("meta", out var meta)
                && meta.TryGetProperty("pagination", out var pagination)
                && pagination.TryGetProperty("has_more", out var more)
                && more.ValueKind == JsonValueKind.True;
            if (!hasMore) return result;
        }
        throw new InvalidOperationException("SePay trả quá giới hạn 10.000 giao dịch/ngày; cần thu hẹp kỳ đối soát.");
    }

    private ProviderTransactionEvidence ParseTransaction(JsonElement element, PaymentVerificationLevel verification)
    {
        var transactionId = RequiredString(element, "id");
        var direction = String(element, "transfer_type", "transferType").ToLowerInvariant();
        var accountId = String(element, "bank_account_id", "bankAccountId");
        if (direction != "in") throw new InvalidOperationException("Giao dịch callback không phải tiền vào.");
        if (string.IsNullOrWhiteSpace(accountId))
        {
            var accountNumber = String(element, "account_number", "accountNumber");
            if (!string.Equals(accountNumber, secrets.Resolve(settings.ProviderMerchantAccountReference), StringComparison.Ordinal))
                throw new InvalidOperationException("Giao dịch callback không thuộc tài khoản đã cấu hình.");
            accountId = settings.ProviderBankAccountId.Trim();
        }
        if (!string.Equals(accountId, settings.ProviderBankAccountId.Trim(), StringComparison.Ordinal))
            throw new InvalidOperationException("Giao dịch callback không thuộc tài khoản đã cấu hình.");
        var amount = Decimal(element, "amount_in", "transferAmount");
        PaymentRules.RequireVnd(amount, nameof(amount), positive: true);
        var content = String(element, "transaction_content", "content");
        var reference = ReferenceRegex().Matches(content).Select(x => x.Value).FirstOrDefault() ?? "";
        if (!DateTimeOffset.TryParse(String(element, "transaction_date", "transactionDate"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var occurred))
            throw new JsonException("Thời gian giao dịch provider không hợp lệ.");
        return new(Key, transactionId, occurred, amount, "VND", direction, reference, accountId,
            new Dictionary<string, string>
            {
                ["bankBrand"] = Sanitize(String(element, "bank_brand_name", "gateway"), 30),
                ["accountIdSuffix"] = Suffix(accountId),
                ["verification"] = verification.ToString()
            });
    }

    private void ValidateConfiguration(bool requireWebhook)
    {
        settings.Validate();
        if (!string.Equals(settings.QrProvider, Key, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Provider QR không phải SePay.");
        if (requireWebhook && string.IsNullOrWhiteSpace(settings.ProviderWebhookSecretReference))
            throw new InvalidOperationException("Chưa cấu hình webhook secret reference.");
    }

    private static string CreateReference(string orderCode, string idempotencyKey)
    {
        var order = new string(orderCode.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).Take(53).ToArray());
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey)))[..8];
        return $"POS{order}{hash}";
    }

    private static string NormalizeSignature(string value)
    {
        var clean = value.Trim();
        if (clean.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)) clean = clean[7..];
        return clean.ToLowerInvariant();
    }

    private static string RequiredString(JsonElement value, params string[] names)
    {
        var result = String(value, names);
        return string.IsNullOrWhiteSpace(result) ? throw new JsonException($"Thiếu trường {names[0]}.") : result;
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
                    ? number : decimal.TryParse(property.ToString(), CultureInfo.InvariantCulture, out number) ? number : 0m;
        return 0m;
    }

    private static string MaskAccount(string account) => account.Length <= 4 ? "****" : $"***{account[^4..]}";
    private static string Suffix(string value) => value.Length <= 6 ? "***" : $"***{value[^6..]}";
    private static string Sanitize(string value, int limit) => new(value.Where(x => !char.IsControl(x)).Take(limit).ToArray());

    [GeneratedRegex(@"(?<![A-Z0-9])POS[A-Z0-9]{8,64}(?![A-Z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReferenceRegex();
}
