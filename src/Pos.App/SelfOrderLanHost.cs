using System.Collections.Concurrent;
using System.Net;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Pos.Core;

namespace Pos.App;

public sealed record WaiterPairRequest(string? Code, string? Username, string? Password, string? DeviceName);

public sealed class SelfOrderLanHost(SelfOrderService service, WaiterOrderingService waiter) : IAsyncDisposable
{
    private WebApplication? _app;
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _requests = new(StringComparer.Ordinal);
    public bool Enabled => string.Equals(Environment.GetEnvironmentVariable("POS_SELF_ORDER_ENABLED"), "1", StringComparison.Ordinal);
    public bool WaiterEnabled => string.Equals(Environment.GetEnvironmentVariable("POS_WAITER_ENABLED"), "1", StringComparison.Ordinal);
    public bool IsRunning => _app is not null;
    public string? StartError { get; private set; }
    public int Port => int.TryParse(Environment.GetEnvironmentVariable("POS_SELF_ORDER_PORT"), out var port) && port is >= 1024 and <= 65535 ? port : 8787;
    public string PublicBaseUrl
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("POS_SELF_ORDER_PUBLIC_URL");
            return string.IsNullOrWhiteSpace(configured)
                ? $"{(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("POS_WAITER_CERT_PATH")) ? "http" : "https")}://{LanAddress()}:{Port}/"
                : configured.Trim().TrimEnd('/') + "/";
        }
    }

    public string WaiterBaseUrl => new Uri(new Uri(PublicBaseUrl), "waiter").ToString();

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if ((!Enabled && !WaiterEnabled) || _app is not null) return;
        await _startGate.WaitAsync(cancellationToken);
        if (_app is not null) { _startGate.Release(); return; }
        WebApplication? app = null;
        try
        {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(options =>
        {
            var certificatePath = Environment.GetEnvironmentVariable("POS_WAITER_CERT_PATH");
            var certificatePassword = Environment.GetEnvironmentVariable("POS_WAITER_CERT_PASSWORD");
            options.ListenAnyIP(Port, listen =>
            {
                if (!string.IsNullOrWhiteSpace(certificatePath)) listen.UseHttps(certificatePath, certificatePassword);
            });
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
        app.Use(async (context, next) =>
        {
            if ((context.Request.Path.StartsWithSegments("/waiter") || context.Request.Path.StartsWithSegments("/api/waiter"))
                && !WaiterTransportAllowed(context))
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await context.Response.WriteAsJsonAsync(new { error = "Thiết bị phục vụ yêu cầu HTTPS." });
                return;
            }
            await next();
        });
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapGet("/waiter", () => Results.Content(WaiterPage(), "text/html; charset=utf-8"));
        app.MapPost("/api/waiter/pair", async (HttpContext context, WaiterPairRequest request, CancellationToken ct) =>
        {
            var key = $"waiter-pair:{context.Connection.RemoteIpAddress}:{request.Username?.Trim().ToUpperInvariant()}";
            if (!Permit(key, DateTimeOffset.UtcNow)) return Results.Json(new { error = "Thông tin đăng nhập hoặc mã ghép nối không hợp lệ." }, statusCode: 429);
            try
            {
                var issued = await waiter.PairAsync(request.Code ?? "", request.Username ?? "", request.Password ?? "", request.DeviceName ?? "", ct);
                return Results.Ok(new { issued.Token, device = new { issued.Device.Id, issued.Device.Name,
                    issued.Device.UserDisplayName, issued.Device.PairedAt, issued.Device.ExpiresAt } });
            }
            catch (UnauthorizedAccessException ex) { return Results.Json(new { error = ex.Message }, statusCode: 401); }
        });
        app.MapGet("/api/waiter/overview", async (HttpContext context, string? tableId, CancellationToken ct) =>
        {
            try { return Results.Ok(await waiter.OverviewAsync(Bearer(context), tableId, ct)); }
            catch (WaiterForbiddenException ex) { return Results.Json(new { error = ex.Message }, statusCode: 403); }
            catch (UnauthorizedAccessException ex) { return Results.Json(new { error = ex.Message }, statusCode: 401); }
        });
        app.MapPut("/api/waiter/bill", async (HttpContext context, WaiterBillSubmission submission, CancellationToken ct) =>
        {
            try { return Results.Ok(await waiter.SaveBillAsync(Bearer(context), submission, ct)); }
            catch (WaiterForbiddenException ex) { return Results.Json(new { error = ex.Message }, statusCode: 403); }
            catch (UnauthorizedAccessException ex) { return Results.Json(new { error = ex.Message }, statusCode: 401); }
            catch (InvalidOperationException ex) when (ex.Message.Contains("thay đổi", StringComparison.Ordinal))
                { return Results.Json(new { error = ex.Message }, statusCode: 409); }
            catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
        });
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

    private static string Bearer(HttpContext context)
    {
        var value = context.Request.Headers.Authorization.ToString();
        return value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? value[7..].Trim() : "";
    }

    private static bool WaiterTransportAllowed(HttpContext context)
    {
        if (context.Request.IsHttps) return true;
#if DEBUG
        return string.Equals(Environment.GetEnvironmentVariable("POS_WAITER_ALLOW_INSECURE_LOOPBACK"), "1", StringComparison.Ordinal)
            && context.Connection.RemoteIpAddress is not null && IPAddress.IsLoopback(context.Connection.RemoteIpAddress);
#else
        return false;
#endif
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

    private static string WaiterPage() => """
<!doctype html><html lang="vi"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>Thiết bị phục vụ</title><style>
:root{font-family:ui-sans-serif,system-ui;color:#29251f;background:#f7f2e8}*{box-sizing:border-box}body{margin:0}.shell{max-width:760px;margin:auto;padding:16px}.card{background:#fff;border:1px solid #d8cdbd;border-radius:10px;padding:16px;margin:12px 0}.grid{display:grid;gap:10px}.row{display:flex;gap:10px;align-items:center;justify-content:space-between;flex-wrap:wrap}button,input,select,textarea{font:inherit;min-height:44px;border:1px solid #8a7f70;border-radius:8px;background:#fff;padding:8px 12px}button{background:#29251f;color:#fff;font-weight:700}button.alt{background:#fff;color:#29251f}.muted{color:#655d52}.error{color:#9b1c1c}.ok{color:#176b3a}.offline{background:#7f1d1d;color:#fff;padding:8px 12px;border-radius:8px}.qty{width:72px}fieldset{border:0;padding:4px 0}textarea{width:100%}[hidden]{display:none!important}
</style></head><body><main class="shell"><header><p class="muted">Beans &amp; Bills · LAN nội bộ</p><h1>Thiết bị phục vụ</h1><p id="network" role="status"></p></header>
<section id="pair" class="card grid"><h2>Ghép nối thiết bị</h2><label>Mã một lần<input id="code" inputmode="numeric" maxlength="8"></label><label>Tài khoản<input id="username" autocomplete="username"></label><label>Mật khẩu<input id="password" type="password" autocomplete="current-password"></label><label>Tên thiết bị<input id="device" maxlength="80" value="Điện thoại phục vụ"></label><button id="pairButton">Ghép nối an toàn</button></section>
<section id="workspace" hidden><div class="card row"><div><strong id="employee"></strong><div id="expires" class="muted"></div></div><button class="alt" id="logout">Đăng xuất thiết bị</button></div><div class="card grid"><label>Bàn<select id="table"></select></label><p id="bill" class="muted"></p></div><form id="menu"></form><div class="card grid"><label><input id="kitchen" type="checkbox"> Gửi thay đổi đến bar/bếp</label><button id="save" type="button">Lưu bill</button><p id="status" role="status"></p></div></section></main>
<script>
const $=s=>document.querySelector(s), esc=s=>String(s).replace(/[&<>"']/g,c=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]));let token=sessionStorage.waiterToken||'',state;
const api=async(url,opt={})=>{opt.headers={...(opt.headers||{}),...(token?{authorization:'Bearer '+token}:{})};try{const r=await fetch(url,opt),b=await r.json();if(r.status===401){sessionStorage.removeItem('waiterToken');token='';showPair()}if(!r.ok)throw Object.assign(Error(b.error||'Không thể xử lý.'),{status:r.status});net(true);return b}catch(e){if(!e.status)net(false);throw e}};
function net(ok){$('#network').className=ok?'ok':'offline';$('#network').textContent=ok?'Đã kết nối POS':'Mất kết nối · thao tác chưa được xác nhận';}
function showPair(){ $('#pair').hidden=false;$('#workspace').hidden=true }
$('#pairButton').onclick=async()=>{try{const b=await api('/api/waiter/pair',{method:'POST',headers:{'content-type':'application/json'},body:JSON.stringify({code:$('#code').value,username:$('#username').value,password:$('#password').value,deviceName:$('#device').value})});token=b.token;sessionStorage.waiterToken=token;$('#password').value='';await load()}catch(e){net(true);$('#network').className='error';$('#network').textContent=e.message}};
$('#logout').onclick=()=>{sessionStorage.clear();token='';showPair()};$('#table').onchange=()=>load($('#table').value);
async function load(tableId=''){try{state=await api('/api/waiter/overview'+(tableId?'?tableId='+encodeURIComponent(tableId):''));$('#pair').hidden=true;$('#workspace').hidden=false;$('#employee').textContent=state.employeeName;$('#expires').textContent='Phiên đến '+new Date(state.sessionExpiresAt).toLocaleString('vi-VN');$('#table').innerHTML=state.tables.map(t=>`<option value="${t.id}" ${t.id===tableId?'selected':''}>${esc(t.areaName)} · ${esc(t.name)} · ${t.status}</option>`).join('');if(!tableId&&state.tables[0]){$('#table').value=state.tables[0].id;return load(state.tables[0].id)}render()}catch(e){$('#status').textContent=e.message}}
function render(){const t=state.tables.find(x=>x.id===$('#table').value);$('#bill').textContent=t?.orderCode?`${t.orderCode} · phiên bản ${t.revision}`:'Chưa có bill';const current=new Map((t?.lines||[]).map(x=>[x.productId,x]));$('#menu').innerHTML=state.menu.map((x,i)=>{const c=current.get(x.id)||{quantity:0,optionValueIds:[],note:''};return `<article class="card" data-id="${x.id}"><div class="row"><strong>${esc(x.name)}</strong><strong>${new Intl.NumberFormat('vi-VN').format(x.displayPrice)} ₫</strong></div>${x.options.map(g=>`<fieldset><legend>${esc(g.groupLabel)}</legend>${g.values.map(v=>`<label><input type="${g.mode===0?'radio':'checkbox'}" name="g-${i}-${g.groupId}" value="${v.id}" ${c.optionValueIds.includes(v.id)?'checked':''}> ${esc(v.label)}</label>`).join('')}</fieldset>`).join('')}<label>Số lượng <input class="qty" type="number" min="0" max="99" value="${c.quantity}"></label><label>Ghi chú<textarea maxlength="200">${esc(c.note)}</textarea></label></article>`}).join('')}
$('#save').onclick=async()=>{const t=state.tables.find(x=>x.id===$('#table').value),lines=[...document.querySelectorAll('#menu article')].map(el=>({productId:el.dataset.id,quantity:+el.querySelector('.qty').value,optionValueIds:[...el.querySelectorAll('input:checked')].map(x=>x.value),note:el.querySelector('textarea').value})).filter(x=>x.quantity>0);let pending=sessionStorage.waiterPending&&JSON.parse(sessionStorage.waiterPending);if(!pending||pending.tableId!==t.id)pending={idempotencyKey:crypto.randomUUID(),tableId:t.id,billId:t.billId,expectedRevision:t.revision||0,lines,sendToKitchen:$('#kitchen').checked};sessionStorage.waiterPending=JSON.stringify(pending);$('#status').textContent='Đang lưu…';try{const r=await api('/api/waiter/bill',{method:'PUT',headers:{'content-type':'application/json'},body:JSON.stringify(pending)});sessionStorage.removeItem('waiterPending');$('#status').className='ok';$('#status').textContent=`Đã lưu ${r.orderCode}, phiên bản ${r.revision}${r.sentToKitchen?' và gửi bếp':''}.`;await load(t.id)}catch(e){$('#status').className='error';$('#status').textContent=e.status===409?e.message+' Đã tải lại dữ liệu; hãy kiểm tra rồi gửi lại.':e.message;if(e.status===409){sessionStorage.removeItem('waiterPending');await load(t.id)}}};
window.addEventListener('online',()=>net(true));window.addEventListener('offline',()=>net(false));token?load():showPair();
</script></body></html>
""";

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
