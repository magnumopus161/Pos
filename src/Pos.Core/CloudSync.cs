using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pos.Core;

public sealed record CloudSyncSettings(
    bool Enabled = false,
    string Endpoint = "",
    string StoreId = "",
    string SecretReference = "",
    int IntervalSeconds = 30)
{
    private static readonly Regex Identifier = new("^[A-Za-z0-9][A-Za-z0-9._-]{2,63}$", RegexOptions.Compiled);
    public CloudSyncSettings Validate()
    {
        if (!Enabled) return this with { Endpoint = Endpoint.Trim(), StoreId = StoreId.Trim(), SecretReference = SecretReference.Trim() };
        if (!Uri.TryCreate(Endpoint.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && !(uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) ||
            !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            throw new InvalidOperationException("Địa chỉ cloud phải dùng HTTPS, không chứa credential/query; HTTP chỉ được phép cho loopback phát triển.");
        if (!Identifier.IsMatch(StoreId.Trim())) throw new InvalidOperationException("Mã cửa hàng phải dài 3–64 ký tự và chỉ gồm chữ, số, dấu chấm, gạch ngang hoặc gạch dưới.");
        if (!Identifier.IsMatch(SecretReference.Trim())) throw new InvalidOperationException("Tên biến môi trường secret không hợp lệ.");
        if (IntervalSeconds is < 15 or > 300) throw new InvalidOperationException("Chu kỳ đồng bộ phải từ 15 đến 300 giây.");
        return this with { Endpoint = uri.ToString().TrimEnd('/'), StoreId = StoreId.Trim(), SecretReference = SecretReference.Trim() };
    }
}

public sealed record CloudTopItem(string Name, int Quantity, decimal Revenue);
public sealed record CloudStockAlert(string IngredientName, decimal OnHand, decimal MinimumStock, string Unit);
public sealed record CloudDashboardSnapshot(
    DateOnly BusinessDate,
    decimal Revenue,
    int OrderCount,
    int OpenShiftCount,
    IReadOnlyList<CloudTopItem> TopItems,
    IReadOnlyList<CloudStockAlert> StockAlerts,
    DateTimeOffset CapturedAt,
    int SchemaVersion = 1)
{
    public void Validate()
    {
        if (SchemaVersion != 1 || Revenue < 0 || OrderCount < 0 || OpenShiftCount < 0 ||
            TopItems is null || StockAlerts is null || TopItems.Count > 10 || StockAlerts.Count > 100)
            throw new InvalidOperationException("Cloud snapshot không hợp lệ.");
        if (TopItems.Any(x => x is null || string.IsNullOrWhiteSpace(x.Name) || x.Quantity < 0 || x.Revenue < 0) ||
            StockAlerts.Any(x => x is null || string.IsNullOrWhiteSpace(x.IngredientName) || string.IsNullOrWhiteSpace(x.Unit)))
            throw new InvalidOperationException("Cloud snapshot chứa dữ liệu không hợp lệ.");
    }
}

public sealed record CloudSyncEnvelope(string StoreId, string EventId, long Sequence, DateTimeOffset OccurredAt,
    int SchemaVersion, CloudDashboardSnapshot Payload);
public sealed record CloudOutboxItem(CloudSyncEnvelope Envelope, int AttemptCount, DateTimeOffset? NextAttemptAt,
    DateTimeOffset? DeliveredAt, string LastErrorCode = "");
public sealed record CloudSyncStatus(bool Enabled, int PendingCount, DateTimeOffset? LastSuccessAt,
    DateTimeOffset? LastAttemptAt, DateTimeOffset? NextAttemptAt, string State, string Message)
{
    public static CloudSyncStatus Disabled => new(false, 0, null, null, null, "Disabled", "Đồng bộ cloud đang tắt.");
}

public interface ICloudSyncOutbox
{
    Task<CloudOutboxItem> EnqueueAsync(string storeId, CloudDashboardSnapshot snapshot, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CloudOutboxItem>> PendingAsync(DateTimeOffset now, int limit = 20, CancellationToken cancellationToken = default);
    Task MarkDeliveredAsync(string eventId, DateTimeOffset deliveredAt, CancellationToken cancellationToken = default);
    Task MarkFailedAsync(string eventId, string errorCode, DateTimeOffset attemptedAt, CancellationToken cancellationToken = default);
    Task<CloudSyncStatus> StatusAsync(bool enabled, DateTimeOffset now, CancellationToken cancellationToken = default);
}

public interface ICloudSyncTransport
{
    Task SendAsync(CloudSyncSettings settings, CloudSyncEnvelope envelope, CancellationToken cancellationToken = default);
}

public interface ICloudDashboardSnapshotSource
{
    Task<CloudDashboardSnapshot> CaptureAsync(CancellationToken cancellationToken = default);
}

public interface ICloudSecretResolver { string? Resolve(string reference); }

public sealed class EnvironmentCloudSecretResolver : ICloudSecretResolver
{
    public string? Resolve(string reference)
    {
        if (string.IsNullOrWhiteSpace(reference) || !Regex.IsMatch(reference, "^[A-Za-z0-9][A-Za-z0-9._-]{2,63}$")) return null;
        return Environment.GetEnvironmentVariable(reference);
    }
}

public static class CloudSyncSignature
{
    private const string RequestTarget = "POST\n/api/v1/snapshots";
    public static string Create(string secret, long timestamp, string nonce, ReadOnlySpan<byte> body)
    {
        var hash = Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant();
        var canonical = Encoding.UTF8.GetBytes($"{RequestTarget}\n{timestamp}\n{nonce}\n{hash}");
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), canonical)).ToLowerInvariant();
    }

    public static bool Verify(string secret, long timestamp, string nonce, ReadOnlySpan<byte> body, string signature) =>
        TryHex(signature, out var supplied) && CryptographicOperations.FixedTimeEquals(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{RequestTarget}\n{timestamp}\n{nonce}\n{Convert.ToHexString(SHA256.HashData(body)).ToLowerInvariant()}")), supplied);

    private static bool TryHex(string value, out byte[] bytes)
    {
        try { bytes = Convert.FromHexString(value); return bytes.Length == 32; }
        catch { bytes = []; return false; }
    }
}

public sealed class CloudSyncCoordinator(
    ISettingsStore settings,
    ICloudSyncOutbox outbox,
    ICloudDashboardSnapshotSource snapshots,
    ICloudSyncTransport transport,
    Func<DateTimeOffset>? now = null) : IAsyncDisposable, IDisposable
{
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.Now);
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
    private readonly SemaphoreSlim _runGate = new(1, 1);
    private bool _disposed;

    public void Start() => _loop ??= Task.Run(() => RunLoopAsync(_stop.Token));

    public async Task<CloudSyncStatus> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!await _runGate.WaitAsync(0, cancellationToken)) return await StatusAsync(cancellationToken);
        try
        {
            var configuration = (await settings.GetCloudSyncSettingsAsync()).Validate();
            if (!configuration.Enabled) return CloudSyncStatus.Disabled;
            Exception? captureFailure = null;
            try
            {
                var captured = await snapshots.CaptureAsync(cancellationToken);
                captured.Validate();
                await outbox.EnqueueAsync(configuration.StoreId, captured, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                captureFailure = exception;
            }
            foreach (var item in (await outbox.PendingAsync(_now(), cancellationToken: cancellationToken))
                .Where(x => string.Equals(x.Envelope.StoreId, configuration.StoreId, StringComparison.Ordinal)))
            {
                try
                {
                    await transport.SendAsync(configuration, item.Envelope, cancellationToken);
                    await outbox.MarkDeliveredAsync(item.Envelope.EventId, _now(), cancellationToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    await outbox.MarkFailedAsync(item.Envelope.EventId, ErrorCode(exception), _now(), cancellationToken);
                    break;
                }
            }
            var status = await outbox.StatusAsync(true, _now(), cancellationToken);
            return captureFailure is null ? status : status with { State = "Error", Message = SafeMessage(captureFailure) };
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return new CloudSyncStatus(true, 0, null, _now(), null, "Error", SafeMessage(exception));
        }
        finally { _runGate.Release(); }
    }

    public async Task<CloudSyncStatus> StatusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var enabled = (await settings.GetCloudSyncSettingsAsync()).Enabled;
            return enabled ? await outbox.StatusAsync(true, _now(), cancellationToken) : CloudSyncStatus.Disabled;
        }
        catch { return new CloudSyncStatus(false, 0, null, null, null, "Error", "Không đọc được trạng thái đồng bộ."); }
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await RunOnceAsync(cancellationToken);
            var seconds = 30;
            try { seconds = Math.Clamp((await settings.GetCloudSyncSettingsAsync()).IntervalSeconds, 15, 300); } catch { }
            try { await Task.Delay(TimeSpan.FromSeconds(seconds), cancellationToken); } catch (OperationCanceledException) { }
        }
    }

    private static string ErrorCode(Exception exception) => exception switch
    {
        UnauthorizedAccessException => "UNAUTHORIZED",
        TimeoutException or TaskCanceledException => "TIMEOUT",
        HttpRequestException => "UNAVAILABLE",
        _ => "SYNC_FAILED"
    };
    private static string SafeMessage(Exception exception) => ErrorCode(exception) switch
    {
        "UNAUTHORIZED" => "Cloud từ chối xác thực.", "TIMEOUT" => "Cloud phản hồi quá thời gian.",
        "UNAVAILABLE" => "Không kết nối được cloud.", _ => "Đồng bộ cloud chưa thành công."
    };

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        if (_loop is not null) try { await _loop; } catch (OperationCanceledException) { }
        _stop.Dispose();
        _runGate.Dispose();
    }

    /// <summary>
    /// A container resolved synchronously can only call <see cref="Dispose"/>. Stop the loop without blocking the
    /// UI thread on it: cancellation is observed by the loop itself.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        _stop.Dispose();
        _runGate.Dispose();
    }
}
