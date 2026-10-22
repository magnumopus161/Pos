using System.Collections.Concurrent;
using System.Net;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Pos.Core;
using Pos.Data;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pos.App.Components.PublicOrdering;

namespace Pos.App;

public sealed record WaiterPairRequest(string? Code, string? Username, string? Password, string? DeviceName);

public sealed class SelfOrderLanHost(SelfOrderService service, WaiterOrderingService waiter, SqliteSettingsStore settingsStore) : IAsyncDisposable, ISelfOrderLanHost
{
    public Task<SelfOrderLanHostStatus> StatusAsync(CancellationToken cancellationToken = default)
    {
        string publicBaseUrl, waiterBaseUrl;
        try { publicBaseUrl = PublicBaseUrl; waiterBaseUrl = WaiterBaseUrl; }
        catch (Exception error) when (error is UriFormatException or InvalidOperationException) { publicBaseUrl = waiterBaseUrl = ""; }
        return Task.FromResult(new SelfOrderLanHostStatus(Enabled, WaiterEnabled, IsRunning, StartError, publicBaseUrl, waiterBaseUrl));
    }

    private WebApplication? _app;
    private SelfOrderLanSettings _settings = new();
    private FeatureToggleSettings _features = new();
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly ConcurrentDictionary<string, Queue<DateTimeOffset>> _requests = new(StringComparer.Ordinal);
    public bool Enabled
    {
        get
        {
            var environment = Environment.GetEnvironmentVariable("POS_SELF_ORDER_ENABLED");
            return environment is null ? _features.SelfOrderEnabled : string.Equals(environment, "1", StringComparison.Ordinal);
        }
    }
    public bool WaiterEnabled
    {
        get
        {
            var environment = Environment.GetEnvironmentVariable("POS_WAITER_ENABLED");
            return environment is null || string.Equals(environment, "1", StringComparison.Ordinal);
        }
    }
    public bool IsRunning => _app is not null;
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

