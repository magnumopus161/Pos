using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.RateLimiting;
using Pos.Cloud.Components;
using Pos.Core;
using Pos.Data;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 65_536);
var dataDirectory = Environment.GetEnvironmentVariable("POS_CLOUD_DATA_DIR")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Pos.Cloud");
Directory.CreateDirectory(dataDirectory);
builder.Services.AddSingleton(new SqliteCloudProjectionStore(Path.Combine(dataDirectory, "cloud.db3")));
builder.Services.AddRazorComponents();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.LoginPath = "/login";
    options.Cookie.Name = "pos-cloud-owner";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
});
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery();
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("login", context => FixedWindow(context, 5));
    options.AddPolicy("ingest", context => FixedWindow(context, 120));
});

var app = builder.Build();
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/error"); app.UseHsts(); }
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/health", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
app.MapPost("/auth/login", async (HttpContext context, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(context);
    var form = await context.Request.ReadFormAsync();
    var username = form["username"].ToString();
    var password = form["password"].ToString();
    var expectedUsername = Environment.GetEnvironmentVariable("POS_CLOUD_DASHBOARD_USERNAME");
    var expectedPassword = Environment.GetEnvironmentVariable("POS_CLOUD_DASHBOARD_PASSWORD");
    var returnUrl = form["returnUrl"].ToString();
    if (string.IsNullOrWhiteSpace(expectedUsername) || string.IsNullOrWhiteSpace(expectedPassword) ||
        !FixedEquals(expectedUsername, username) || !FixedEquals(expectedPassword, password))
        return Results.Redirect("/login?error=invalid&returnUrl=" + Uri.EscapeDataString(returnUrl));
    var identity = new ClaimsIdentity([new(ClaimTypes.NameIdentifier, expectedUsername), new(ClaimTypes.Name, expectedUsername)], CookieAuthenticationDefaults.AuthenticationScheme);
    await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    var destination = returnUrl.StartsWith('/') && !returnUrl.StartsWith("//") && !returnUrl.StartsWith("/\\") ? returnUrl : "/";
    return Results.Redirect(destination);
}).RequireRateLimiting("login").AllowAnonymous();
app.MapPost("/logout", async (HttpContext context, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(context);
    await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Redirect("/login");
}).RequireAuthorization();
app.MapPost("/api/v1/snapshots", async (HttpRequest request, SqliteCloudProjectionStore store) =>
{
    if (!TryHeader(request, "X-Pos-Store", out var storeId) ||
        !TryHeader(request, "X-Pos-Timestamp", out var timestampText) ||
        !TryHeader(request, "X-Pos-Nonce", out var nonce) ||
        !TryHeader(request, "X-Pos-Signature", out var signature) ||
        !long.TryParse(timestampText, out var timestamp) ||
        !Regex.IsMatch(storeId, "^[A-Za-z0-9][A-Za-z0-9._-]{2,63}$") ||
        !Regex.IsMatch(nonce, "^[a-f0-9]{32}$")) return Results.Unauthorized();
    var now = DateTimeOffset.UtcNow;
    if (Math.Abs(now.ToUnixTimeSeconds() - timestamp) > 300) return Results.Unauthorized();
    var secret = ResolveStoreSecret(storeId);
    if (string.IsNullOrWhiteSpace(secret)) return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
    if (request.ContentLength is > 65_536) return Results.BadRequest(new { error = "payload_too_large" });
    using var memory = new MemoryStream();
    await request.Body.CopyToAsync(memory);
    if (memory.Length > 65_536) return Results.BadRequest(new { error = "payload_too_large" });
    var body = memory.ToArray();
    if (!CloudSyncSignature.Verify(secret, timestamp, nonce, body, signature)) return Results.Unauthorized();
    if (!await store.TryUseNonceAsync(storeId, nonce, now.AddMinutes(5))) return Results.Unauthorized();
    CloudSyncEnvelope? envelope;
    try { envelope = JsonSerializer.Deserialize<CloudSyncEnvelope>(body, CloudSyncJson.Options); }
    catch (JsonException) { return Results.BadRequest(new { error = "invalid_payload" }); }
    if (envelope is null || envelope.Payload is null || envelope.StoreId != storeId || envelope.Sequence < 1 || envelope.SchemaVersion != 1 || envelope.EventId.Length is < 16 or > 64)
        return Results.BadRequest(new { error = "invalid_envelope" });
    try
    {
        var result = await store.ApplyAsync(envelope, now);
        return Results.Ok(new { accepted = true, duplicate = result.Duplicate, applied = result.Applied });
    }
    catch (InvalidOperationException) { return Results.BadRequest(new { error = "invalid_snapshot" }); }
}).RequireRateLimiting("ingest").AllowAnonymous();

app.MapRazorComponents<App>();
app.Run();

static RateLimitPartition<string> FixedWindow(HttpContext context, int permitLimit) =>
    RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
    {
        PermitLimit = permitLimit,
        Window = TimeSpan.FromMinutes(1),
        QueueLimit = 0,
        AutoReplenishment = true
    });

static bool TryHeader(HttpRequest request, string name, out string value)
{
    value = request.Headers[name].ToString();
    return !string.IsNullOrWhiteSpace(value) && value.Length <= 256;
}

static string? ResolveStoreSecret(string storeId)
{
    try
    {
        var json = Environment.GetEnvironmentVariable("POS_CLOUD_STORE_SECRETS_JSON");
        if (string.IsNullOrWhiteSpace(json)) return null;
        var stores = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
        return stores is not null && stores.TryGetValue(storeId, out var secret) && !string.IsNullOrWhiteSpace(secret) ? secret : null;
    }
    catch (JsonException) { return null; }
}

static bool FixedEquals(string expected, string supplied)
{
    var a = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(expected));
    var b = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(supplied));
    return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(a, b);
}

public partial class Program { }
