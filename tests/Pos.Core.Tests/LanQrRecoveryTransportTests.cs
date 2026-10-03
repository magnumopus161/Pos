using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json;
using Pos.Core;

namespace Pos.Core.Tests;

public sealed class LanQrRecoveryTransportTests
{
    private static readonly LanCreateQrPaymentCommand Intent = new(Guid.NewGuid(), "bill", 3);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Settlement_transport_posts_exact_intent_and_accepts_only_committed_projection(bool receiptOnly)
    {
        var expected = new LanQrSettlementResponse(receiptOnly ? LanQrSettlementOutcome.Replayed : LanQrSettlementOutcome.Applied,
            "order", Intent.BillId, 5, "table", "table-revision", 21600m);
        var handler = new Handler(async request =>
        {
            Assert.Equal(receiptOnly ? "/api/v1/payments/qr/settle/receipt" : "/api/v1/payments/qr/settle", request.RequestUri!.AbsolutePath);
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(Intent, await request.Content!.ReadFromJsonAsync<LanCreateQrPaymentCommand>());
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(expected) };
        });
        using var client = Client(handler);
        Assert.Equal(expected, receiptOnly ? await client.FindCommittedQrSettlementAsync(Intent) : await client.SettleQrPaymentAsync(Intent));
        Assert.Equal(1, handler.Calls);
    }

    [Theory]
    [InlineData(400, LanQrSettlementOutcome.Invalid)]
    [InlineData(404, LanQrSettlementOutcome.Missing)]
    [InlineData(409, LanQrSettlementOutcome.Conflict)]
    [InlineData(503, LanQrSettlementOutcome.Unknown)]
    public async Task Settlement_denials_are_typed_but_receipt_absence_remains_unknown(int status, LanQrSettlementOutcome outcome)
    {
        using var client = Client(new Handler(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
            { Content = JsonContent.Create(new LanQrSettlementResponse(outcome)) })));
        Assert.Equal(outcome, (await client.SettleQrPaymentAsync(Intent))!.Outcome);
        Assert.Null(await client.FindCommittedQrSettlementAsync(Intent));
        Assert.Equal(new string('a', 43), Token.GetValue(client));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not-json")]
    [InlineData("{\"outcome\":0}")]
    [InlineData("{\"outcome\":1,\"orderCode\":\"order\",\"billId\":\"other\",\"billRevision\":5,\"total\":21600}")]
    [InlineData("{\"outcome\":1,\"orderCode\":\"order\",\"billId\":\"bill\",\"billRevision\":3,\"total\":21600}")]
    [InlineData("{\"outcome\":1,\"orderCode\":\"order\",\"billId\":\"bill\",\"billRevision\":5,\"total\":-1}")]
    [InlineData("{\"outcome\":1,\"orderCode\":\"order\",\"billId\":\"bill\",\"billRevision\":5,\"total\":21600,\"tableId\":\"table\"}")]
    [InlineData("{\"outcome\":99,\"orderCode\":\"order\",\"billId\":\"bill\",\"billRevision\":5,\"total\":21600}")]
    public async Task Settlement_malformed_or_unbound_success_never_proves_commit(string json)
    {
        using var client = Client(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            { Content = new StringContent(json) })));
        Assert.Null(await client.SettleQrPaymentAsync(Intent));
        Assert.Null(await client.FindCommittedQrSettlementAsync(Intent));
    }

    [Fact]
    public async Task Settlement_receipt_rejects_nonreceipt_success_and_never_falls_back_to_settlement()
    {
        var handler = new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = JsonContent.Create(new LanQrSettlementResponse(LanQrSettlementOutcome.Applied, "order", "bill", 5, Total: 21600m)) }));
        using var client = Client(handler);
        Assert.Null(await client.FindCommittedQrSettlementAsync(Intent));
        Assert.Equal(1, handler.Calls);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.SettleQrPaymentAsync(Intent, cancellation.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.FindCommittedQrSettlementAsync(Intent, cancellation.Token));
        Assert.Equal(1, handler.Calls);
    }

    [Fact]
    public async Task Settlement_network_fault_preserves_bearer_and_original_intent()
    {
        var handler = new Handler(_ => Task.FromException<HttpResponseMessage>(new HttpRequestException()));
        using var client = Client(handler);
        Assert.Null(await client.SettleQrPaymentAsync(Intent));
        Assert.Null(await client.FindCommittedQrSettlementAsync(Intent));
        Assert.Equal(new string('a', 43), Token.GetValue(client));
        Assert.Equal(2, handler.Calls);
    }

    [Theory]
    [InlineData(200, LanQrRecoveryOutcome.Recorded)]
    [InlineData(404, LanQrRecoveryOutcome.Missing)]
    [InlineData(409, LanQrRecoveryOutcome.Conflict)]
    [InlineData(503, LanQrRecoveryOutcome.Unknown)]
    public async Task Maps_exact_status_and_outcome_and_posts_only_original_intent(int status, LanQrRecoveryOutcome outcome)
    {
        var expected = outcome == LanQrRecoveryOutcome.Recorded
            ? new LanQrRecoveryResponse(outcome, "order", 20000, PaymentSessionStatus.Paid)
            : new LanQrRecoveryResponse(outcome);
        var handler = new Handler(async request =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/api/v1/payments/qr/recover", request.RequestUri!.AbsolutePath);
            Assert.Equal(new string('a', 43), request.Headers.Authorization!.Parameter);
            var json = await request.Content!.ReadAsStringAsync();
            Assert.Equal(Intent, JsonSerializer.Deserialize<LanCreateQrPaymentCommand>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            using var document = JsonDocument.Parse(json);
            Assert.Equal(3, document.RootElement.EnumerateObject().Count());
            return new((HttpStatusCode)status) { Content = JsonContent.Create(expected) };
        });
        using var client = Client(handler);
        Assert.Equal(expected, await client.RecoverQrPaymentAsync(Intent));
        Assert.Equal(1, handler.Calls); // No create, settlement or fallback request.
    }

    [Theory]
    [InlineData(200, "{}")]
    [InlineData(200, "{\"orderCode\":\"order\",\"total\":20000,\"status\":0}")]
    [InlineData(200, "not-json")]
    [InlineData(200, "{\"outcome\":99}")]
    [InlineData(200, "{\"outcome\":0,\"orderCode\":\"order\",\"total\":20000,\"status\":999}")]
    [InlineData(200, "{\"outcome\":0,\"orderCode\":\"order\",\"total\":-1,\"status\":0}")]
    [InlineData(404, "{\"outcome\":0,\"orderCode\":\"order\",\"total\":20000,\"status\":0}")]
    [InlineData(409, "{\"outcome\":2,\"orderCode\":\"unexpected\"}")]
    [InlineData(503, "{\"outcome\":3}")]
    [InlineData(500, "{\"outcome\":1}")]
    [InlineData(403, "{\"outcome\":1}")]
    public async Task Malformed_mismatched_or_denied_response_is_unknown_and_preserves_bearer(int status, string json)
    {
        using var client = Client(new Handler(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status)
        { Content = new StringContent(json) })));
        Assert.Null(await client.RecoverQrPaymentAsync(Intent));
        Assert.Equal(new string('a', 43), Token.GetValue(client));
    }

    [Fact]
    public async Task Transport_and_internal_timeout_are_unknown_but_caller_cancellation_propagates()
    {
        foreach (var error in new Exception[] { new HttpRequestException(), new IOException(), new TaskCanceledException() })
        {
            using var client = Client(new Handler(_ => Task.FromException<HttpResponseMessage>(error)));
            Assert.Null(await client.RecoverQrPaymentAsync(Intent));
            Assert.Equal(new string('a', 43), Token.GetValue(client));
        }
        using var canceledClient = Client(new Handler(_ => throw new InvalidOperationException("Must not send")));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => canceledClient.RecoverQrPaymentAsync(Intent, cancellation.Token));
    }

    [Fact]
    public async Task Unauthorized_clears_only_captured_bearer()
    {
        LanPinnedClient? active = null;
        using var client = Client(new Handler(_ =>
        {
            Token.SetValue(active!, new string('b', 43));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        }));
        active = client;
        var events = 0;
        client.Unauthorized += () => events++;
        Assert.Null(await client.RecoverQrPaymentAsync(Intent));
        Assert.Equal(new string('b', 43), Token.GetValue(client));
        Assert.Equal(0, events);
        using var revoked = Client(new Handler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized))));
        revoked.Unauthorized += () => events++;
        Assert.Null(await revoked.RecoverQrPaymentAsync(Intent));
        Assert.Null(Token.GetValue(revoked));
        Assert.Equal(1, events);
    }

    [Fact]
    public async Task Invalid_intent_or_no_bearer_never_sends()
    {
        var handler = new Handler(_ => throw new InvalidOperationException("Must not send"));
        using var client = Client(handler);
        foreach (var intent in new[] { Intent with { CommandId = Guid.Empty }, Intent with { BillId = "" },
                     Intent with { BillId = new string('x', 129) }, Intent with { ExpectedBillRevision = 0 } })
            Assert.Null(await client.RecoverQrPaymentAsync(intent));
        Token.SetValue(client, null);
        Assert.Null(await client.RecoverQrPaymentAsync(Intent));
        Assert.Equal(0, handler.Calls);
    }

    private static readonly FieldInfo Token = typeof(LanPinnedClient).GetField("_token", BindingFlags.NonPublic | BindingFlags.Instance)!;
    private static LanPinnedClient Client(Handler handler)
    {
        var client = new LanPinnedClient(new Uri("https://127.0.0.1:443/"), new string('0', 64));
        var http = typeof(LanPinnedClient).GetField("_http", BindingFlags.NonPublic | BindingFlags.Instance)!;
        ((HttpClient)http.GetValue(client)!).Dispose();
        http.SetValue(client, new HttpClient(handler) { BaseAddress = client.Endpoint });
        Token.SetValue(client, new string('a', 43));
        return client;
    }

    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return send(request);
        }
    }
}
