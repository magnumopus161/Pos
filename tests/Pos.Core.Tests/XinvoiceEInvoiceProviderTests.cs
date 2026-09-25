using System.Net;
using System.Text;
using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class XinvoiceEInvoiceProviderTests
{
    private static EInvoiceConfiguration Config
    {
        get
        {
            var config = new EInvoiceConfiguration(EInvoiceMode.Optional, "Xinvoice", "0101234567",
                "XINVOICE_APP_SECRET", EInvoiceSigningMode.ProviderManaged, Serial: "1C26TAA",
                SandboxHealthy: true, ApiBaseUrl: "https://openapi.casso.vn/xinvoice/v1",
                ClientIdReference: "XINVOICE_APP_ID");
            return config with { VerifiedConfigurationFingerprint = config.ConfigurationFingerprint() };
        }
    }
    private static ReceiptInvoiceSettings Settings => new(new SellerSnapshot("Quán", TaxCode: "0101234567"), new(), new(), Config);
    private static EInvoiceRequest Request(EInvoiceState state = EInvoiceState.Queued) =>
        new("request-1", "ORDER-1", "invoice:ORDER-1", state, new BuyerInfo(Name: "Khách"), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
    private static ReceiptSnapshot Snapshot => new("ORDER-1", DateTimeOffset.UtcNow, new SellerSnapshot("Quán"), "Thu ngân", "shift",
        [new OrderItem("Trà", 20000m, 2)], 40000m, 0m, 0m, 40000m, [], 0m,
        [new ReceiptPaymentLine("Tiền mặt", 40000m)], new(), 58);

    [Fact]
    public async Task Fresh_issue_posts_once_with_casso_token_and_keeps_provider_id_for_poll()
    {
        var handler = new StubHandler(
            """{"access_token":"token"}""",
            """{"code":"SUCCEED","data":{"id":"11111111-1111-1111-1111-111111111111","status":"processing","metadata":{"posOrderCode":"ORDER-1","posRequestId":"request-1"}}}""");
        var result = await new XinvoiceEInvoiceProvider(new HttpClient(handler), new Secrets()).IssueAsync(Request(), Snapshot, Settings);
        Assert.Equal(EInvoiceState.Submitting, result.State);
        Assert.Equal("11111111-1111-1111-1111-111111111111", result.ProviderTrackingCode);
        Assert.Equal("https://openapi.casso.vn/oauth/token", handler.Uris[0]);
        Assert.Equal("https://openapi.casso.vn/xinvoice/v1/invoices/issue", handler.Uris[1]);
        Assert.Contains("app_id=id&app_secret=secret", handler.Bodies[0]);
        Assert.Equal("Bearer token", handler.Authorizations[1]);
        using var body = JsonDocument.Parse(handler.Bodies[1]);
        Assert.Equal("1C26TAA", body.RootElement.GetProperty("seriesNotation").GetString());
        Assert.Equal("20000", body.RootElement.GetProperty("items")[0].GetProperty("unitPrice").GetString());
        Assert.Equal("ORDER-1", body.RootElement.GetProperty("metadata").GetProperty("posOrderCode").GetString());
    }

    [Fact]
    public async Task Development_draft_only_posts_draft_and_never_marks_it_issued_even_if_provider_reports_valid()
    {
        const string id = "11111111-1111-1111-1111-111111111111";
        var handler = new StubHandler("""{"access_token":"token"}""",
            """{"code":"SUCCEED","data":{"id":"11111111-1111-1111-1111-111111111111","status":"draft","metadata":{"posOrderCode":"ORDER-1","posRequestId":"request-1"}}}""",
            """{"access_token":"token"}""",
            """{"code":"SUCCEED","data":{"id":"11111111-1111-1111-1111-111111111111","status":"valid","metadata":{"posOrderCode":"ORDER-1","posRequestId":"request-1"},"summary":{"totalPayment":"40000"},"invoiceNumber":"0000123"}}""");
        var draftProvider = new XinvoiceEInvoiceProvider(new HttpClient(handler), new Secrets(), draftOnly: true);
        var first = await draftProvider.IssueAsync(Request(), Snapshot, Settings);
        Assert.Equal(EInvoiceState.Submitting, first.State);
        Assert.Equal("DRAFT:" + id, first.ProviderTrackingCode);
        Assert.Equal("https://openapi.casso.vn/xinvoice/v1/invoices/draft", handler.Uris[1]);
        // A Release process opening a saved draft cannot silently change it to an issued record.
        var releaseProvider = new XinvoiceEInvoiceProvider(new HttpClient(handler), new Secrets());
        var polled = await releaseProvider.IssueAsync(Request(EInvoiceState.Submitting) with { ProviderTrackingCode = first.ProviderTrackingCode }, Snapshot, Settings);
        Assert.Equal(EInvoiceState.Unknown, polled.State);
        Assert.Null(polled.Record);
        Assert.EndsWith("/invoices/" + id, handler.Uris[3]);
        Assert.DoesNotContain(handler.Uris, uri => uri.EndsWith("/invoices/issue", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Draft_minimal_response_remains_pending_and_cannot_repeat_post_after_restart()
    {
        var handler = new StubHandler("""{"access_token":"token"}""",
            """{"code":"SUCCEED","data":{"id":"11111111-1111-1111-1111-111111111111","status":"draft"}}""");
        var provider = new XinvoiceEInvoiceProvider(new HttpClient(handler), new Secrets(), draftOnly: true);
        var first = await provider.IssueAsync(Request(), Snapshot, Settings);
        Assert.Equal(EInvoiceState.Submitting, first.State);
        Assert.StartsWith("DRAFT:", first.ProviderTrackingCode);
        // An interrupted POST without a returned ID must not be retried either.
        var retry = await provider.IssueAsync(Request(EInvoiceState.Unknown), Snapshot, Settings);
        Assert.Equal(EInvoiceState.Unknown, retry.State);
        Assert.Equal(2, handler.Uris.Count);
        Assert.EndsWith("/invoices/draft", handler.Uris[1]);
    }

    [Theory]
    [InlineData(EInvoiceState.Unknown)]
    [InlineData(EInvoiceState.Submitting)]
    [InlineData(EInvoiceState.Failed)]
    public async Task Untracked_previous_attempt_must_never_post_again(EInvoiceState state)
    {
        var handler = new StubHandler();
        var result = await new XinvoiceEInvoiceProvider(new HttpClient(handler), new Secrets()).IssueAsync(Request(state), Snapshot, Settings);
        Assert.Equal(EInvoiceState.Unknown, result.State);
        Assert.Empty(handler.Uris);
    }

    [Fact]
    public async Task Tracked_request_polls_existing_id_and_maps_valid_document()
    {
        var handler = new StubHandler("""{"access_token":"token"}""",
            """{"code":"SUCCEED","data":{"id":"11111111-1111-1111-1111-111111111111","status":"valid","metadata":{"posOrderCode":"ORDER-1","posRequestId":"request-1"},"summary":{"totalPayment":"40000"},"invoiceNumber":"0000123","serverIssuedAt":"2026-09-24T10:00:00+07:00"}}""");
        var result = await new XinvoiceEInvoiceProvider(new HttpClient(handler), new Secrets()).IssueAsync(
            Request(EInvoiceState.Unknown) with { ProviderTrackingCode = "11111111-1111-1111-1111-111111111111" }, Snapshot, Settings);
        Assert.Equal(EInvoiceState.Issued, result.State);
        Assert.Equal("0000123", result.Record!.InvoiceNumber);
        Assert.EndsWith("/invoices/11111111-1111-1111-1111-111111111111", handler.Uris[1]);
    }

    [Fact]
    public async Task Missing_id_after_issue_is_unknown_and_restarting_does_not_post_twice()
    {
        var handler = new StubHandler("""{"access_token":"token"}""", """{"code":"SUCCEED","data":{"status":"processing"}}""");
        var provider = new XinvoiceEInvoiceProvider(new HttpClient(handler), new Secrets());
        var first = await provider.IssueAsync(Request(), Snapshot, Settings);
        Assert.Equal(EInvoiceState.Unknown, first.State);
        var retry = await provider.IssueAsync(Request(EInvoiceState.Unknown), Snapshot, Settings);
        Assert.Equal(EInvoiceState.Unknown, retry.State);
        Assert.Equal(2, handler.Uris.Count);
    }

    [Fact]
    public async Task Valid_invoice_with_different_total_must_not_be_marked_issued()
    {
        var handler = new StubHandler("""{"access_token":"token"}""",
            """{"code":"SUCCEED","data":{"id":"11111111-1111-1111-1111-111111111111","status":"valid","metadata":{"posOrderCode":"ORDER-1","posRequestId":"request-1"},"summary":{"totalPayment":"39999"},"invoiceNumber":"0000123"}}""");
        var result = await new XinvoiceEInvoiceProvider(new HttpClient(handler), new Secrets()).GetStatusAsync(
            Request(EInvoiceState.Submitting) with { ProviderTrackingCode = "11111111-1111-1111-1111-111111111111" }, Snapshot, Settings);
        Assert.Equal(EInvoiceState.Unknown, result.State);
        Assert.Null(result.Record);
    }

    [Fact]
    public async Task Unsupported_tax_or_discount_fails_before_any_http_request()
    {
        var handler = new StubHandler();
        var provider = new XinvoiceEInvoiceProvider(new HttpClient(handler), new Secrets());
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.IssueAsync(Request(), Snapshot with { Tax = 100m }, Settings));
        await Assert.ThrowsAsync<InvalidOperationException>(() => provider.IssueAsync(Request(), Snapshot with { DiscountTotal = 100m }, Settings));
        Assert.Empty(handler.Uris);
    }

    private sealed class Secrets : IPaymentSecretResolver
    {
        public string Resolve(string reference) => reference switch
        {
            "XINVOICE_APP_ID" => "id", "XINVOICE_APP_SECRET" => "secret", _ => throw new InvalidOperationException()
        };
    }
    private sealed class StubHandler(params string[] responses) : HttpMessageHandler
    {
        private int _index;
        public List<string> Uris { get; } = [];
        public List<string> Bodies { get; } = [];
        public List<string> Authorizations { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uris.Add(request.RequestUri!.AbsoluteUri);
            Authorizations.Add(request.Headers.Authorization?.ToString() ?? "");
            Bodies.Add(request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(responses[_index++], Encoding.UTF8, "application/json") };
        }
    }
}
