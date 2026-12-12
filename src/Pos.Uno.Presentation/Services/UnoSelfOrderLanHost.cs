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
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>{{encodedShop}} · Tự gọi món</title>
<style>
body{font-family:system-ui,-apple-system,sans-serif;max-width:720px;margin:0 auto;padding:16px;background:#faf8f5;color:#1f1a17}
.card{background:#fff;border:1px solid #e6dfd5;border-radius:10px;padding:14px;margin-bottom:12px}
.row{display:flex;justify-content:space-between;align-items:center;gap:8px}
button{background:#5b3a29;color:#fff;border:0;border-radius:6px;padding:8px 12px;cursor:pointer}
button.sec{background:#eee7de;color:#1f1a17}
select,input{width:100%;padding:8px;border:1px solid #d9d0c4;border-radius:6px;box-sizing:border-box}
</style>
</head>
<body>
<h2>{{encodedShop}}</h2>
<div class="card"><label>Chọn bàn</label><select id="tableSel"></select></div>
<div id="menu"></div>
<div class="card"><h3>Giỏ món</h3><div id="cart">Chưa chọn món</div><p id="status"></p><button onclick="submitOrder()">Gửi yêu cầu gọi món</button></div>
<script>
const token={{encodedToken}};
const menu={{menuJson}};
const cart={};
const sel=document.getElementById('tableSel');
(menu.tables||[]).forEach(t=>{const o=document.createElement('option');o.value=t.id;o.text=t.areaName+' · '+t.name;sel.add(o);});
const mDiv=document.getElementById('menu');
menu.items.forEach(it=>{
  const d=document.createElement('div');d.className='card row';
  d.innerHTML=`<div><b>${it.name}</b><br><small>${it.category} · ${Number(it.displayPrice).toLocaleString()} đ</small></div><button class='sec' onclick="addItem('${it.id}')">+ Thêm</button>`;
  mDiv.appendChild(d);
});
function addItem(id){cart[id]=(cart[id]||0)+1;renderCart();}
function renderCart(){
  const keys=Object.keys(cart);
  document.getElementById('cart').innerHTML=keys.length?keys.map(k=>{const it=menu.items.find(x=>x.id===k);return `<div>${cart[k]} × ${it.name}</div>`;}).join(''):'Chưa chọn món';
}
async function submitOrder(){
  const lines=Object.keys(cart).map(k=>({productId:k,quantity:cart[k],optionValueIds:[],note:''}));
  if(!lines.length){document.getElementById('status').innerText='Vui lòng chọn ít nhất 1 món.';return;}
  const res=await fetch(`/api/self-order/${encodeURIComponent(token)}/submit`,{
    method:'POST',headers:{'Content-Type':'application/json'},
    body:JSON.stringify({idempotencyKey:(crypto.randomUUID?crypto.randomUUID():String(Date.now())),lines,tableId:sel.value})
  });
  const data=await res.json();
  document.getElementById('status').innerText=res.ok?`Đã gửi yêu cầu ${data.orderCode}`:(data.error||'Không gửi được yêu cầu');
}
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
<title>Thiết bị phục vụ LAN</title>
<style>
body{font-family:system-ui,-apple-system,sans-serif;max-width:720px;margin:0 auto;padding:16px;background:#faf8f5;color:#1f1a17}
.card{background:#fff;border:1px solid #e6dfd5;border-radius:10px;padding:14px;margin-bottom:12px}
input{width:100%;padding:8px;border:1px solid #d9d0c4;border-radius:6px;margin-bottom:8px;box-sizing:border-box}
button{background:#5b3a29;color:#fff;border:0;border-radius:6px;padding:8px 12px;cursor:pointer}
</style>
</head>
<body>
<h2>Thiết bị phục vụ LAN</h2>
<div class="card" id="pairCard">
  <input id="code" placeholder="Mã ghép thiết bị" />
  <input id="dev" placeholder="Tên thiết bị" value="Điện thoại phục vụ" />
  <button onclick="pairQr()">Ghép thiết bị này</button>
  <p id="pairMsg"></p>
</div>
<div class="card" id="appCard" style="display:none">
  <p id="staff"></p><div id="tables"></div>
</div>
<script>
const p=new URLSearchParams(location.search).get('pair');if(p)document.getElementById('code').value=p;
let tok=localStorage.getItem('pos_waiter_token')||'';if(tok)loadOverview();
async function pairQr(){
  const res=await fetch('/api/waiter/pair-qr',{method:'POST',headers:{'Content-Type':'application/json'},
    body:JSON.stringify({code:document.getElementById('code').value,deviceName:document.getElementById('dev').value})});
  const d=await res.json();
  if(!res.ok){document.getElementById('pairMsg').innerText=d.error||'Ghép thất bại';return;}
  tok=d.token;localStorage.setItem('pos_waiter_token',tok);loadOverview();
}
async function loadOverview(){
  const res=await fetch('/api/waiter/overview',{headers:{'Authorization':'Bearer '+tok}});
  if(!res.ok){localStorage.removeItem('pos_waiter_token');return;}
  const o=await res.json();
  document.getElementById('pairCard').style.display='none';
  document.getElementById('appCard').style.display='block';
  document.getElementById('staff').innerText='Nhân viên: '+o.employeeName;
  document.getElementById('tables').innerHTML=o.tables.map(t=>`<div class='card'><b>${t.areaName} · ${t.name}</b> (${t.itemCount} món)</div>`).join('');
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
