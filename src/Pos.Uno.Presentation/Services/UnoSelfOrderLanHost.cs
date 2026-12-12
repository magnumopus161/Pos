using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Uno.Services;

public sealed record WaiterPairRequest(string? Code, string? Username, string? Password, string? DeviceName);

/// <summary>
/// Cross-platform lightweight HTTP LAN host built on <see cref="HttpListener"/> so Pos.Uno
/// serves guest QR self-ordering (<c>/order/{token}</c>) and LAN waiter tools (<c>/waiter</c>)
/// without requiring ASP.NET Core / Razor runtime dependencies inside the Uno client app.
/// </summary>
public sealed class UnoSelfOrderLanHost(
    SelfOrderService service,
    WaiterOrderingService waiter,
    SqliteSettingsStore settingsStore) : ISelfOrderLanHost, IAsyncDisposable, IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private const int MaxBodyBytes = 64 * 1024;

    private readonly SemaphoreSlim _startGate = new(1, 1);
    private bool _disposed;
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _requests = new(StringComparer.Ordinal);
    private HttpListener? _listener;
    private CancellationTokenSource? _stop;
    private Task? _acceptLoop;
    private SelfOrderLanSettings _settings = new();
    private FeatureToggleSettings _features = new();

    public bool Enabled
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("POS_SELF_ORDER_ENABLED");
            return env is null ? _features.SelfOrderEnabled : string.Equals(env, "1", StringComparison.Ordinal);
        }
    }

    public bool WaiterEnabled
    {
        get
        {
            var env = Environment.GetEnvironmentVariable("POS_WAITER_ENABLED");
            return env is null || string.Equals(env, "1", StringComparison.Ordinal);
        }
    }

    public bool IsRunning => _listener is { IsListening: true };
    public string? StartError { get; private set; }
    public int Port => EffectiveSettings().Port;

    public string PublicBaseUrl
    {
        get
        {
            var settings = EffectiveSettings();
            return string.IsNullOrWhiteSpace(settings.PublicUrl)
                ? $"http://{LanAddress()}:{settings.Port}/"
                : settings.PublicUrl.Trim().TrimEnd('/') + "/";
        }
    }

    public string WaiterBaseUrl => new Uri(new Uri(PublicBaseUrl), "waiter").ToString();
    public string WaiterPairUrl(string code) => new Uri(new Uri(PublicBaseUrl), $"waiter?pair={Uri.EscapeDataString(code)}").ToString();

    public Task<SelfOrderLanHostStatus> StatusAsync(CancellationToken cancellationToken = default)
    {
        string publicBaseUrl, waiterBaseUrl;
        try
        {
            publicBaseUrl = PublicBaseUrl;
            waiterBaseUrl = WaiterBaseUrl;
        }
        catch (Exception error) when (error is UriFormatException or InvalidOperationException)
        {
            publicBaseUrl = waiterBaseUrl = string.Empty;
        }
        return Task.FromResult(new SelfOrderLanHostStatus(Enabled, WaiterEnabled, IsRunning, StartError, publicBaseUrl, waiterBaseUrl));
    }

    public async Task ReloadSettingsAsync(CancellationToken cancellationToken = default)
    {
        _settings = (await settingsStore.GetSelfOrderLanSettingsAsync().ConfigureAwait(false)).Validate();
        _features = (await settingsStore.GetFeatureToggleSettingsAsync().ConfigureAwait(false)).Validate();
        if (!IsRunning)
            await StartAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        _settings = (await settingsStore.GetSelfOrderLanSettingsAsync().ConfigureAwait(false)).Validate();
        _features = (await settingsStore.GetFeatureToggleSettingsAsync().ConfigureAwait(false)).Validate();
        if ((!Enabled && !WaiterEnabled) || IsRunning)
            return;

        await _startGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (IsRunning)
                return;

            _settings = (await settingsStore.GetSelfOrderLanSettingsAsync().ConfigureAwait(false)).Validate();
            _features = (await settingsStore.GetFeatureToggleSettingsAsync().ConfigureAwait(false)).Validate();

            if (!HttpListener.IsSupported)
            {
                StartError = "HttpListener không được hỗ trợ trên thiết bị này.";
                return;
            }

            var port = Port;
            HttpListener? bound = null;

            // Try wildcard prefix first for LAN visibility; fall back to localhost/loopback on non-elevated Windows ACLs.
            foreach (var prefixes in new[]
            {
                new[] { $"http://+:{port}/" },
                new[] { $"http://localhost:{port}/", $"http://127.0.0.1:{port}/" }
            })
            {
                var candidate = new HttpListener();
                foreach (var p in prefixes)
                    candidate.Prefixes.Add(p);
                try
                {
                    candidate.Start();
                    bound = candidate;
                    break;
                }
                catch (HttpListenerException)
                {
                    candidate.Close();
                }
                catch (SocketException)
                {
                    candidate.Close();
                }
            }

            if (bound is null)
            {
                StartError = "Không thể mở LAN host. Kiểm tra port, quyền netsh URLACL và firewall rồi khởi động lại ứng dụng.";
                return;
            }

            _listener = bound;
            _stop = new CancellationTokenSource();
            _acceptLoop = Task.Run(() => AcceptLoopAsync(_listener, _stop.Token));
            StartError = null;
        }
        catch (Exception ex)
        {
            StartError = string.IsNullOrWhiteSpace(ex.Message)
                ? "Không thể mở LAN host. Kiểm tra port và firewall rồi khởi động lại ứng dụng."
                : ex.Message;
        }
        finally
        {
            _startGate.Release();
        }
    }

    private async Task AcceptLoopAsync(HttpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext ctx;
            try
            {
                ctx = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch (HttpListenerException)
            {
                break;
            }

            _ = Task.Run(() => HandleRequestSafeAsync(ctx, ct), ct);
        }
    }

    private async Task HandleRequestSafeAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        try
        {
            ApplySecurityHeaders(ctx.Response);
            await RouteRequestAsync(ctx, ct).ConfigureAwait(false);
        }
        catch (Exception)
        {
            try
            {
                await WriteJsonAsync(ctx.Response, HttpStatusCode.InternalServerError, new { error = "Lỗi xử lý yêu cầu nội bộ." }, ct).ConfigureAwait(false);
            }
            catch
            {
                // Ignore broken client socket
            }
        }
        finally
        {
            try { ctx.Response.Close(); } catch { }
        }
    }

    private async Task RouteRequestAsync(HttpListenerContext ctx, CancellationToken ct)
    {
        var req = ctx.Request;
        var res = ctx.Response;
        var path = req.Url?.AbsolutePath ?? "/";
        var method = req.HttpMethod.ToUpperInvariant();

        if (method == "GET" && string.Equals(path, "/health", StringComparison.OrdinalIgnoreCase))
        {
            await WriteJsonAsync(res, HttpStatusCode.OK, new { status = "ok" }, ct).ConfigureAwait(false);
            return;
        }

        var isWaiter = path.StartsWith("/waiter", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api/waiter", StringComparison.OrdinalIgnoreCase);
        if (isWaiter && !WaiterEnabled)
        {
            await WriteJsonAsync(res, HttpStatusCode.ServiceUnavailable, new { error = "Thiết bị phục vụ không khả dụng." }, ct).ConfigureAwait(false);
            return;
        }

        var isSelfOrder = path.StartsWith("/order", StringComparison.OrdinalIgnoreCase)
            || path.StartsWith("/api/self-order", StringComparison.OrdinalIgnoreCase);
        if (isSelfOrder && !Enabled)
        {
            if (path.StartsWith("/order", StringComparison.OrdinalIgnoreCase))
            {
                await WriteHtmlAsync(res, HttpStatusCode.ServiceUnavailable,
                    "<!doctype html><html lang=\"vi\"><meta charset=\"utf-8\"><title>Không thể gọi món</title><p role=\"alert\">QR tự gọi món đang tắt.</p></html>", ct).ConfigureAwait(false);
            }
            else
            {
                await WriteJsonAsync(res, HttpStatusCode.ServiceUnavailable, new { error = "QR tự gọi món đang tắt." }, ct).ConfigureAwait(false);
            }
            return;
        }

        // Waiter routes
        if (method == "GET" && string.Equals(path, "/waiter", StringComparison.OrdinalIgnoreCase))
        {
            await WriteHtmlAsync(res, HttpStatusCode.OK, BuildWaiterHtmlShell(), ct).ConfigureAwait(false);
            return;
        }

        if (method == "POST" && string.Equals(path, "/api/waiter/pair", StringComparison.OrdinalIgnoreCase))
        {
            var body = await ReadJsonBodyAsync<WaiterPairRequest>(req, res, ct).ConfigureAwait(false);
            if (body is null) return;
            var key = $"waiter-pair:{req.RemoteEndPoint.Address}:{body.Username?.Trim().ToUpperInvariant()}";
            if (!Permit(key, DateTimeOffset.UtcNow))
            {
                await WriteJsonAsync(res, HttpStatusCode.TooManyRequests, new { error = "Thông tin đăng nhập hoặc mã ghép nối không hợp lệ." }, ct).ConfigureAwait(false);
                return;
            }
            try
            {
                var issued = await waiter.PairAsync(body.Code ?? string.Empty, body.Username ?? string.Empty,
                    body.Password ?? string.Empty, body.DeviceName ?? string.Empty, ct).ConfigureAwait(false);
                await WriteJsonAsync(res, HttpStatusCode.OK, new
                {
                    issued.Token,
                    device = new { issued.Device.Id, issued.Device.Name, issued.Device.UserDisplayName, issued.Device.PairedAt }
                }, ct).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException ex)
            {
                await WriteJsonAsync(res, HttpStatusCode.Unauthorized, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            return;
        }

        if (method == "POST" && string.Equals(path, "/api/waiter/pair-qr", StringComparison.OrdinalIgnoreCase))
        {
            var body = await ReadJsonBodyAsync<WaiterPairRequest>(req, res, ct).ConfigureAwait(false);
            if (body is null) return;
            var key = $"waiter-pair-qr:{req.RemoteEndPoint.Address}";
            if (!Permit(key, DateTimeOffset.UtcNow))
            {
                await WriteJsonAsync(res, HttpStatusCode.TooManyRequests, new { error = "QR ghép nối không hợp lệ hoặc đã được dùng." }, ct).ConfigureAwait(false);
                return;
            }
            try
            {
                var issued = await waiter.PairWithQrAsync(body.Code ?? string.Empty, body.DeviceName ?? string.Empty, ct).ConfigureAwait(false);
                await WriteJsonAsync(res, HttpStatusCode.OK, new
                {
                    issued.Token,
                    device = new { issued.Device.Id, issued.Device.Name, issued.Device.UserDisplayName, issued.Device.PairedAt }
                }, ct).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException ex)
            {
                await WriteJsonAsync(res, HttpStatusCode.Unauthorized, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            return;
        }

        if (method == "GET" && string.Equals(path, "/api/waiter/overview", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var tableId = req.QueryString["tableId"];
                var overview = await waiter.OverviewAsync(Bearer(req), tableId, ct).ConfigureAwait(false);
                await WriteJsonAsync(res, HttpStatusCode.OK, overview, ct).ConfigureAwait(false);
            }
            catch (WaiterForbiddenException ex)
            {
                await WriteJsonAsync(res, HttpStatusCode.Forbidden, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException ex)
            {
                await WriteJsonAsync(res, HttpStatusCode.Unauthorized, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            return;
        }

        if (method == "PUT" && string.Equals(path, "/api/waiter/bill", StringComparison.OrdinalIgnoreCase))
        {
            var submission = await ReadJsonBodyAsync<WaiterBillSubmission>(req, res, ct).ConfigureAwait(false);
            if (submission is null) return;
            try
            {
                var saved = await waiter.SaveBillAsync(Bearer(req), submission, ct).ConfigureAwait(false);
                await WriteJsonAsync(res, HttpStatusCode.OK, saved, ct).ConfigureAwait(false);
            }
            catch (WaiterForbiddenException ex)
            {
                await WriteJsonAsync(res, HttpStatusCode.Forbidden, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException ex)
            {
                await WriteJsonAsync(res, HttpStatusCode.Unauthorized, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("thay đổi", StringComparison.Ordinal))
            {
                await WriteJsonAsync(res, HttpStatusCode.Conflict, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                await WriteJsonAsync(res, HttpStatusCode.BadRequest, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            return;
        }

        // Guest self-order routes
        if (method == "GET" && path.StartsWith("/order/", StringComparison.OrdinalIgnoreCase))
        {
            var token = Uri.UnescapeDataString(path["/order/".Length..].Trim('/'));
            try
            {
                var shopName = await ResolveShopNameAsync().ConfigureAwait(false);
                var menu = await service.MenuAsync(token, shopName, ct).ConfigureAwait(false);
                await WriteHtmlAsync(res, HttpStatusCode.OK, BuildGuestOrderHtmlShell(token, menu), ct).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                await WriteHtmlAsync(res, HttpStatusCode.BadRequest,
                    $"<!doctype html><html lang=\"vi\"><meta charset=\"utf-8\"><title>Không thể gọi món</title><p role=\"alert\">{HtmlEncoder.Default.Encode(ex.Message)}</p></html>", ct).ConfigureAwait(false);
            }
            return;
        }

        if (method == "GET" && TryMatchSelfOrderTokenPath(path, "/menu", out var menuToken))
        {
            try
            {
                var shopName = await ResolveShopNameAsync().ConfigureAwait(false);
                var menu = await service.MenuAsync(menuToken, shopName, ct).ConfigureAwait(false);
                await WriteJsonAsync(res, HttpStatusCode.OK, menu, ct).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                await WriteJsonAsync(res, HttpStatusCode.BadRequest, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            return;
        }

        if (method == "POST"
            && (TryMatchSelfOrderTokenPath(path, "/submit", out var submitToken)
                || TryMatchSelfOrderTokenPath(path, "/requests", out submitToken)))
        {
            var submission = await ReadJsonBodyAsync<SelfOrderSubmission>(req, res, ct).ConfigureAwait(false);
            if (submission is null) return;
            var key = $"{req.RemoteEndPoint.Address}:{SelfOrderService.HashToken(submitToken)}";
            if (!Permit(key, DateTimeOffset.UtcNow))
            {
                await WriteJsonAsync(res, HttpStatusCode.TooManyRequests, new { error = "Bạn gửi quá nhanh. Vui lòng chờ một phút." }, ct).ConfigureAwait(false);
                return;
            }
            try
            {
                var created = await service.SubmitAsync(submitToken, submission, ct).ConfigureAwait(false);
                await WriteJsonAsync(res, HttpStatusCode.OK, new { created.Id, created.OrderCode, status = created.Status.ToString(), created.Total }, ct).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex)
            {
                await WriteJsonAsync(res, HttpStatusCode.BadRequest, new { error = ex.Message }, ct).ConfigureAwait(false);
            }
            return;
        }

        if (method == "GET" && path.StartsWith("/api/self-order/requests/", StringComparison.OrdinalIgnoreCase))
        {
            var id = Uri.UnescapeDataString(path["/api/self-order/requests/".Length..].Trim('/'));
            var request = await service.FindRequestAsync(id, ct).ConfigureAwait(false);
            if (request is null)
                await WriteJsonAsync(res, HttpStatusCode.NotFound, new { error = "Không tìm thấy yêu cầu." }, ct).ConfigureAwait(false);
            else
                await WriteJsonAsync(res, HttpStatusCode.OK, new { request.Id, status = request.Status.ToString(), request.OrderCode }, ct).ConfigureAwait(false);
            return;
        }

        await WriteJsonAsync(res, HttpStatusCode.NotFound, new { error = "Không tìm thấy đường dẫn." }, ct).ConfigureAwait(false);
    }

    private async Task<string> ResolveShopNameAsync()
    {
        try
        {
            var id = await settingsStore.GetLocalStoreIdentityAsync().ConfigureAwait(false);
            return !string.IsNullOrWhiteSpace(id.StoreName) ? id.StoreName : SellerSnapshot.Default.DisplayName;
        }
        catch
        {
            return SellerSnapshot.Default.DisplayName;
        }
    }

    private static bool TryMatchSelfOrderTokenPath(string path, string suffix, out string token)
    {
        token = string.Empty;
        const string prefix = "/api/self-order/";
        if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || !path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
            return false;
        var inner = path[prefix.Length..^suffix.Length].Trim('/');
        if (string.IsNullOrWhiteSpace(inner) || inner.Contains('/'))
            return false;
        token = Uri.UnescapeDataString(inner);
        return true;
    }

    private bool Permit(string key, DateTimeOffset now)
    {
        var queue = _requests.GetOrAdd(key, _ => new Queue<DateTimeOffset>());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() > TimeSpan.FromMinutes(1))
                queue.Dequeue();
            if (queue.Count >= 10)
                return false;
            queue.Enqueue(now);
            return true;
        }
    }

    private static string Bearer(HttpListenerRequest request)
    {
        var value = request.Headers["Authorization"] ?? string.Empty;
        return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? value[7..].Trim() : string.Empty;
    }

    private static async Task<T?> ReadJsonBodyAsync<T>(HttpListenerRequest req, HttpListenerResponse res, CancellationToken ct)
    {
        if (req.ContentLength64 > MaxBodyBytes)
        {
            await WriteJsonAsync(res, HttpStatusCode.RequestEntityTooLarge, new { error = "Dữ liệu vượt quá giới hạn 64 KB." }, ct).ConfigureAwait(false);
            return default;
        }
        using var ms = new MemoryStream();
        var buffer = new byte[4096];
        int read;
        while ((read = await req.InputStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (ms.Length + read > MaxBodyBytes)
            {
                await WriteJsonAsync(res, HttpStatusCode.RequestEntityTooLarge, new { error = "Dữ liệu vượt quá giới hạn 64 KB." }, ct).ConfigureAwait(false);
                return default;
            }
            ms.Write(buffer, 0, read);
        }
        try
        {
            var item = JsonSerializer.Deserialize<T>(ms.ToArray(), Json);
            if (item is null)
                await WriteJsonAsync(res, HttpStatusCode.BadRequest, new { error = "Thiếu dữ liệu JSON hợp lệ." }, ct).ConfigureAwait(false);
            return item;
        }
        catch (JsonException)
        {
            await WriteJsonAsync(res, HttpStatusCode.BadRequest, new { error = "JSON không hợp lệ." }, ct).ConfigureAwait(false);
            return default;
        }
    }

    private static void ApplySecurityHeaders(HttpListenerResponse res)
    {
        res.Headers["Cache-Control"] = "no-store";
        res.Headers["X-Content-Type-Options"] = "nosniff";
        res.Headers["Referrer-Policy"] = "no-referrer";
        res.Headers["X-Frame-Options"] = "DENY";
    }

    private static async Task WriteJsonAsync<T>(HttpListenerResponse res, HttpStatusCode code, T payload, CancellationToken ct)
    {
        res.StatusCode = (int)code;
        res.ContentType = "application/json; charset=utf-8";
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Json);
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
    }

    private static async Task WriteHtmlAsync(HttpListenerResponse res, HttpStatusCode code, string html, CancellationToken ct)
    {
        res.StatusCode = (int)code;
        res.ContentType = "text/html; charset=utf-8";
        var bytes = Encoding.UTF8.GetBytes(html);
        res.ContentLength64 = bytes.Length;
        await res.OutputStream.WriteAsync(bytes, ct).ConfigureAwait(false);
    }

    private SelfOrderLanSettings EffectiveSettings()
    {
        var settings = _settings;
        var envPort = int.TryParse(Environment.GetEnvironmentVariable("POS_SELF_ORDER_PORT"), out var port) && port is >= 1024 and <= 65535
            ? port
            : settings.Port;
        var envUrl = Environment.GetEnvironmentVariable("POS_SELF_ORDER_PUBLIC_URL");
        if (!string.IsNullOrWhiteSpace(envUrl) || Environment.GetEnvironmentVariable("POS_SELF_ORDER_PORT") is not null)
        {
            settings = settings with
            {
                Port = envPort,
                PublicUrl = string.IsNullOrWhiteSpace(envUrl) ? settings.PublicUrl : envUrl.Trim().TrimEnd('/')
            };
        }
        return settings.Validate();
    }

    private static string LanAddress()
    {
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up
                    || nic.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
                    continue;
                foreach (var uni in nic.GetIPProperties().UnicastAddresses)
                {
                    if (uni.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(uni.Address))
                        return uni.Address.ToString();
                }
            }
            return Dns.GetHostEntry(Dns.GetHostName()).AddressList
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))?.ToString()
                ?? "127.0.0.1";
        }
        catch
        {
            return "127.0.0.1";
        }
    }

    private static string BuildGuestOrderHtmlShell(string token, SelfOrderMenu menu)
    {
        var menuJson = JsonSerializer.Serialize(menu, Json);
        var encodedShop = HtmlEncoder.Default.Encode(menu.ShopName);
        var encodedToken = JsonSerializer.Serialize(token);
        return $$"""
<!doctype html>
<html lang="vi">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1,maximum-scale=1">
<title>{{encodedShop}} · Tự gọi món</title>
<style>
:root{--bg:#f7f6f3;--card:#fff;--muted:#f3f1ed;--track:#eae7e1;--border:#e5e2dc;--ink:#1c1917;--ink-soft:#68635e;--primary:#9e4716;--primary-hover:#843a10;--accent:#faf0e8;--ok:#15803d;--ok-bg:#ecfdf5;--err:#b91c1c;--err-bg:#fef2f2;--radius:12px}
*{box-sizing:border-box}
body{font-family:system-ui,-apple-system,"Segoe UI",Roboto,sans-serif;margin:0;background:var(--bg);color:var(--ink);padding-bottom:96px;-webkit-font-smoothing:antialiased}
.wrap{max-width:740px;margin:0 auto;padding:12px 14px}
.topbar{position:sticky;top:0;z-index:20;background:var(--card);border-bottom:1px solid var(--border);padding:12px 14px}
.topbar-inner{max-width:740px;margin:0 auto;display:flex;justify-content:space-between;align-items:center;gap:10px}
.brand h1{font-size:17px;margin:0;line-height:1.25;font-weight:700}
.badge{display:inline-block;background:var(--accent);color:var(--primary);border:1px solid #f4d5bf;border-radius:6px;padding:2px 8px;font-size:11px;font-weight:600;margin-top:3px}
.table-select{min-width:140px;max-width:52%;height:38px;padding:0 10px;border:1px solid var(--border);border-radius:8px;background:var(--card);color:var(--ink);font-size:13px;font-weight:600}
.controls{display:flex;flex-direction:column;gap:8px;margin:10px 0 12px}
.search{width:100%;height:38px;padding:0 12px;border:1px solid var(--border);border-radius:8px;background:var(--card);color:var(--ink);font-size:13px}
.search:focus,.table-select:focus,.note-input:focus{outline:2px solid #df8b57;border-color:var(--primary)}
.cats{display:flex;gap:6px;overflow-x:auto;padding-bottom:2px;scrollbar-width:none}
.cats::-webkit-scrollbar{display:none}
.cat-btn{flex:0 0 auto;background:var(--track);color:var(--ink-soft);border:1px solid transparent;border-radius:8px;padding:6px 12px;font-size:12px;font-weight:600;cursor:pointer}
.cat-btn.active{background:var(--card);color:var(--primary);border-color:#d1cdc4}
.card{background:var(--card);border:1px solid var(--border);border-radius:var(--radius);padding:12px 14px;margin-bottom:8px}
.item-row{display:flex;justify-content:space-between;align-items:center;gap:12px}
.item-cat{font-size:11px;color:var(--ink-soft)}
.item-name{font-size:14px;font-weight:600;margin:2px 0}
.item-price{font-family:ui-monospace,SFMono-Regular,Consolas,monospace;font-size:13px;font-weight:700;color:var(--primary);font-variant-numeric:tabular-nums}
.opt-tag{display:inline-block;background:var(--muted);color:var(--ink-soft);border-radius:5px;padding:1px 6px;font-size:10px;font-weight:600;margin-left:6px}
.btn{background:var(--primary);color:#fff;border:1px solid var(--primary);border-radius:8px;padding:8px 13px;font-size:13px;font-weight:600;cursor:pointer;min-height:34px}
.btn:hover{background:var(--primary-hover)}
.btn:disabled{opacity:.55;cursor:not-allowed}
.btn-out{background:var(--card);color:var(--ink);border:1px solid var(--border);border-radius:8px;padding:7px 12px;font-size:13px;font-weight:600;cursor:pointer;min-height:32px}
.btn-out:hover{background:var(--muted)}
.btn-sm{min-height:28px;padding:3px 9px;font-size:12px}
.alert{border-radius:8px;padding:10px 12px;font-size:13px;font-weight:500;margin-bottom:10px;display:none}
.alert.show{display:block}
.alert.ok{background:var(--ok-bg);color:var(--ok);border:1px solid #bbf7d0}
.alert.err{background:var(--err-bg);color:var(--err);border:1px solid #fecaca}
.bottom-bar{position:fixed;left:0;right:0;bottom:0;z-index:25;background:var(--card);border-top:1px solid var(--border);padding:10px 14px}
.bottom-inner{max-width:740px;margin:0 auto;display:flex;justify-content:space-between;align-items:center;gap:10px}
.cart-meta{font-size:12px;color:var(--ink-soft)}
.cart-total{font-family:ui-monospace,SFMono-Regular,Consolas,monospace;font-size:16px;font-weight:700;color:var(--primary);font-variant-numeric:tabular-nums}
.backdrop{position:fixed;inset:0;background:rgba(28,25,23,.42);z-index:40;display:none;align-items:flex-end;justify-content:center}
.backdrop.open{display:flex}
.sheet{width:100%;max-width:740px;max-height:85vh;overflow-y:auto;background:var(--card);border-top-left-radius:16px;border-top-right-radius:16px;border:1px solid var(--border);padding:16px}
.sheet-head{display:flex;justify-content:space-between;align-items:center;border-bottom:1px solid var(--border);padding-bottom:10px;margin-bottom:12px}
.sheet-title{font-size:16px;font-weight:700;margin:0}
.opt-group{background:var(--muted);border:1px solid var(--border);border-radius:10px;padding:10px 12px;margin-bottom:10px}
.opt-head{display:flex;justify-content:space-between;font-size:12px;font-weight:700;margin-bottom:6px}
.opt-rule{color:var(--ink-soft);font-weight:500}
.opt-choice{display:flex;justify-content:space-between;align-items:center;padding:5px 0;font-size:13px;cursor:pointer}
.opt-choice label{display:flex;align-items:center;gap:8px;cursor:pointer;flex:1}
.note-input{width:100%;padding:8px 10px;border:1px solid var(--border);border-radius:8px;font-size:13px;margin-top:4px}
.cart-line{border-bottom:1px solid var(--border);padding:10px 0;display:flex;justify-content:space-between;align-items:flex-start;gap:10px}
.cart-sub{font-size:11px;color:var(--ink-soft);margin-top:2px}
.stepper{display:flex;align-items:center;gap:6px;margin-top:6px}
.qty-val{font-family:ui-monospace,SFMono-Regular,Consolas,monospace;min-width:22px;text-align:center;font-weight:700;font-size:13px}
.empty{text-align:center;padding:28px 14px;color:var(--ink-soft);font-size:13px}
</style>
</head>
<body>
<header class="topbar">
  <div class="topbar-inner">
    <div class="brand">
      <h1>{{encodedShop}}</h1>
      <span class="badge">QR Tự gọi món · Tại quán</span>
    </div>
    <select id="tableSel" class="table-select" aria-label="Chọn bàn"></select>
  </div>
</header>

<main class="wrap">
  <div id="statusBox" class="alert" role="status"></div>
  <div class="controls">
    <input id="searchBox" class="search" placeholder="Tìm nhanh tên món..." oninput="renderMenu()" />
    <div id="catBar" class="cats"></div>
  </div>
  <div id="menu"></div>
</main>

<div class="bottom-bar" id="bottomBar" style="display:none">
  <div class="bottom-inner">
    <div>
      <div class="cart-meta" id="cartCount">0 món</div>
      <div class="cart-total" id="cartTotal">0 đ</div>
    </div>
    <button class="btn" onclick="openCartDrawer()">Xem giỏ &amp; gửi</button>
  </div>
</div>

<!-- Option / Customize Modal -->
<div class="backdrop" id="optModal" onclick="if(event.target===this)closeOptModal()">
  <div class="sheet">
    <div class="sheet-head">
      <div>
        <h3 class="sheet-title" id="optTitle">Chọn món</h3>
        <div class="cart-meta" id="optBasePrice"></div>
      </div>
      <button class="btn-out btn-sm" onclick="closeOptModal()">Đóng</button>
    </div>
    <div id="optBody"></div>
    <div style="margin-bottom:12px">
      <div style="font-size:12px;font-weight:600;margin-bottom:4px">Ghi chú món (không bắt buộc)</div>
      <input id="optNote" class="note-input" placeholder="Ví dụ: Ít đá, ít ngọt..." />
    </div>
    <div id="optErr" class="alert err"></div>
    <div style="display:flex;justify-content:space-between;align-items:center;gap:10px">
      <div class="stepper" style="margin-top:0">
        <button class="btn-out btn-sm" onclick="stepModalQty(-1)">-</button>
        <span class="qty-val" id="optQty">1</span>
        <button class="btn-out btn-sm" onclick="stepModalQty(1)">+</button>
      </div>
      <button class="btn" id="optConfirmBtn" onclick="confirmOptItem()">Thêm vào giỏ</button>
    </div>
  </div>
</div>

<!-- Cart Drawer -->
<div class="backdrop" id="cartModal" onclick="if(event.target===this)closeCartDrawer()">
  <div class="sheet">
    <div class="sheet-head">
      <h3 class="sheet-title">Giỏ món đã chọn</h3>
      <button class="btn-out btn-sm" onclick="closeCartDrawer()">Đóng</button>
    </div>
    <div id="cart"></div>
    <div id="drawerErr" class="alert err" style="margin-top:10px"></div>
    <div style="display:flex;justify-content:space-between;align-items:center;margin-top:14px;padding-top:12px;border-top:1px solid var(--border)">
      <div>
        <div class="cart-meta">Tạm tính đơn món</div>
        <div class="cart-total" id="drawerTotal">0 đ</div>
      </div>
      <button class="btn" id="submitBtn" onclick="submitOrder()">Gửi yêu cầu gọi món</button>
    </div>
  </div>
</div>

<script>
const token={{encodedToken}};
const menu={{menuJson}};
const cart=[];
let activeCat='__all__';
let modalItem=null, modalQty=1;
let pollTimer=null;

function esc(s){return String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));}
function fmt(n){return Number(n||0).toLocaleString('vi-VN')+' đ';}

const sel=document.getElementById('tableSel');
(menu.tables||[]).forEach(t=>{const o=document.createElement('option');o.value=t.id;o.text=t.areaName+' · '+t.name;sel.add(o);});

const cats=['__all__',...new Set((menu.items||[]).map(i=>i.category).filter(Boolean))];
function renderCats(){
  document.getElementById('catBar').innerHTML=cats.map(c=>{
    const label=c==='__all__'?'Tất cả':c;
    const cls=c===activeCat?'cat-btn active':'cat-btn';
    return `<button class="${cls}" onclick="setCat('${esc(c).replace(/'/g,"\\'")}')">${esc(label)}</button>`;
  }).join('');
}
function setCat(c){activeCat=c;renderCats();renderMenu();}

function renderMenu(){
  const q=(document.getElementById('searchBox').value||'').trim().toLowerCase();
  const list=(menu.items||[]).filter(it=>{
    if(activeCat!=='__all__' && it.category!==activeCat) return false;
    if(q && !it.name.toLowerCase().includes(q) && !(it.category||'').toLowerCase().includes(q)) return false;
    return true;
  });
  const mDiv=document.getElementById('menu');
  if(!list.length){mDiv.innerHTML='<div class="card empty">Không tìm thấy món phù hợp.</div>';return;}
  mDiv.innerHTML=list.map(it=>{
    const hasOpts=it.options&&it.options.length>0;
    const tag=hasOpts?'<span class="opt-tag">Tùy chọn</span>':'';
    const act=hasOpts?`openOptModal('${esc(it.id)}')`:`quickAdd('${esc(it.id)}')`;
    return `<div class="card item-row">
      <div style="min-width:0;flex:1" onclick="openOptModal('${esc(it.id)}')">
        <div class="item-cat">${esc(it.category||'Thực đơn')}${tag}</div>
        <div class="item-name">${esc(it.name)}</div>
        <div class="item-price">${fmt(it.displayPrice)}</div>
      </div>
      <button class="${hasOpts?'btn':'btn-out'}" onclick="${act}">${hasOpts?'Chọn':'+ Thêm'}</button>
    </div>`;
  }).join('');
}

function quickAdd(id){
  const it=menu.items.find(x=>x.id===id); if(!it) return;
  const ex=cart.find(l=>l.productId===id && !l.optionValueIds.length && !l.note);
  if(ex) ex.quantity+=1;
  else cart.push({productId:id,name:it.name,unitPrice:Number(it.displayPrice),quantity:1,optionValueIds:[],optionLabels:[],note:''});
  syncCartUi();
}

function openOptModal(id){
  const it=menu.items.find(x=>x.id===id); if(!it) return;
  modalItem=it; modalQty=1;
  document.getElementById('optTitle').textContent=it.name;
  document.getElementById('optBasePrice').textContent='Giá gốc: '+fmt(it.displayPrice);
  document.getElementById('optNote').value='';
  document.getElementById('optQty').textContent='1';
  hideErr('optErr');
  const body=document.getElementById('optBody');
  const opts=it.options||[];
  body.innerHTML=opts.map((g,gi)=>{
    const single=(g.mode===0||g.mode==='Single');
    const rule=single?(g.minimum>=1?'Chọn 1 (bắt buộc)':'Chọn tối đa 1'):(g.maximum>0?`Chọn ${g.minimum||0}–${g.maximum}`:`Chọn nhiều`);
    const choices=(g.values||[]).map((v,vi)=>{
      const type=single?'radio':'checkbox';
      const chk=(single&&g.minimum>=1&&vi===0)?'checked':'';
      const delta=Number(v.priceAdjustment||0);
      const adj=delta===0?'':`+${fmt(delta)}`;
      return `<div class="opt-choice"><label><input type="${type}" name="grp_${gi}" data-gid="${esc(g.groupId)}" data-vid="${esc(v.id)}" data-label="${esc(v.label)}" data-adj="${delta}" ${chk} onchange="updateModalPrice()"> ${esc(v.label)}</label><span class="item-price">${adj}</span></div>`;
    }).join('');
    return `<div class="opt-group"><div class="opt-head"><span>${esc(g.groupLabel)}</span><span class="opt-rule">${rule}</span></div>${choices}</div>`;
  }).join('');
  updateModalPrice();
  document.getElementById('optModal').classList.add('open');
}
function closeOptModal(){document.getElementById('optModal').classList.remove('open');modalItem=null;}
function stepModalQty(d){modalQty=Math.max(1,modalQty+d);document.getElementById('optQty').textContent=String(modalQty);updateModalPrice();}
function readModalSelections(){
  const inputs=[...document.querySelectorAll('#optBody input:checked')];
  let adj=0; const ids=[], labels=[];
  inputs.forEach(el=>{adj+=Number(el.dataset.adj||0);ids.push(el.dataset.vid);labels.push(el.dataset.label);});
  return {adj,ids,labels};
}
function updateModalPrice(){
  if(!modalItem) return;
  const s=readModalSelections();
  const unit=Number(modalItem.displayPrice)+s.adj;
  document.getElementById('optConfirmBtn').textContent=`Thêm vào giỏ · ${fmt(unit*modalQty)}`;
}
function confirmOptItem(){
  if(!modalItem) return;
  hideErr('optErr');
  for(let i=0;i<(modalItem.options||[]).length;i++){
    const g=modalItem.options[i];
    const cnt=document.querySelectorAll(`#optBody input[name="grp_${i}"]:checked`).length;
    if(g.minimum>0&&cnt<g.minimum){showErr('optErr',`Nhóm "${g.groupLabel}" cần chọn ít nhất ${g.minimum}.`);return;}
    if(g.maximum>0&&cnt>g.maximum){showErr('optErr',`Nhóm "${g.groupLabel}" chỉ chọn tối đa ${g.maximum}.`);return;}
  }
  const s=readModalSelections();
  const note=(document.getElementById('optNote').value||'').trim();
  cart.push({productId:modalItem.id,name:modalItem.name,unitPrice:Number(modalItem.displayPrice)+s.adj,quantity:modalQty,optionValueIds:s.ids,optionLabels:s.labels,note});
  closeOptModal();
  syncCartUi();
}

function stepCart(idx,d){
  if(!cart[idx]) return;
  cart[idx].quantity+=d;
  if(cart[idx].quantity<=0) cart.splice(idx,1);
  syncCartUi();
}
function syncCartUi(){
  const qty=cart.reduce((a,b)=>a+b.quantity,0);
  const total=cart.reduce((a,b)=>a+b.unitPrice*b.quantity,0);
  document.getElementById('bottomBar').style.display=qty?'block':'none';
  document.getElementById('cartCount').textContent=`${qty} món đã chọn`;
  document.getElementById('cartTotal').textContent=fmt(total);
  document.getElementById('drawerTotal').textContent=fmt(total);
  document.getElementById('cart').innerHTML=cart.length?cart.map((l,i)=>{
    const sub=[];
    if(l.optionLabels.length) sub.push(esc(l.optionLabels.join(', ')));
    if(l.note) sub.push('Ghi chú: '+esc(l.note));
    return `<div class="cart-line">
      <div style="flex:1;min-width:0">
        <div style="font-weight:600;font-size:13px">${esc(l.name)}</div>
        ${sub.length?`<div class="cart-sub">${sub.join(' · ')}</div>`:''}
        <div class="stepper">
          <button class="btn-out btn-sm" onclick="stepCart(${i},-1)">-</button>
          <span class="qty-val">${l.quantity}</span>
          <button class="btn-out btn-sm" onclick="stepCart(${i},1)">+</button>
          <button class="btn-out btn-sm" style="margin-left:6px;color:var(--ink-soft)" onclick="stepCart(${i},-${l.quantity})">Xóa</button>
        </div>
      </div>
      <div class="item-price">${fmt(l.unitPrice*l.quantity)}</div>
    </div>`;
  }).join(''):'<div class="empty">Chưa chọn món nào.</div>';
}
function openCartDrawer(){hideErr('drawerErr');syncCartUi();document.getElementById('cartModal').classList.add('open');}
function closeCartDrawer(){document.getElementById('cartModal').classList.remove('open');}
function showErr(id,msg){const el=document.getElementById(id);el.textContent=msg;el.classList.add('show');}
function hideErr(id){const el=document.getElementById(id);el.textContent='';el.classList.remove('show');}
function showStatus(msg,ok){const el=document.getElementById('statusBox');el.className='alert show '+(ok?'ok':'err');el.textContent=msg;}

function statusLabel(st){
  if(st==='Accepted') return 'Quán đã nhận món vào bill';
  if(st==='SentToKitchen') return 'Đã chuyển xuống bar / bếp';
  if(st==='Rejected') return 'Yêu cầu bị từ chối — vui lòng hỏi nhân viên';
  return 'Đang chờ nhân viên xác nhận...';
}
function startPoll(id,code){
  if(pollTimer) clearInterval(pollTimer);
  pollTimer=setInterval(async()=>{
    try{
      const r=await fetch(`/api/self-order/requests/${encodeURIComponent(id)}`);
      if(!r.ok) return;
      const d=await r.json();
      showStatus(`Đơn ${code}: ${statusLabel(d.status)}`, d.status!=='Rejected');
      if(d.status==='Accepted'||d.status==='SentToKitchen'||d.status==='Rejected'){clearInterval(pollTimer);pollTimer=null;}
    }catch{}
  },3000);
}

async function submitOrder(){
  hideErr('drawerErr');
  if(!cart.length){showErr('drawerErr','Vui lòng chọn ít nhất 1 món.');return;}
  const btn=document.getElementById('submitBtn');
  btn.disabled=true; btn.textContent='Đang gửi...';
  try{
    const lines=cart.map(l=>({productId:l.productId,quantity:l.quantity,optionValueIds:l.optionValueIds,note:l.note}));
    const res=await fetch(`/api/self-order/${encodeURIComponent(token)}/submit`,{
      method:'POST',headers:{'Content-Type':'application/json'},
      body:JSON.stringify({idempotencyKey:(crypto.randomUUID?crypto.randomUUID():String(Date.now())),lines,tableId:sel.value})
    });
    const data=await res.json();
    if(!res.ok){showErr('drawerErr',data.error||'Không gửi được yêu cầu');return;}
    cart.length=0; syncCartUi(); closeCartDrawer();
    showStatus(`Đã gửi yêu cầu ${data.orderCode}: ${statusLabel(data.status)}`, true);
    if(data.id) startPoll(data.id, data.orderCode||'');
  }catch{
    showErr('drawerErr','Mất kết nối tới máy chủ quán. Vui lòng thử lại.');
  }finally{
    btn.disabled=false; btn.textContent='Gửi yêu cầu gọi món';
  }
}

renderCats();
renderMenu();
syncCartUi();
</script>
</body></html>
""";
    }

    private static string BuildWaiterHtmlShell()
    {
        return """
<!doctype html>
<html lang="vi">
<head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>ORKOI · Thiết bị phục vụ LAN</title>
<style>
:root{--bg:#f7f6f3;--card:#fff;--border:#e5e2dc;--ink:#1c1917;--soft:#68635e;--primary:#9e4716}
*{box-sizing:border-box}
body{font-family:system-ui,-apple-system,sans-serif;max-width:720px;margin:0 auto;padding:16px;background:var(--bg);color:var(--ink)}
.card{background:var(--card);border:1px solid var(--border);border-radius:12px;padding:16px;margin-bottom:12px}
h2{margin:0 0 12px;font-size:19px}
input{width:100%;height:38px;padding:0 12px;border:1px solid var(--border);border-radius:8px;margin-bottom:10px;font-size:13px}
button{background:var(--primary);color:#fff;border:0;border-radius:8px;padding:9px 14px;font-size:13px;font-weight:600;cursor:pointer}
.err{color:#b91c1c;font-size:13px;margin:8px 0 0}
.muted{color:var(--soft);font-size:12px}
</style>
</head>
<body>
<h2>ORKOI · Thiết bị phục vụ LAN</h2>
<div class="card" id="pairCard">
  <input id="code" placeholder="Mã ghép thiết bị" />
  <input id="dev" placeholder="Tên thiết bị" value="Điện thoại phục vụ" />
  <button onclick="pairQr()">Ghép thiết bị này</button>
  <p id="pairMsg" class="err"></p>
</div>
<div class="card" id="appCard" style="display:none">
  <p id="staff" style="font-weight:600;margin-top:0"></p><div id="tables"></div>
</div>
<script>
function esc(s){return String(s??'').replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));}
const p=new URLSearchParams(location.search).get('pair');if(p)document.getElementById('code').value=p;
let tok=localStorage.getItem('pos_waiter_token')||'';if(tok)loadOverview();
async function pairQr(){
  const res=await fetch('/api/waiter/pair-qr',{method:'POST',headers:{'Content-Type':'application/json'},
    body:JSON.stringify({code:document.getElementById('code').value,deviceName:document.getElementById('dev').value})});
  const d=await res.json();
  if(!res.ok){document.getElementById('pairMsg').textContent=d.error||'Ghép thất bại';return;}
  tok=d.token;localStorage.setItem('pos_waiter_token',tok);loadOverview();
}
async function loadOverview(){
  const res=await fetch('/api/waiter/overview',{headers:{'Authorization':'Bearer '+tok}});
  if(!res.ok){localStorage.removeItem('pos_waiter_token');return;}
  const o=await res.json();
  document.getElementById('pairCard').style.display='none';
  document.getElementById('appCard').style.display='block';
  document.getElementById('staff').textContent='Nhân viên: '+o.employeeName;
  document.getElementById('tables').innerHTML=(o.tables||[]).map(t=>`<div class='card' style='margin-bottom:8px'><b>${esc(t.areaName)} · ${esc(t.name)}</b> <span class='muted'>(${Number(t.itemCount||0)} món)</span></div>`).join('');
}
</script>
</body></html>
""";
    }

    /// <summary>Synchronous disposal used when a container is resolved and disposed without an async scope.</summary>
    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();

    public async ValueTask DisposeAsync()
    {
        if (_disposed) return;
        _disposed = true;
        if (_stop is not null)
        {
            await _stop.CancelAsync().ConfigureAwait(false);
            _stop.Dispose();
            _stop = null;
        }
        if (_listener is not null)
        {
            try { _listener.Stop(); } catch { }
            _listener.Close();
            _listener = null;
        }
        if (_acceptLoop is not null)
        {
            try { await _acceptLoop.ConfigureAwait(false); } catch { }
            _acceptLoop = null;
        }
    }
}
