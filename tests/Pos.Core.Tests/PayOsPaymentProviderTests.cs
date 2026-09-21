using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class PayOsPaymentProviderTests
{
    private static readonly DateTimeOffset At = new(2026, 9, 20, 8, 30, 0, TimeSpan.FromHours(7));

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
            .Select(x => JsonSerializer.Serialize(x.Name) + ":" + Json(x.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(',', value.EnumerateArray().Select(Json)) + "]",
        JsonValueKind.String => JsonSerializer.Serialize(value.GetString()),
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
