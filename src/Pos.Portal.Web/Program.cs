using Pos.Portal.Web;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

// The Pos licence website stays one small project on purpose: public information pages, the published
// price list, the purchase flow and the two machine endpoints that a payment provider needs. Pages are
// plain HTML with a tiny server-side placeholder step, so the site has no component library, no client
// framework and no asset build step. It holds an orders database with buyer contact and payment state
// only — never POS sales data, never a store database.
var builder = WebApplication.CreateBuilder(args);

var options = PortalOptions.FromEnvironment();
builder.Services.AddSingleton(options);
// Validate the entire price schedule before serving pages or accepting payments.
builder.Services.AddSingleton(new PortalSubscriptionPriceSchedule(builder.Configuration));
builder.Services.AddSingleton(new PortalImplementationPriceSchedule(builder.Configuration));
builder.Services.AddSingleton(new PortalHtml(builder.Environment.ContentRootPath));
builder.Services.AddSingleton<PortalOrderStore>();
builder.Services.AddSingleton<PortalAccountStore>();
builder.Services.AddSingleton<PortalReleaseStore>();
builder.Services.AddSingleton<IPortalVerificationMail, PortalVerificationMail>();
builder.Services.Configure<FormOptions>(form =>
{
    form.MultipartBodyLengthLimit = PortalReleaseStore.MaxPackageBytes;
});
builder.Services.Configure<ForwardedHeadersOptions>(forwarded =>
{
    forwarded.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    forwarded.KnownIPNetworks.Clear();
    forwarded.KnownProxies.Clear();
});
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(cookie =>
{
    // `__Host-` requires Secure, so a plain-HTTP host must use another name.
    cookie.Cookie.Name = options.InsecureHttp ? "PosPortal" : "__Host-PosPortal";
    cookie.Cookie.SecurePolicy = options.InsecureHttp ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
    cookie.Cookie.HttpOnly = true;
    cookie.Cookie.SameSite = SameSiteMode.Lax;
    cookie.ExpireTimeSpan = TimeSpan.FromHours(8);
    cookie.SlidingExpiration = false;
    cookie.LoginPath = "/account";
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(limiter =>
{
    limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    limiter.AddPolicy("account-write", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});
builder.Services.AddDataProtection().PersistKeysToFileSystem(
    new DirectoryInfo(Path.Combine(options.ResolveDataDirectory(), "data-protection-keys")));
builder.Services.AddSingleton(sp => new PortalLicenseSigner(sp.GetRequiredService<PortalOptions>()));
builder.Services.AddSingleton<PortalCheckoutService>();
builder.Services.AddSingleton<ManualTransferPaymentGateway>();
builder.Services.AddHttpClient<PayOsPaymentGateway>();
builder.Services.AddSingleton<IPortalPaymentGateway>(sp => sp.GetRequiredService<ManualTransferPaymentGateway>());
builder.Services.AddSingleton<IPortalPaymentGateway>(sp => sp.GetRequiredService<PayOsPaymentGateway>());

// Plain HTML forms post server rendered antiforgery fields, so the middleware is still required.
builder.Services.AddAntiforgery();

var app = builder.Build();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/error"); if (!options.InsecureHttp) app.UseHsts(); }
if (!options.InsecureHttp) app.UseHttpsRedirection();
// Verification links contain one-time secrets in the URL: never forward them to third-party origins.
app.Use(async (context, next) =>
{
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    // No page runs script; inline style attributes are the only inline allowance.
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'none'; img-src 'self' data:; style-src 'self' 'unsafe-inline'; font-src 'self'; "
        + "form-action 'self'; base-uri 'self'; frame-ancestors 'none'";
    if (!context.Request.Path.StartsWithSegments("/releases"))
    {
        context.Response.Headers["Cache-Control"] = "no-store";
    }
    await next();
});
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/favicon.ico", () => Results.Redirect("/favicon.svg", permanent: true));
app.MapGet("/health/live", () => Results.Ok(new { status = "healthy" }));
// Retired public guide; preserve existing bookmarks without maintaining a second backup page.
app.MapGet("/guides/backup", () => Results.Redirect("/guides/install", permanent: true));
// Retired one-time checkout page; preserve bookmarks without maintaining another sales page.
app.MapGet("/portal", () => Results.Redirect("/pricing", permanent: true));
app.MapPortalEndpoints();
app.MapPortalPages();

// Configuration gaps are logged, not fatal: the marketing pages must stay up while the operator finishes
// setting up payment or the signing key, and the purchase step then explains what is missing.
var startupLogger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Pos.Portal.Web.Startup");
var signer = app.Services.GetRequiredService<PortalLicenseSigner>();
if (options.PurchaseBlockers().Count > 0)
    startupLogger.LogWarning("Licence purchase is not fully configured: {Blockers}", string.Join(" | ", options.PurchaseBlockers()));
else if (!signer.VerifyKeyPair())
    startupLogger.LogError("POS_LICENSE_PRIVATE_KEY_PEM does not match POS_LICENSE_PUBLIC_KEY_PEM; issued licences would not import.");
else
    startupLogger.LogInformation("Licence issuance ready (provider: {Provider}, public key: {PublicKey})",
        options.Provider, signer.PublicKeyPem.ReplaceLineEndings(" "));

app.Run();

public partial class Program;
