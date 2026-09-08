using System.Collections.Concurrent;
using System.Net;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Pos.Core;

namespace Pos.App;

public sealed class SelfOrderLanHost(SelfOrderService service) : IAsyncDisposable
{
    private WebApplication? _app;
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _requests = new(StringComparer.Ordinal);
    public bool Enabled => string.Equals(Environment.GetEnvironmentVariable("POS_SELF_ORDER_ENABLED"), "1", StringComparison.Ordinal);
    public bool IsRunning => _app is not null;
    public string? StartError { get; private set; }
    public int Port => int.TryParse(Environment.GetEnvironmentVariable("POS_SELF_ORDER_PORT"), out var port) && port is >= 1024 and <= 65535 ? port : 8787;
    public string PublicBaseUrl
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("POS_SELF_ORDER_PUBLIC_URL");
            return string.IsNullOrWhiteSpace(configured)
                ? $"http://{LanAddress()}:{Port}/"
                : configured.Trim().TrimEnd('/') + "/";
        }
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (!Enabled || _app is not null) return;
        await _startGate.WaitAsync(cancellationToken);
        if (_app is not null) { _startGate.Release(); return; }
        WebApplication? app = null;
        try
        {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.ListenAnyIP(Port);
            options.Limits.MaxRequestBodySize = 64 * 1024;
        });
        app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            context.Response.Headers["Referrer-Policy"] = "no-referrer";
            context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; base-uri 'none'; frame-ancestors 'none'";
            await next();
        });
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapGet("/order/{token}", (string token) => Results.Content(PublicPage(token), "text/html; charset=utf-8"));
        app.MapGet("/api/self-order/{token}/menu", async (string token, CancellationToken ct) =>
        {
            try { return Results.Ok(await service.MenuAsync(token, MauiProgram.ShopName, ct)); }
            catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });
        app.MapPost("/api/self-order/{token}/requests", async (HttpContext context, string token,
            SelfOrderSubmission submission, CancellationToken ct) =>
        {
            var key = $"{context.Connection.RemoteIpAddress}:{SelfOrderService.HashToken(token)}";
            if (!Permit(key, DateTimeOffset.UtcNow)) return Results.Json(new { error = "Bạn gửi quá nhanh. Vui lòng chờ một phút." }, statusCode: 429);
            try
            {
                var request = await service.SubmitAsync(token, submission, ct);
                return Results.Ok(new { request.Id, request.OrderCode, status = request.Status.ToString(), request.Total });
            }
            catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });
        app.MapGet("/api/self-order/requests/{id}", async (string id, CancellationToken ct) =>
        {
            var request = await service.FindRequestAsync(id, ct);
            return request is null ? Results.NotFound() : Results.Ok(new { request.Id, status = request.Status.ToString(), request.OrderCode });
        });
        await app.StartAsync(cancellationToken);
        _app = app;
        StartError = null;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            StartError = "Không thể mở LAN host. Kiểm tra port và firewall rồi khởi động lại ứng dụng.";
            if (app is not null) await app.DisposeAsync();
        }
        finally { _startGate.Release(); }
    }

    private bool Permit(string key, DateTimeOffset now)
    {
        var queue = _requests.GetOrAdd(key, _ => new());
        lock (queue)
        {
            while (queue.Count > 0 && now - queue.Peek() > TimeSpan.FromMinutes(1)) queue.Dequeue();
            if (queue.Count >= 10) return false;
            queue.Enqueue(now);
            return true;
        }
    }

    private static string LanAddress()
    {
        try
        {
            return Dns.GetHostEntry(Dns.GetHostName()).AddressList
                .FirstOrDefault(address => address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))?.ToString()
                ?? "127.0.0.1";
        }
        catch { return "127.0.0.1"; }
    }

    private static string PublicPage(string token)
    {
        token = JavaScriptEncoder.Default.Encode(token);
        return """
<!doctype html><html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Tự gọi món</title><style>
:root{font-family:ui-sans-serif,system-ui;color:#29251f;background:#f7f2e8}body{margin:0}.shell{max-width:720px;margin:auto;padding:20px}.head{border-bottom:1px solid #d8cdbd;padding:20px 0}.muted{color:#6f665a}.item{background:#fff;border:1px solid #d8cdbd;border-radius:10px;padding:16px;margin:12px 0}.row{display:flex;justify-content:space-between;gap:12px}.options{display:grid;gap:8px;margin-top:12px}button{min-height:44px;border:1px solid #29251f;border-radius:8px;background:#29251f;color:#fff;padding:0 18px;font-weight:700}input,textarea{font:inherit;min-height:44px;border:1px solid #9d9181;border-radius:7px;background:#fff;padding:0 10px}textarea{width:100%;box-sizing:border-box;padding:10px}.qty{width:72px}.bar{position:sticky;bottom:0;background:#f7f2e8;padding:14px 0}.error{color:#a32121}.success{color:#176b3a}</style></head>
<body><main class="shell"><header class="head"><p class="muted">Beans &amp; Bills</p><h1 id="title">Đang tải thực đơn…</h1><p id="expires" class="muted"></p></header><form id="menu"></form><div class="bar"><button id="send" type="button">Gửi yêu cầu gọi món</button><p id="status" role="status"></p></div></main>
<script>
const token='__TOKEN__', menu=document.querySelector('#menu'), status=document.querySelector('#status'); let data;
const money=n=>new Intl.NumberFormat('vi-VN',{style:'currency',currency:'VND',maximumFractionDigits:0}).format(n);
async function load(){const r=await fetch('/api/self-order/'+token+'/menu');const body=await r.json();if(!r.ok)throw Error(body.error);data=body;document.querySelector('#title').textContent='Gọi món tại '+body.tableName;document.querySelector('#expires').textContent='QR dùng đến '+new Date(body.expiresAt).toLocaleString('vi-VN');menu.innerHTML=body.items.map((x,i)=>`<article class="item" data-id="${x.id}"><div class="row"><div><strong>${esc(x.name)}</strong><div class="muted">${esc(x.category)}</div></div><strong>${money(x.displayPrice)}</strong></div>${x.options.map(g=>`<fieldset class="options"><legend>${esc(g.groupLabel)} (${g.minimum}–${g.maximum})</legend>${g.values.map(v=>`<label><input type="${g.mode===0?'radio':'checkbox'}" name="g-${i}-${g.groupId}" value="${v.id}"> ${esc(v.label)}${v.priceAdjustment?` · +${money(v.priceAdjustment)}`:''}</label>`).join('')}</fieldset>`).join('')}<label>Số lượng <input class="qty" type="number" min="0" max="99" value="0"></label><label>Ghi chú<textarea maxlength="200"></textarea></label></article>`).join('')}
const esc=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));
document.querySelector('#send').onclick=async()=>{status.className='';status.textContent='Đang gửi…';const lines=[...document.querySelectorAll('.item')].map(el=>({productId:el.dataset.id,quantity:+el.querySelector('.qty').value,optionValueIds:[...el.querySelectorAll('input:checked')].map(x=>x.value),note:el.querySelector('textarea').value})).filter(x=>x.quantity>0);try{const key=crypto.randomUUID();const r=await fetch('/api/self-order/'+token+'/requests',{method:'POST',headers:{'content-type':'application/json'},body:JSON.stringify({idempotencyKey:key,lines})});const b=await r.json();if(!r.ok)throw Error(b.error);status.className='success';status.textContent=b.status==='SentToKitchen'?'Đã gửi '+b.orderCode+' đến bar/bếp.':'Đã gửi '+b.orderCode+'. Nhân viên sẽ xác nhận.';document.querySelector('#send').disabled=true}catch(e){status.className='error';status.textContent=e.message}}}
load().catch(e=>{document.querySelector('#title').textContent='Không thể mở thực đơn';status.className='error';status.textContent=e.message});
</script></body></html>
""".Replace("__TOKEN__", token, StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is null) return;
        await _app.StopAsync();
        await _app.DisposeAsync();
        _app = null;
    }
}
