using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Pos.Core;

namespace Pos.Data;

public sealed class CloudSyncHttpClient(HttpClient http, ICloudSecretResolver secrets, Func<DateTimeOffset>? now = null) : ICloudSyncTransport
{
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.UtcNow);

    public async Task SendAsync(CloudSyncSettings settings, CloudSyncEnvelope envelope, CancellationToken cancellationToken = default)
    {
        settings = settings.Validate();
        var secret = secrets.Resolve(settings.SecretReference);
        if (string.IsNullOrWhiteSpace(secret)) throw new UnauthorizedAccessException("Cloud secret chưa được cấu hình.");
        var body = JsonSerializer.SerializeToUtf8Bytes(envelope, CloudSyncJson.Options);
        var timestamp = _now().ToUnixTimeSeconds();
        var nonce = Guid.NewGuid().ToString("N");
        using var request = new HttpRequestMessage(HttpMethod.Post, settings.Endpoint + "/api/v1/snapshots") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.Add("X-Pos-Store", settings.StoreId);
        request.Headers.Add("X-Pos-Timestamp", timestamp.ToString());
        request.Headers.Add("X-Pos-Nonce", nonce);
        request.Headers.Add("X-Pos-Signature", CloudSyncSignature.Create(secret, timestamp, nonce, body));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        HttpResponseMessage response;
        try { response = await http.SendAsync(request, timeout.Token); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { throw new TimeoutException("Cloud timeout."); }
        using (response)
        {
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) throw new UnauthorizedAccessException("Cloud authentication rejected.");
            if (!response.IsSuccessStatusCode) throw new HttpRequestException("Cloud unavailable.", null, response.StatusCode);
        }
    }
}

public static class CloudSyncJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false
    };
}

public sealed class LocalCloudDashboardSnapshotSource(
    IOrderStore orders,
    IWorkSessionReportStore sessions,
    IInventoryStore inventory,
    ISettingsStore settings,
    IFinancialCorrectionStore? corrections = null,
    Func<DateTimeOffset>? now = null) : ICloudDashboardSnapshotSource
{
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.Now);

    public async Task<CloudDashboardSnapshot> CaptureAsync(CancellationToken cancellationToken = default)
    {
        var capturedAt = _now();
        var day = DateOnly.FromDateTime(capturedAt.LocalDateTime);
        var dayOrders = await orders.ByDateAsync(day);
        var workSessions = await sessions.ByBusinessDateAsync(day);
        var adjustmentRows = corrections is null ? [] : await corrections.SearchAsync(day, day, cancellationToken);
        var report = DailyRevenueReportBuilder.Build(new DailyRevenueFilter(day), dayOrders, workSessions, capturedAt, adjustmentRows);
        var featureSettings = await settings.GetFeatureToggleSettingsAsync();
        var alerts = new List<CloudStockAlert>();
        if (featureSettings.InventoryEnabled && featureSettings.StockAlertsEnabled)
            alerts.AddRange((await inventory.StockAsync(cancellationToken)).Where(x => x.IsLowStock)
                .OrderBy(x => x.Ingredient.Name).Take(100)
                .Select(x => new CloudStockAlert(x.Ingredient.Name, x.OnHand, x.Ingredient.MinimumStock, x.Ingredient.Unit)));
        return new(day, report.NetRevenue, report.OrderCount, workSessions.Count(x => x.Status == WorkSessionStatus.Open),
            [.. report.Products.Take(10).Select(x => new CloudTopItem(x.Name, x.Quantity, x.Revenue))], alerts, capturedAt);
    }
}
