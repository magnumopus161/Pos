using System.Net;
using System.Text;
using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class CloudSyncTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "pos-cloud-sync-" + Guid.NewGuid().ToString("N") + ".db3");
    private static readonly DateTimeOffset At = new(2026, 9, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Disabled_sync_makes_no_snapshot_or_transport_call()
    {
        var source = new SnapshotSource();
        var transport = new Transport();
        await using var coordinator = new CloudSyncCoordinator(new Settings(new()), new SqliteCloudSyncStore(_path), source, transport, () => At);

        var status = await coordinator.RunOnceAsync();

        Assert.False(status.Enabled);
        Assert.Equal(0, source.Calls);
        Assert.Equal(0, transport.Calls);
        Assert.Empty(await new SqliteCloudSyncStore(_path).PendingAsync(At.AddHours(1)));
    }

    [Fact]
    public async Task Cloud_settings_are_disabled_by_default_and_persist_without_secret_value()
    {
        var first = new SqliteSettingsStore(_path);
        Assert.False((await first.GetCloudSyncSettingsAsync()).Enabled);
        await first.SetCloudSyncSettingsAsync(Enabled());

        var restored = await new SqliteSettingsStore(_path).GetCloudSyncSettingsAsync();

        Assert.Equal(Enabled().Validate(), restored);
        Assert.Equal("POS_CLOUD_SECRET", restored.SecretReference);
    }

    [Fact]
    public async Task Healthy_sync_delivers_snapshot_once_and_projection_ignores_duplicate_or_older_event()
    {
        var outbox = new SqliteCloudSyncStore(_path);
        var projection = new SqliteCloudProjectionStore(_path + ".cloud");
        var transport = new Transport(async envelope => await projection.ApplyAsync(envelope, At.AddSeconds(1)));
        await using var coordinator = new CloudSyncCoordinator(new Settings(Enabled()), outbox, new SnapshotSource(), transport, () => At);

        var status = await coordinator.RunOnceAsync();
        var delivered = Assert.Single(transport.Envelopes);
        var duplicate = await projection.ApplyAsync(delivered, At.AddSeconds(2));
        var older = delivered with { EventId = Guid.NewGuid().ToString("N"), Sequence = delivered.Sequence - 1, Payload = delivered.Payload with { Revenue = 1 } };
        var oldResult = await projection.ApplyAsync(older, At.AddSeconds(3));
        var current = await projection.FindAsync("store-001");

        Assert.Equal("Synced", status.State);
        Assert.Equal(0, status.PendingCount);
        Assert.True(duplicate.Duplicate);
        Assert.False(oldResult.Applied);
        Assert.Equal(125_000m, current!.Snapshot.Revenue);
        Assert.Equal(delivered.Sequence, current.Sequence);
    }

    [Fact]
    public async Task Unavailable_cloud_keeps_durable_event_and_retries_after_capped_backoff()
    {
        var outbox = new SqliteCloudSyncStore(_path);
        var transport = new Transport(_ => throw new HttpRequestException("secret-value-must-not-leak"));
        await using var coordinator = new CloudSyncCoordinator(new Settings(Enabled()), outbox, new SnapshotSource(), transport, () => At);

        var failed = await coordinator.RunOnceAsync();
        await coordinator.RunOnceAsync(); // A new snapshot supersedes the pending aggregate instead of growing the outage queue.
        var immediate = await new SqliteCloudSyncStore(_path).PendingAsync(At);
        var afterDelay = await new SqliteCloudSyncStore(_path).PendingAsync(At.AddSeconds(6));

        Assert.Equal("Retrying", failed.State);
        Assert.Equal(1, failed.PendingCount);
        Assert.Empty(immediate);
        var pending = Assert.Single(afterDelay);
        Assert.Equal("UNAVAILABLE", pending.LastErrorCode);
        Assert.DoesNotContain("secret-value", failed.Message);
    }

    [Fact]
    public async Task Transport_timeout_is_retryable_but_caller_cancellation_propagates()
    {
        var outbox = new SqliteCloudSyncStore(_path);
        await using var timedOut = new CloudSyncCoordinator(new Settings(Enabled()), outbox, new SnapshotSource(),
            new Transport(_ => throw new TaskCanceledException("transport timeout")), () => At);

        var status = await timedOut.RunOnceAsync();
        Assert.Equal("Retrying", status.State);
        Assert.Equal("TIMEOUT", Assert.Single(await outbox.PendingAsync(At.AddSeconds(6))).LastErrorCode);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => timedOut.RunOnceAsync(cancelled.Token));
    }

    [Fact]
    public async Task Store_identity_change_discards_obsolete_pending_snapshot()
    {
        var outbox = new SqliteCloudSyncStore(_path);
        await outbox.EnqueueAsync("store-old", Snapshot());
        var current = await outbox.EnqueueAsync("store-new", Snapshot() with { CapturedAt = At.AddSeconds(1) });

        var pending = Assert.Single(await outbox.PendingAsync(At.AddSeconds(1)));
        Assert.Equal("store-new", pending.Envelope.StoreId);
        Assert.Equal(current.Envelope.EventId, pending.Envelope.EventId);
    }

    [Fact]
    public async Task Existing_pending_snapshot_is_delivered_when_new_capture_fails()
    {
        var outbox = new SqliteCloudSyncStore(_path);
        await outbox.EnqueueAsync("store-001", Snapshot());
        var transport = new Transport();
        await using var coordinator = new CloudSyncCoordinator(new Settings(Enabled()), outbox, new ThrowingSnapshotSource(), transport, () => At);

        var status = await coordinator.RunOnceAsync();

        Assert.Equal("Error", status.State);
        Assert.Equal(0, status.PendingCount);
        Assert.NotNull(status.LastSuccessAt);
        Assert.Single(transport.Envelopes);
    }

    [Fact]
    public void Snapshot_validation_rejects_null_collections_and_entries()
    {
        Assert.Throws<InvalidOperationException>(() => (Snapshot() with { TopItems = null! }).Validate());
        Assert.Throws<InvalidOperationException>(() => (Snapshot() with { StockAlerts = [null!] }).Validate());
    }

    [Fact]
    public async Task Snapshot_source_aggregates_paid_sales_open_shifts_top_items_and_low_stock_without_PII()
    {
        var inventory = new InMemoryInventoryStore();
        await inventory.SaveIngredientAsync(new("milk", "Sữa", "lít", "Sữa", 5));
        await inventory.AddMovementAsync(new("", "milk", InventoryMovementType.Receive, 2, 20_000, "seed", null, null, "admin", null, "seed-milk", At));
        var order = new Order("ORD-1", At, [new("Cloud latte", 50_000, 2, ProductId: "latte")], 100_000, .08m, 8_000, 108_000,
            PaymentMethod.Cash, 108_000, 0, CashierId: "cashier-private", CashierName: "Private Name", WorkSessionId: "shift-1");
        var session = new WorkSessionReport("shift-1", "cashier-private", "Private Name", UserRole.Administrator,
            DateOnly.FromDateTime(At.LocalDateTime), WorkShift.Morning, 0, At);
        var source = new LocalCloudDashboardSnapshotSource(new Orders(order), new Sessions(session), inventory,
            new Settings(new(), new(true, false, false, true)), null, () => At);

        var snapshot = await source.CaptureAsync();
        var json = JsonSerializer.Serialize(snapshot);

        Assert.Equal(108_000, snapshot.Revenue);
        Assert.Equal(1, snapshot.OrderCount);
        Assert.Equal(1, snapshot.OpenShiftCount);
        Assert.Equal(2, Assert.Single(snapshot.TopItems).Quantity);
        Assert.Equal("Sữa", Assert.Single(snapshot.StockAlerts).IngredientName);
        Assert.DoesNotContain("Private Name", json);
        Assert.DoesNotContain("cashier-private", json);
    }

    [Fact]
    public async Task Configuration_secret_signature_and_replay_rules_fail_closed()
    {
        Assert.Throws<InvalidOperationException>(() => (Enabled() with { Endpoint = "http://remote.example" }).Validate());
        Assert.Throws<InvalidOperationException>(() => (Enabled() with { SecretReference = "bad ref" }).Validate());
        var body = Encoding.UTF8.GetBytes("payload");
        var signature = CloudSyncSignature.Create("secret", At.ToUnixTimeSeconds(), "nonce", body);
        Assert.True(CloudSyncSignature.Verify("secret", At.ToUnixTimeSeconds(), "nonce", body, signature));
        Assert.False(CloudSyncSignature.Verify("other", At.ToUnixTimeSeconds(), "nonce", body, signature));
        var store = new SqliteCloudProjectionStore(_path + ".replay");
        Assert.True(await store.TryUseNonceAsync("store-001", "same", At.AddMinutes(5)));
        Assert.False(await store.TryUseNonceAsync("store-001", "same", At.AddMinutes(5)));
    }

    [Fact]
    public async Task Http_transport_signs_exact_body_and_missing_secret_is_rejected()
    {
        byte[]? sent = null;
        HttpRequestMessage? captured = null;
        var handler = new Handler(async request =>
        {
            captured = request;
            sent = await request.Content!.ReadAsByteArrayAsync();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var envelope = new CloudSyncEnvelope("store-001", Guid.NewGuid().ToString("N"), 1, At, 1, Snapshot());
        var client = new CloudSyncHttpClient(new HttpClient(handler), new Secrets("sync-secret"), () => At);
        await client.SendAsync(Enabled(), envelope);

        Assert.Equal("store-001", captured!.Headers.GetValues("X-Pos-Store").Single());
        var nonce = captured.Headers.GetValues("X-Pos-Nonce").Single();
        var signature = captured.Headers.GetValues("X-Pos-Signature").Single();
        Assert.True(CloudSyncSignature.Verify("sync-secret", At.ToUnixTimeSeconds(), nonce, sent!, signature));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            new CloudSyncHttpClient(new HttpClient(handler), new Secrets(null), () => At).SendAsync(Enabled(), envelope));
    }

    [Fact]
    public void Snapshot_contract_is_privacy_allowlisted_and_rejects_unknown_fields()
    {
        var envelope = new CloudSyncEnvelope("store-001", Guid.NewGuid().ToString("N"), 1, At, 1, Snapshot());
        var json = JsonSerializer.Serialize(envelope, CloudSyncJson.Options);
        Assert.DoesNotContain("customer", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("phone", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("note", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secret", json, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<CloudSyncEnvelope>(json[..^1] + ",\"customerPhone\":\"0900\"}", CloudSyncJson.Options));
    }

    private static CloudSyncSettings Enabled() => new(true, "https://cloud.example", "store-001", "POS_CLOUD_SECRET", 30);
    private static CloudDashboardSnapshot Snapshot() => new(new(2026, 9, 8), 125_000m, 2, 1,
        [new("Cà phê sữa", 3, 90_000m)], [new("Sữa", 2, 5, "lít")], At);

    public void Dispose()
    {
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(_path)!, Path.GetFileName(_path) + "*"))
            try { File.Delete(file); } catch { }
    }

    private sealed class Settings(CloudSyncSettings cloud, FeatureToggleSettings? features = null) : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(Vat.DefaultRate);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<CloudSyncSettings> GetCloudSyncSettingsAsync() => Task.FromResult(cloud);
        public Task SetCloudSyncSettingsAsync(CloudSyncSettings settings) => Task.CompletedTask;
        public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() => Task.FromResult(features ?? new());
    }
    private sealed class Orders(params Order[] values) : IOrderStore
    {
        public Task<string> NextCodeAsync() => Task.FromResult("ORD-2");
        public Task SaveAsync(Order order) => Task.CompletedTask;
        public Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date) => Task.FromResult<IReadOnlyList<Order>>(values);
        public Task<int> CountByDateAsync(DateOnly date) => Task.FromResult(values.Length);
    }
    private sealed class Sessions(params WorkSessionReport[] values) : IWorkSessionReportStore
    {
        public Task<IReadOnlyList<WorkSessionReport>> ByBusinessDateAsync(DateOnly businessDate) => Task.FromResult<IReadOnlyList<WorkSessionReport>>(values);
    }
    private sealed class SnapshotSource : ICloudDashboardSnapshotSource
    {
        public int Calls { get; private set; }
        public Task<CloudDashboardSnapshot> CaptureAsync(CancellationToken cancellationToken = default) { Calls++; return Task.FromResult(Snapshot()); }
    }
    private sealed class ThrowingSnapshotSource : ICloudDashboardSnapshotSource
    {
        public Task<CloudDashboardSnapshot> CaptureAsync(CancellationToken cancellationToken = default) => throw new InvalidOperationException("local capture failed");
    }
    private sealed class Transport(Func<CloudSyncEnvelope, Task>? send = null) : ICloudSyncTransport
    {
        public int Calls { get; private set; }
        public List<CloudSyncEnvelope> Envelopes { get; } = [];
        public async Task SendAsync(CloudSyncSettings settings, CloudSyncEnvelope envelope, CancellationToken cancellationToken = default)
        {
            Calls++; Envelopes.Add(envelope); if (send is not null) await send(envelope);
        }
    }
    private sealed class Secrets(string? value) : ICloudSecretResolver { public string? Resolve(string reference) => value; }
    private sealed class Handler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handle) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => handle(request);
    }
}