    public async Task ReloadSettingsAsync(CancellationToken cancellationToken = default)
    {
        _settings = (await settingsStore.GetSelfOrderLanSettingsAsync()).Validate();
        _features = (await settingsStore.GetFeatureToggleSettingsAsync()).Validate();
        if (_app is null) await StartAsync(cancellationToken);
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        _settings = (await settingsStore.GetSelfOrderLanSettingsAsync()).Validate();
        _features = (await settingsStore.GetFeatureToggleSettingsAsync()).Validate();
        if ((!Enabled && !WaiterEnabled) || _app is not null) return;
        await _startGate.WaitAsync(cancellationToken);
        if (_app is not null) { _startGate.Release(); return; }
        _settings = (await settingsStore.GetSelfOrderLanSettingsAsync()).Validate();
        _features = (await settingsStore.GetFeatureToggleSettingsAsync()).Validate();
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
            context.Response.Headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; font-src 'self' data:; base-uri 'none'; frame-ancestors 'none'";
            await next();
        });
        app.Use(async (context, next) =>
        {
            var waiterRequest = context.Request.Path.StartsWithSegments("/waiter")
                || context.Request.Path.StartsWithSegments("/api/waiter");
            if (waiterRequest && !WaiterEnabled)
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                await context.Response.WriteAsJsonAsync(new { error = "Thiết bị phục vụ không khả dụng." });
                return;
            }
            var selfOrderRequest = context.Request.Path.StartsWithSegments("/order")
                || context.Request.Path.StartsWithSegments("/api/self-order");
            if (selfOrderRequest && !Enabled)
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
                if (context.Request.Path.StartsWithSegments("/order"))
                {
                    context.Response.ContentType = "text/html; charset=utf-8";
                    await context.Response.WriteAsync("<!doctype html><html lang=\"vi\"><meta charset=\"utf-8\"><title>Không thể gọi món</title><p role=\"alert\">QR tự gọi món đang tắt.</p></html>");
                }
                else await context.Response.WriteAsJsonAsync(new { error = "QR tự gọi món đang tắt." });
                return;
            }
            await next();
        });
        app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
        app.MapGet("/assets/{**file}", (string file) => StaticAsset(file));
        app.MapGet("/_content/Unpoly.Blazor/unpoly.min.js", () => StaticAsset(Path.Combine("_content", "Unpoly.Blazor", "unpoly.min.js")));
        app.MapGet("/waiter", async (CancellationToken ct) =>
        {
            await using var renderer = new HtmlRenderer(app.Services, app.Services.GetRequiredService<ILoggerFactory>());
            var html = await renderer.Dispatcher.InvokeAsync(async () =>
            {
                var output = await renderer.RenderComponentAsync<WaiterOrderPage>();
                return output.ToHtmlString();
            });
            return Results.Content(html, "text/html; charset=utf-8");
        });
        app.MapPost("/api/waiter/pair", async (HttpContext context, WaiterPairRequest request, CancellationToken ct) =>
        {
            var key = $"waiter-pair:{context.Connection.RemoteIpAddress}:{request.Username?.Trim().ToUpperInvariant()}";
            if (!Permit(key, DateTimeOffset.UtcNow)) return Results.Json(new { error = "Thông tin đăng nhập hoặc mã ghép nối không hợp lệ." }, statusCode: 429);
            try
            {
                var issued = await waiter.PairAsync(request.Code ?? "", request.Username ?? "", request.Password ?? "", request.DeviceName ?? "", ct);
                return Results.Ok(new { issued.Token, device = new { issued.Device.Id, issued.Device.Name,
                    issued.Device.UserDisplayName, issued.Device.PairedAt } });
            }
            catch (UnauthorizedAccessException ex) { return Results.Json(new { error = ex.Message }, statusCode: 401); }
        });
        app.MapPost("/api/waiter/pair-qr", async (HttpContext context, WaiterPairRequest request, CancellationToken ct) =>
        {
            var key = $"waiter-pair-qr:{context.Connection.RemoteIpAddress}";
            if (!Permit(key, DateTimeOffset.UtcNow)) return Results.Json(new { error = "QR ghép nối không hợp lệ hoặc đã được dùng." }, statusCode: 429);
            try
            {
                var issued = await waiter.PairWithQrAsync(request.Code ?? "", request.DeviceName ?? "", ct);
                return Results.Ok(new { issued.Token, device = new { issued.Device.Id, issued.Device.Name,
                    issued.Device.UserDisplayName, issued.Device.PairedAt } });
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
        app.MapGet("/order/{token}", async (string token, CancellationToken ct) =>
        {
            try
            {
                var menu = await service.MenuAsync(token, MauiProgram.ShopName, ct);
                await using var renderer = new HtmlRenderer(app.Services, app.Services.GetRequiredService<ILoggerFactory>());
                var html = await renderer.Dispatcher.InvokeAsync(async () =>
                {
                    var output = await renderer.RenderComponentAsync<GuestOrderPage>(ParameterView.FromDictionary(
                        new Dictionary<string, object?> { [nameof(GuestOrderPage.MenuData)] = menu }));
                    return output.ToHtmlString();
                });
                return Results.Content(html, "text/html; charset=utf-8");
            }
            catch (InvalidOperationException ex)
            {
                return Results.Content("<!doctype html><html lang=\"vi\"><meta charset=\"utf-8\"><title>Không thể gọi món</title><p role=\"alert\">"
                    + HtmlEncoder.Default.Encode(ex.Message) + "</p></html>", "text/html; charset=utf-8", statusCode: 400);
            }
        });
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

    private SelfOrderLanSettings EffectiveSettings()
    {
        var settings = _settings;
        var envPort = int.TryParse(Environment.GetEnvironmentVariable("POS_SELF_ORDER_PORT"), out var port) && port is >= 1024 and <= 65535 ? port : settings.Port;
        var envUrl = Environment.GetEnvironmentVariable("POS_SELF_ORDER_PUBLIC_URL");
        if (!string.IsNullOrWhiteSpace(envUrl) || Environment.GetEnvironmentVariable("POS_SELF_ORDER_PORT") is not null)
        {
            settings = settings with
            {
                Port = envPort,
                PublicUrl = string.IsNullOrWhiteSpace(envUrl) ? settings.PublicUrl : envUrl.Trim().TrimEnd('/'),
            };
        }
        return settings.Validate();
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

    private static IResult StaticAsset(string file)
    {
        // Only public UI assets, never arbitrary files from the application directory.
        var normalized = file.Replace('\\', '/');
        if (Path.IsPathRooted(file) || normalized.Contains("..", StringComparison.Ordinal)
            || !(normalized is "fonts.css" or "app.css" or "brand.css" or "compact.css" or "guest-order.js" or "waiter-order.js"
                || normalized.StartsWith("fonts/", StringComparison.Ordinal) && normalized.EndsWith(".woff2", StringComparison.Ordinal)
                || normalized == "_content/Unpoly.Blazor/unpoly.min.js")) return Results.NotFound();
        var path = Path.Combine(AppContext.BaseDirectory, "wwwroot", file);
        if (!File.Exists(path)) path = Path.Combine(AppContext.BaseDirectory, file);
        if (!File.Exists(path)) return Results.NotFound();
        var contentType = Path.GetExtension(file).ToLowerInvariant() switch
        {
            ".css" => "text/css; charset=utf-8",
            ".js" => "text/javascript; charset=utf-8",
            ".woff2" => "font/woff2",
            ".ttf" => "font/ttf",
            _ => "application/octet-stream"
        };
        return Results.File(path, contentType);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is null) return;
        await _app.StopAsync();
        await _app.DisposeAsync();
        _app = null;
    }
}
