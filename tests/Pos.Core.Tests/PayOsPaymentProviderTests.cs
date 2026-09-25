using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class PayOsPaymentProviderTests
{
    private static readonly DateTimeOffset At = new(2026, 9, 20, 8, 30, 0, TimeSpan.FromHours(7));
    private static readonly JsonSerializerOptions SignatureJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    [Fact]
    public async Task Creates_signed_payment_link_and_confirms_exact_paid_transaction()
    {
        var calls = new List<HttpRequestMessage>();
        var handler = new StubHandler(async request =>
        {
            calls.Add(await CloneAsync(request));
            if (request.Method == HttpMethod.Post)
                return JsonResponse(Signed(new
                {
                    paymentLinkId = "link-123",
                    orderCode = 123456789012345L,
                    amount = 54_000,
                    description = "POS 001",
                    status = "PENDING",
                    qrCode = "000201-PAYOS-QR"
                }));
            return JsonResponse(Signed(new
            {
                paymentLinkId = "link-123",
                orderCode = 123456789012345L,
                amount = 54_000,
                amountPaid = 54_000,
                status = "PAID",
                transactions = new[] { new { reference = "PAYOS-TX-1", amount = 54_000, transactionDateTime = "2026-09-20T08:31:00+07:00" } }
            }));
        });
        var provider = Provider(handler);

        var created = await provider.CreateAsync(new("ORD-001", 54_000m, "VND", "attempt-001"));
        var paid = await provider.GetStatusAsync(created.ProviderReference);

        Assert.Equal(PaymentAttemptStatus.Pending, created.Status);
        Assert.Equal("link-123", created.ProviderReference);
        Assert.Equal("000201-PAYOS-QR", created.QrPayload);
        Assert.Null(created.ExpiresAt); // PayOS remains authoritative; the POS must not invent a local expiry.
        Assert.Equal(PaymentAttemptStatus.Succeeded, paid.Status);
        Assert.Equal("PAYOS-TX-1", paid.ProviderTransactionId);
        Assert.Equal(54_000m, paid.Amount);
        Assert.Equal(PaymentVerificationLevel.ProviderApi, paid.Verification);
        Assert.All(calls, call =>
        {
            Assert.Equal("client-id", call.Headers.GetValues("x-client-id").Single());
            Assert.Equal("api-key", call.Headers.GetValues("x-api-key").Single());
            Assert.StartsWith("https://api-merchant.payos.vn/", call.RequestUri!.AbsoluteUri);
        });
        var createBody = await calls[0].Content!.ReadAsStringAsync();
        Assert.Contains("\"signature\"", createBody);
        Assert.Contains("\"returnUrl\":\"https://payos.vn\"", createBody);
        Assert.Contains("\"cancelUrl\":\"https://payos.vn\"", createBody);
        Assert.DoesNotContain("api-key", createBody);
        Assert.DoesNotContain("checksum-key", createBody);
    }

    [Fact]
    public async Task Get_payment_uses_documented_data_id_for_paid_status_and_reconciliation_without_duplicate_reference()
    {
        const string link = "payos-link-123";
        const string orderCode = "123456789012345";
        var response = Signed(new
        {
            id = link,
            orderCode = 123456789012345L,
            amount = 54_000,
            amountPaid = 54_000,
            status = "PAID",
            transactions = new[] { new { reference = "bank-tx-123", amount = 54_000, transactionDateTime = "2026-09-20T08:31:00+07:00" } }
        });
        var provider = Provider(new StubHandler(_ => Task.FromResult(JsonResponse(response))));

        var paid = await provider.GetStatusAsync(link);
        Assert.Equal(PaymentAttemptStatus.Succeeded, paid.Status);
        Assert.Equal(link, paid.ProviderReference);
        Assert.Equal("bank-tx-123", paid.ProviderTransactionId);
        Assert.Equal(link, Assert.Single(await provider.TransactionsForReferencesAsync(new DateOnly(2026, 9, 20), [link])).ReferenceToken);

        // An intent persisted before POST may be queried by its orderCode instead.
        var intent = await provider.GetStatusAsync(orderCode);
        Assert.Equal(PaymentAttemptStatus.Succeeded, intent.Status);
        Assert.Equal(orderCode, intent.ProviderReference);
        Assert.Equal(orderCode, Assert.Single(await provider.TransactionsForReferencesAsync(new DateOnly(2026, 9, 20), [orderCode])).ReferenceToken);

        var unrelated = await provider.GetStatusAsync("other-link");
        Assert.Equal(PaymentAttemptStatus.Unknown, unrelated.Status);
        Assert.Equal("PROVIDER_RESPONSE_REJECTED", unrelated.FailureCode);
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.TransactionsForReferencesAsync(new DateOnly(2026, 9, 20), ["other-link"]));
    }

    [Fact]
    public async Task Paid_response_with_Vietnamese_bank_transaction_verifies_official_JavaScript_signature()
    {
        // Independently generated with payOS's documented JSON.stringify(array-of-sorted-objects)
        // canonicalization in Node. The old .NET default encoder escaped Vietnamese characters,
        // so this PAID response failed signature verification although an empty PENDING response passed.
        const string response = """
            {"code":"00","desc":"success","data":{"paymentLinkId":"link-utf8","orderCode":123456789012345,"amount":54000,"amountPaid":54000,"status":"PAID","transactions":[{"reference":"PAYOS-TX-UTF8","amount":54000,"transactionDateTime":"2026-09-20T08:31:00+07:00","counterAccountName":"NGUYỄN VĂN A","description":"Thanh toán cà phê & trà"}]},"signature":"57c452875f8fb6b5a0daf1145cddb6aa9585a05c2fc7b7d43682394bd4912d69"}
            """;
        var provider = Provider(new StubHandler(_ => Task.FromResult(JsonResponse(response))));

        var paid = await provider.GetStatusAsync("link-utf8");
        Assert.Equal(PaymentAttemptStatus.Succeeded, paid.Status);
        Assert.Equal("PAYOS-TX-UTF8", paid.ProviderTransactionId);
        Assert.Equal(54_000m, paid.Amount);
        var transactions = await provider.TransactionsForReferencesAsync(new DateOnly(2026, 9, 20), ["link-utf8"]);
        Assert.Single(transactions);
        Assert.Equal("PAYOS-TX-UTF8", transactions[0].TransactionId);

        var tampered = response.Replace("NGUYỄN VĂN A", "NGUYỄN VĂN B", StringComparison.Ordinal);
        var tamperedProvider = Provider(new StubHandler(_ => Task.FromResult(JsonResponse(tampered))));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tamperedProvider.GetStatusAsync("link-utf8"));
    }

    [Fact]
    public async Task Rejects_tampered_provider_signature_and_accepts_signed_webhook()
    {
        var provider = Provider(new StubHandler(_ => Task.FromResult(JsonResponse("""
            {"code":"00","desc":"success","data":{"paymentLinkId":"link-1","amount":54000,"status":"PAID"},"signature":"0000000000000000000000000000000000000000000000000000000000000000"}
            """))));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => provider.GetStatusAsync("link-1"));

        var data = new
        {
            paymentLinkId = "link-2",
            orderCode = 123456789012346L,
            amount = 54_000,
            transactionDateTime = "2026-09-20T08:31:00+07:00",
            reference = "PAYOS-TX-2"
        };
        var raw = Encoding.UTF8.GetBytes(Signed(data, webhook: true));
        var evidence = provider.VerifyAndParseCallback(new("PayOS", 0, "", raw));

        Assert.Equal("PayOS", evidence.Provider);
        Assert.Equal("link-2", evidence.ReferenceToken);
        Assert.Equal(54_000m, evidence.Amount);
        Assert.Equal(PaymentVerificationLevel.SignedWebhook.ToString(), evidence.SafeMetadata["verification"]);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "PROVIDER_HTTP_401")]
    [InlineData(HttpStatusCode.Forbidden, "PROVIDER_HTTP_403")]
    [InlineData(HttpStatusCode.NotFound, "PROVIDER_HTTP_404")]
    [InlineData(HttpStatusCode.BadGateway, "PROVIDER_HTTP_502")]
    public async Task Lookup_http_failure_reports_only_safe_status_without_response_body(HttpStatusCode status, string code)
    {
        var provider = Provider(new StubHandler(_ => Task.FromResult(new HttpResponseMessage(status)
        {
            Content = new StringContent("<html>secret-provider-body</html>")
        })));
        var result = await provider.GetStatusAsync("existing-link");
        Assert.Equal(PaymentAttemptStatus.Unknown, result.Status);
        Assert.Equal("existing-link", result.ProviderReference);
        Assert.Equal(code, result.FailureCode);
        Assert.DoesNotContain("secret-provider-body", result.FailureMessage);
    }

    [Fact]
    public async Task Lookup_bad_success_payload_and_network_failure_remain_unknown_without_leaking_response()
    {
        var badJson = Provider(new StubHandler(_ => Task.FromResult(JsonResponse("<html>proxy-secret</html>"))));
        var malformed = await badJson.GetStatusAsync("existing-link");
        Assert.Equal(PaymentAttemptStatus.Unknown, malformed.Status);
        Assert.Equal("PROVIDER_RESPONSE_FORMAT", malformed.FailureCode);
        Assert.DoesNotContain("proxy-secret", malformed.FailureMessage);

        var network = Provider(new StubHandler(_ => throw new HttpRequestException("internal host and credential")));
        var unreachable = await network.GetStatusAsync("existing-link");
        Assert.Equal(PaymentAttemptStatus.Unknown, unreachable.Status);
        Assert.Equal("PROVIDER_NETWORK", unreachable.FailureCode);
        Assert.DoesNotContain("credential", unreachable.FailureMessage);
    }

    [Fact]
    public async Task Lookup_rejected_api_code_is_visible_but_provider_description_is_not()
    {
        var provider = Provider(new StubHandler(_ => Task.FromResult(JsonResponse("""
            {"code":"20","desc":"private provider text","data":null}
            """))));
        var result = await provider.GetStatusAsync("existing-link");
        Assert.Equal(PaymentAttemptStatus.Unknown, result.Status);
        Assert.Equal("PROVIDER_API_REJECTED", result.FailureCode);
        Assert.Contains("mã 20", result.FailureMessage);
        Assert.DoesNotContain("private provider text", result.FailureMessage);
    }

    [Fact]
    public async Task Settings_persist_only_PayOS_secret_references()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"pos-payos-settings-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "settings.db3");
        try
        {
            await new SqliteSettingsStore(path).SetPaymentSettingsAsync(Settings());
            var loaded = await new SqliteSettingsStore(path).GetPaymentSettingsAsync();

            Assert.Equal("PayOS", loaded.QrProvider);
            Assert.Equal(PayOsCredentialReferences.ApiKey, loaded.ProviderApiTokenReference);
            Assert.Equal(PayOsCredentialReferences.ChecksumKey, loaded.ProviderMerchantAccountReference);
            await using var database = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var copy = new MemoryStream();
            await database.CopyToAsync(copy);
            var databaseText = Encoding.UTF8.GetString(copy.ToArray());
            Assert.DoesNotContain("api-key", databaseText);
            Assert.DoesNotContain("checksum-key", databaseText);
        }
        finally
        {
            foreach (var file in Directory.GetFiles(directory))
                try { File.Delete(file); } catch (IOException) { }
            try { Directory.Delete(directory); } catch (IOException) { }
        }
    }

    [Fact]
    public void Legacy_SePay_payment_configuration_is_rejected()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => new PaymentSettings(QrProvider: "SePay").Validate());
        Assert.Contains("chỉ hỗ trợ QR PayOS", exception.Message);
    }

    [Theory]
    [InlineData("USER_CONTROLLED_API_KEY", "PAYOS_PAYMENT_CHECKSUM_KEY")]
    [InlineData("PAYOS_PAYMENT_API_KEY", "USER_CONTROLLED_CHECKSUM_KEY")]
    public void Production_configuration_rejects_editable_or_environment_credential_references(string apiReference, string checksumReference)
    {
        Assert.Throws<InvalidOperationException>(() => (Settings() with
        {
            ProviderApiTokenReference = apiReference,
            ProviderMerchantAccountReference = checksumReference,
        }).Validate());
    }

    [Theory]
    [InlineData("http://api-merchant.payos.vn")]
    [InlineData("https://evil.example")]
    [InlineData("https://api-merchant.payos.vn/redirect")]
    [InlineData("https://api-merchant.payos.vn:444")]
    public void Production_configuration_rejects_untrusted_api_url(string apiUrl)
    {
        Assert.Throws<InvalidOperationException>(() => Settings(apiUrl).Validate());
    }

    private static PayOsPaymentProvider Provider(HttpMessageHandler handler) =>
        new(Settings(), new HttpClient(handler), new DictionarySecrets(), () => At);

    private static PaymentSettings Settings(string apiUrl = "https://api-merchant.payos.vn") => new(
        QrEnabled: true,
        QrProvider: "PayOS",
        ProviderApiBaseUrl: apiUrl,
        ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
        ProviderBankAccountId: "client-id",
        ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey);

    private static string Signed(object data, bool webhook = false)
    {
        using var document = JsonDocument.Parse(JsonSerializer.Serialize(data));
        var canonical = string.Join('&', document.RootElement.EnumerateObject()
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .Select(property => $"{property.Name}={Value(property.Value)}"));
        var signature = Convert.ToHexString(HMACSHA256.HashData(
            Encoding.UTF8.GetBytes("checksum-key"), Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
        return webhook
            ? JsonSerializer.Serialize(new { code = "00", desc = "success", success = true, data, signature })
            : JsonSerializer.Serialize(new { code = "00", desc = "success", data, signature });
    }

    private static string Value(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString() ?? "",
        JsonValueKind.Number => value.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null => "",
        JsonValueKind.Array => "[" + string.Join(',', value.EnumerateArray().Select(Json)) + "]",
        JsonValueKind.Object => Json(value),
        _ => value.ToString()
    };

    private static string Json(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(',', value.EnumerateObject().OrderBy(x => x.Name, StringComparer.Ordinal)
            .Select(x => JsonSerializer.Serialize(x.Name, SignatureJsonOptions) + ":" + Json(x.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(',', value.EnumerateArray().Select(Json)) + "]",
        JsonValueKind.String => JsonSerializer.Serialize(value.GetString(), SignatureJsonOptions),
        JsonValueKind.Null => "null",
        _ => value.GetRawText()
    };

    private static HttpResponseMessage JsonResponse(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, "application/json")
    };

    private static async Task<HttpRequestMessage> CloneAsync(HttpRequestMessage request)
    {
        var clone = new HttpRequestMessage(request.Method, request.RequestUri);
        foreach (var header in request.Headers) clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        if (request.Content is not null)
            clone.Content = new StringContent(await request.Content.ReadAsStringAsync(), Encoding.UTF8, "application/json");
        return clone;
    }

    private sealed class DictionarySecrets : IPaymentSecretResolver
    {
        public string Resolve(string reference) => reference switch
        {
            PayOsCredentialReferences.ApiKey => "api-key",
            PayOsCredentialReferences.ChecksumKey => "checksum-key",
            _ => throw new InvalidOperationException()
        };
    }

    private sealed class StubHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => handler(request);
    }
}
