using System.Security.Claims;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Pos.Commercial.Contracts;
using Pos.Commercial.Infrastructure;
using Pos.Commercial.Infrastructure.IdentityAccess;
using Pos.Commercial.Infrastructure.Persistence;
using Pos.Commercial.Modules.IdentityAccess;
using Pos.Commercial.Modules.Platform;
using Pos.Commercial.Web.Components;

const string CookieScheme = "commercial-session";
const string OidcScheme = "commercial-oidc";

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("Commercial")
    ?? builder.Configuration["Commercial:Database"]
    ?? Environment.GetEnvironmentVariable("POS_COMMERCIAL_DATABASE")
    ?? throw new InvalidOperationException("Commercial PostgreSQL configuration is required.");
var oidc = builder.Configuration.GetSection("Commercial:Oidc").Get<OidcSettings>() ?? new();
oidc.Validate(builder.Environment);

builder.Services.AddCommercialInfrastructure(connectionString);
builder.Services.AddRazorComponents();
builder.Services.AddAntiforgery();
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();

var dataProtection = builder.Services.AddDataProtection().SetApplicationName("BeansAndBills.Commercial");
builder.Services.AddOptions<KeyManagementOptions>()
    .Configure<PostgresXmlRepository>((options, repository) => options.XmlRepository = repository);
if (!string.IsNullOrWhiteSpace(oidc.DataProtectionCertificatePath))
{
    var certificate = X509CertificateLoader.LoadPkcs12FromFile(
        oidc.DataProtectionCertificatePath,
        oidc.DataProtectionCertificatePassword,
        X509KeyStorageFlags.EphemeralKeySet);
    dataProtection.ProtectKeysWithCertificate(certificate);
}
else if (!builder.Environment.IsDevelopment() && !builder.Environment.IsEnvironment("Testing"))
{
    throw new InvalidOperationException("A Data Protection certificate is required outside Development/Testing.");
}

builder.Services.AddAuthentication(options =>
{
    options.DefaultScheme = CookieScheme;
    options.DefaultChallengeScheme = OidcScheme;
}).AddCookie(CookieScheme, options =>
{
    options.Cookie.Name = "__Host-bb-commercial";
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.Path = "/";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
}).AddOpenIdConnect(OidcScheme, options =>
{
    options.Authority = oidc.Authority;
    options.ClientId = oidc.ClientId;
    options.ClientSecret = oidc.ClientSecret;
    options.CallbackPath = "/signin-oidc";
    options.ResponseType = OpenIdConnectResponseType.Code;
    options.UsePkce = true;
    options.RequireHttpsMetadata = !builder.Environment.IsEnvironment("Testing");
    options.SaveTokens = true;
    options.MapInboundClaims = false;
    options.Scope.Clear();
    options.Scope.Add("openid");
    options.Scope.Add("profile");
    options.Scope.Add("email");
    options.Events = new OpenIdConnectEvents
    {
        OnRedirectToIdentityProvider = context =>
        {
            if (context.Properties.Items.TryGetValue("registration", out var registration) && registration == "true")
                context.ProtocolMessage.SetParameter("screen_hint", "signup");
            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            var principal = context.Principal;
            var verified = principal?.FindFirst("email_verified")?.Value;
            var command = new RegisterVerifiedIdentityCommand(
                context.SecurityToken.Issuer,
                principal?.FindFirst("sub")?.Value ?? string.Empty,
                principal?.FindFirst("email")?.Value ?? string.Empty,
                string.Equals(verified, "true", StringComparison.OrdinalIgnoreCase),
                new(context.HttpContext.TraceIdentifier));
            try
            {
                var handler = context.HttpContext.RequestServices.GetRequiredService<RegisterVerifiedIdentityHandler>();
                var result = await handler.HandleAsync(command, context.HttpContext.RequestAborted);
                var identity = (ClaimsIdentity?)principal?.Identity;
                identity?.AddClaim(new("bb_account_id", result.AccountId.ToString()));
            }
            catch (EmailVerificationRequiredException exception) { context.Fail(exception); }
            catch (InvalidExternalIdentityException exception) { context.Fail(exception); }
        },
        OnRemoteFailure = context =>
        {
            var category = IdentityFailureClassifier.Classify(context.Failure);
            var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("Commercial.IdentityAccess");
            logger.LogWarning("OIDC registration failed: {FailureCategory}; correlation {CorrelationId}", category, context.HttpContext.TraceIdentifier);
            var reason = category == IdentityFailureCategory.VerificationRequired ? "verification" : "invalid";
            context.Response.Redirect($"/account/registration-failed?reason={reason}&cid={Uri.EscapeDataString(context.HttpContext.TraceIdentifier)}");
            context.HandleResponse();
            return Task.CompletedTask;
        }
    };
});
builder.Services.AddOptions<CookieAuthenticationOptions>(CookieScheme)
    .Configure<PostgresTicketStore>((options, store) => options.SessionStore = store);

var app = builder.Build();
if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/error"); app.UseHsts(); }
app.Use(async (context, next) =>
{
    context.TraceIdentifier = CorrelationId.New().Value;
    context.Response.Headers["X-Correlation-ID"] = context.TraceIdentifier;
    await next();
});
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapGet("/health/live", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
app.MapGet("/health/ready", async (IDbContextFactory<CommercialDbContext> factory, CancellationToken ct) =>
{
    await using var db = await factory.CreateDbContextAsync(ct);
    return await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous();
app.MapPost("/account/register", async (HttpContext context, IAntiforgery antiforgery) =>
{
    await antiforgery.ValidateRequestAsync(context);
    var form = await context.Request.ReadFormAsync(context.RequestAborted);
    if (!SafeReturnIntent.TryNormalize(form["returnUrl"], out var destination))
        return Results.Problem(statusCode: 400, title: "Yêu cầu không hợp lệ.", detail: "Liên kết tiếp tục không được chấp nhận.",
            extensions: new Dictionary<string, object?> { ["code"] = CommercialProblemCodes.RegistrationInvalid, ["correlationId"] = context.TraceIdentifier });
    var properties = new AuthenticationProperties { RedirectUri = destination };
    properties.Items["registration"] = "true";
    return Results.Challenge(properties, [OidcScheme]);
}).WithOrder(-1).AllowAnonymous();
app.MapRazorComponents<App>();
app.Run();

public sealed class OidcSettings
{
    public string Authority { get; init; } = "";
    public string ClientId { get; init; } = "";
    public string ClientSecret { get; init; } = "";
    public string? DataProtectionCertificatePath { get; init; }
    public string? DataProtectionCertificatePassword { get; init; }

    public void Validate(IHostEnvironment environment)
    {
        if (!Uri.TryCreate(Authority, UriKind.Absolute, out var authority) ||
            (!environment.IsEnvironment("Testing") && authority.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(ClientId) || string.IsNullOrWhiteSpace(ClientSecret))
            throw new InvalidOperationException("Valid Commercial OIDC configuration is required.");
    }
}

public partial class Program;
