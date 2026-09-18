using Pos.Portal.Web;
using Pos.Portal.Web.Components;

// The Pos licence website stays one small project on purpose: public information pages, the published
// price list, the purchase flow and the two machine endpoints that a payment provider needs. It holds an
// orders database with buyer contact and payment state only — never POS sales data, never a store database.
var builder = WebApplication.CreateBuilder(args);

var options = PortalOptions.FromEnvironment();
builder.Services.AddSingleton(options);
builder.Services.AddSingleton<PortalOrderStore>();
builder.Services.AddSingleton(sp => new PortalLicenseSigner(sp.GetRequiredService<PortalOptions>()));
builder.Services.AddSingleton<PortalCheckoutService>();
builder.Services.AddSingleton<ManualTransferPaymentGateway>();
builder.Services.AddHttpClient<PayOsPaymentGateway>();
builder.Services.AddSingleton<IPortalPaymentGateway>(sp => sp.GetRequiredService<ManualTransferPaymentGateway>());
builder.Services.AddSingleton<IPortalPaymentGateway>(sp => sp.GetRequiredService<PayOsPaymentGateway>());

builder.Services.AddRazorComponents();
// Razor component forms require antiforgery middleware even on a site with no accounts.
builder.Services.AddAntiforgery();

var app = builder.Build();

if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/error"); app.UseHsts(); }
app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseAntiforgery();

app.MapGet("/health/live", () => Results.Ok(new { status = "healthy" }));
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
