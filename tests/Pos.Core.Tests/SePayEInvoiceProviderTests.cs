using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class SePayEInvoiceProviderTests
{
    private static ReceiptInvoiceSettings Settings
    {
        get
        {
            var invoice = new EInvoiceConfiguration(
                EInvoiceMode.Mandatory,
                "SePay",
                "0101234567",
                "SEPAY_EINVOICE_CLIENT_SECRET",
                EInvoiceSigningMode.ProviderManaged,
                "1",
                "C26TSE",
                SandboxHealthy: true,
                ApiBaseUrl: "https://einvoice-api-sandbox.sepay.vn",
                ClientIdReference: "SEPAY_EINVOICE_CLIENT_ID",
                ProviderAccountId: "account-1");
            return new(new SellerSnapshot("Quán Việt", "1 Nguyễn Huệ", "0101234567"), new(), new(),
                invoice with { VerifiedConfigurationFingerprint = invoice.ConfigurationFingerprint() });
        }
    }

    [Fact]
    public async Task Create_maps_invoice_contract_and_returns_durable_tracking_code_before_poll()
    {
        var handler = new QueueHandler(
            Json(HttpStatusCode.OK, """{"success":true,"data":{"access_token":"token-1","expires_in":86400}}"""),
            Json(HttpStatusCode.Accepted, """{"success":true,"data":{"tracking_code":"track-1"}}"""));
        var provider = Provider(handler);
        var request = Request();

        var result = await provider.IssueAsync(request, Snapshot(), Settings);

        Assert.Equal(EInvoiceState.Submitting, result.State);
        Assert.Equal("track-1", result.ProviderTrackingCode);
        Assert.Equal("Basic", handler.Requests[0].AuthorizationScheme);
        Assert.Equal(Convert.ToBase64String(Encoding.UTF8.GetBytes("client-id:client-secret")), handler.Requests[0].AuthorizationParameter);
        Assert.Equal("Bearer", handler.Requests[1].AuthorizationScheme);
        using var body = JsonDocument.Parse(handler.Requests[1].Body);
        var root = body.RootElement;
        Assert.Equal("account-1", root.GetProperty("provider_account_id").GetString());
        Assert.Equal("1", root.GetProperty("template_code").GetString());
        Assert.Equal("C26TSE", root.GetProperty("invoice_series").GetString());
        Assert.Equal("VND", root.GetProperty("currency").GetString());
        Assert.False(root.GetProperty("is_draft").GetBoolean());
        Assert.Equal("Công ty Mua", root.GetProperty("buyer").GetProperty("name").GetString());
        Assert.Equal(3, root.GetProperty("items").GetArrayLength());
        Assert.Equal(3, root.GetProperty("items")[1].GetProperty("line_type").GetInt32());
        Assert.Equal("Phụ thu Phí phục vụ", root.GetProperty("items")[2].GetProperty("item_name").GetString());
    }

    [Fact]
    public async Task Unknown_create_timeout_queries_reference_before_any_second_create()
    {
        var reference = Reference();
        var handler = new QueueHandler(
            Json(HttpStatusCode.OK, """{"success":true,"data":{"access_token":"token-1","expires_in":86400}}"""),
            Json(HttpStatusCode.OK, """{"success":true,"data":{"reference_code":"REFERENCE","invoice_number":"0000122","status":"issued","total_amount":115500,"pdf_url":"https://portal.example/recovered.pdf"}}""".Replace("REFERENCE", reference)));
        var provider = Provider(handler);

        var result = await provider.IssueAsync(Request() with { State = EInvoiceState.Unknown }, Snapshot(), Settings);

        Assert.Equal(EInvoiceState.Issued, result.State);
        Assert.Equal("0000122", result.Record!.InvoiceNumber);
        Assert.Equal(2, handler.Requests.Count);
        Assert.EndsWith("/v1/invoices/" + reference, handler.Requests[1].Uri);
    }

    [Fact]
    public async Task Status_uses_same_tracking_code_and_maps_issued_invoice()
    {
        var reference = Reference();
        var handler = new QueueHandler(
            Json(HttpStatusCode.OK, """{"success":true,"data":{"access_token":"token-1","expires_in":86400}}"""),
            Json(HttpStatusCode.OK, """{"success":true,"data":{"reference_code":"REFERENCE","status":"Success","invoice":{"reference_code":"REFERENCE","invoice_number":"0000123","issued_date":"2026-09-08","pdf_url":"https://portal.example/invoice.pdf","xml_url":null,"status":"issued"}}}""".Replace("REFERENCE", reference)),
            Json(HttpStatusCode.OK, """{"success":true,"data":{"reference_code":"REFERENCE","total_amount":115500}}""".Replace("REFERENCE", reference)));
        var provider = Provider(handler);

        var result = await provider.GetStatusAsync(Request() with { ProviderTrackingCode = "track/one" }, Snapshot(), Settings);

        Assert.Equal(EInvoiceState.Issued, result.State);
        Assert.Equal("0000123", result.Record!.InvoiceNumber);
        Assert.Equal("Issued", result.Record.TaxAuthorityStatus);
        Assert.EndsWith("/v1/invoices/create/check/track%2Fone", handler.Requests[1].Uri);
        Assert.EndsWith("/v1/invoices/" + reference, handler.Requests[2].Uri);
    }

    [Fact]
    public async Task Adjustment_maps_negative_refund_and_reuses_tracking_for_status()
    {
        var handler = new QueueHandler(
            Json(HttpStatusCode.OK, """{"success":true,"data":{"access_token":"token-1","expires_in":86400}}"""),
            Json(HttpStatusCode.Accepted, """{"success":true,"data":{"tracking_code":"correction-track"}}"""),
            Json(HttpStatusCode.OK, """{"success":true,"data":{"status":"Success","invoice":{"reference_code":"adjusted-ref","invoice_number":"ADJ-1"}}}"""));
        var provider = Provider(handler);
        var correction = Correction(EInvoiceCorrectionKind.Adjustment);
        var original = new EInvoiceRecord("request-1", "original-ref", "0000123", "1", "C26TSE", DateTimeOffset.Now);

        var submitted = await provider.CorrectAsync(correction, original, Snapshot(), Settings);
        var completed = await provider.GetCorrectionStatusAsync(correction with { ProviderTrackingCode = submitted.ProviderTrackingCode }, Settings);

        Assert.Equal(EInvoiceCorrectionState.Submitting, submitted.State);
        Assert.Equal(EInvoiceCorrectionState.Completed, completed.State);
        Assert.Equal("ADJ-1", completed.InvoiceNumber);
        using var payload = JsonDocument.Parse(handler.Requests[1].Body);
        Assert.Equal("original-ref", payload.RootElement.GetProperty("original_invoice_reference_code").GetString());
        Assert.Equal("decrease", payload.RootElement.GetProperty("adjustment_type").GetString());
        Assert.Equal(-20_000m, payload.RootElement.GetProperty("total_amount").GetDecimal());
        Assert.EndsWith("/v1/invoices/adjust/check/correction-track", handler.Requests[2].Uri);
    }

    [Fact]
    public async Task Email_delivery_reads_provider_log_and_persists_only_masked_destination()
    {
        var handler = new QueueHandler(
            Json(HttpStatusCode.OK, """{"success":true,"data":{"access_token":"token-1","expires_in":86400}}"""),
            Json(HttpStatusCode.OK, """{"success":true,"data":{"paging":{"total":1},"items":[{"reference_code":"reference-1","to_email":"buyer@example.test","status":"sent"}]}}"""));
        var provider = Provider(handler);
        var record = new EInvoiceRecord("request-1", "reference-1", "INV-1", "1", "C26TSE", DateTimeOffset.Now);

        var result = await provider.SendToBuyerAsync(record, EInvoiceDeliveryChannel.Email, "buyer@example.test", Settings);

        Assert.Equal(EInvoiceDeliveryState.Delivered, result.State);
        Assert.Equal("bu***@example.test", result.MaskedDestination);
        Assert.DoesNotContain("buyer@example.test", JsonSerializer.Serialize(result));
    }

    [Fact]
    public async Task Configuration_health_checks_account_template_and_never_serializes_secrets()
    {
        var handler = new QueueHandler(
            Json(HttpStatusCode.OK, """{"success":true,"data":{"access_token":"token-1","expires_in":86400}}"""),
            Json(HttpStatusCode.OK, """{"success":true,"data":{"id":"account-1","active":true,"tax_authority_approved_date":"2026-01-01","templates":[{"template_code":"1","invoice_series":"C26TSE"}]}}"""));
        var provider = Provider(handler);

        var result = await provider.TestConfigurationAsync(Settings);

        Assert.True(result.Healthy);
        Assert.DoesNotContain("client-secret", handler.Requests[1].Body);
        Assert.DoesNotContain("client-id", handler.Requests[1].Body);
    }

    [Fact]
    public void Production_configuration_rejects_non_SePay_host_and_literal_credentials()
    {
        Assert.Throws<InvalidOperationException>(() => (Settings.Invoice with { ApiBaseUrl = "https://attacker.example" }).Validate());
        Assert.Throws<InvalidOperationException>(() => (Settings.Invoice with { SecretReference = "actual-secret-value" }).Validate());
        Assert.Throws<InvalidOperationException>(() => (Settings.Invoice with { Serial = "C26TXX" }).Validate(requireHealthy: true));
    }

    private static string Reference()
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("einvoice:ORD-1:v1"));
        return new Guid(hash.AsSpan(0, 16)).ToString();
    }

    private static SePayEInvoiceProvider Provider(HttpMessageHandler handler) =>
        new(new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan }, new Secrets());

    private static EInvoiceRequest Request() => new(
        "request-1", "ORD-1", "einvoice:ORD-1:v1", EInvoiceState.Queued,
        new BuyerInfo("Công ty Mua", "0109999999", "2 Lê Lợi", "buyer@example.test", "0900000000"),
        new DateTimeOffset(2026, 9, 8, 10, 0, 0, TimeSpan.FromHours(7)),
        new DateTimeOffset(2026, 9, 8, 10, 0, 0, TimeSpan.FromHours(7)));

    private static EInvoiceCorrectionWork Correction(EInvoiceCorrectionKind kind) => new(
        "correction-1", "ORD-1", "refund-1", 20_000m, "Khách trả món", Request().Buyer, kind,
        EInvoiceCorrectionState.PendingChoice, "", "", "", "", DateTimeOffset.Now, DateTimeOffset.Now);

    private static ReceiptSnapshot Snapshot() => new(
        "ORD-1",
        new DateTimeOffset(2026, 9, 8, 10, 0, 0, TimeSpan.FromHours(7)),
        Settings.Seller,
        "Thu ngân",
        "shift-1",
        [new OrderItem("Cà phê sữa", 100_000m, 1, ProductId: "coffee")],
        100_000m,
        0.1m,
        10_500m,
        115_500m,
        [new PriceAdjustment("coupon", PriceAdjustmentSource.Coupon, PriceAdjustmentKind.FixedAmount, "Coupon", 5_000m, 5_000m)],
        5_000m,
        [new ReceiptPaymentLine("Tiền mặt", 115_500m, 120_000m, 4_500m)],
        new(),
        48,
        ServiceCharges: [new AppliedServiceChargeSnapshot("service", "SERVICE", "Phí phục vụ", 1, 1, ServiceChargeKind.FixedAmount, 10_000m, 10_000m, ServiceChargeVatTreatment.Taxable, SalesChannel.Takeaway, "", DateTimeOffset.UtcNow)]);

    private static HttpResponseMessage Json(HttpStatusCode status, string json) => new(status)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };

    private sealed class Secrets : IPaymentSecretResolver
    {
        public string Resolve(string reference) => reference switch
        {
            "SEPAY_EINVOICE_CLIENT_ID" => "client-id",
            "SEPAY_EINVOICE_CLIENT_SECRET" => "client-secret",
            _ => throw new InvalidOperationException()
        };
    }

    private sealed class QueueHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> _responses = new(responses);
        public List<CapturedRequest> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new(
                request.RequestUri!.ToString(),
                request.Headers.Authorization?.Scheme ?? "",
                request.Headers.Authorization?.Parameter ?? "",
                request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
            return _responses.Dequeue();
        }
    }

    private sealed record CapturedRequest(string Uri, string AuthorizationScheme, string AuthorizationParameter, string Body);
}
