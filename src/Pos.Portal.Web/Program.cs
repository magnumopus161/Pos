using Pos.Portal.Web;
using Unpoly.Blazor;
using Pos.Portal.Web.Components;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

// The Pos licence website stays one small project on purpose: public information pages, the published
// price list, the purchase flow and the two machine endpoints that a payment provider needs. It holds an
// orders database with buyer contact and payment state only — never POS sales data, never a store database.
var builder = WebApplication.CreateBuilder(args);

var options = PortalOptions.FromEnvironment();
builder.Services.AddSingleton(options);
// Validate the entire price schedule before serving pages or accepting payments.
builder.Services.AddSingleton(new PortalSubscriptionPriceSchedule(builder.Configuration));
builder.Services.AddSingleton(new PortalImplementationPriceSchedule(builder.Configuration));
builder.Services.AddSingleton<PortalOrderStore>();
builder.Services.AddSingleton<PortalAccountStore>();
builder.Services.AddSingleton<IPortalVerificationMail, PortalVerificationMail>();
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(cookie =>
{
    cookie.Cookie.Name = "__Host-PosPortal";
    cookie.Cookie.SecurePolicy = CookieSecurePolicy.Always;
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

builder.Services.AddRazorComponents();
// Only explicitly marked, public GET links use fragment navigation. POST/account/admin,
// licence downloads and PayOS leave the page normally to preserve redirect/cookie semantics.
builder.Services.AddUnpoly(config => config.MainTargets = ["#main-content"]);
// Razor component forms require antiforgery middleware even on a site with no accounts.
builder.Services.AddAntiforgery();

var app = builder.Build();

if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/error"); app.UseHsts(); }
app.UseHttpsRedirection();
// Verification links contain one-time secrets in the URL: never forward them to third-party origins.
app.Use(async (context, next) =>
{
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Cache-Control"] = "no-store";
    await next();
});
app.UseStaticFiles();
// Linked theme assets from Pos.App are static web assets, not physical files in this project's wwwroot.
app.MapStaticAssets();
app.UseUnpoly();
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
app.MapRazorComponents<App>();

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
