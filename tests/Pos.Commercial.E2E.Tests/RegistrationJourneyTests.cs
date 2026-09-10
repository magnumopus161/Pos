using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Deque.AxeCore.Playwright;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Microsoft.Playwright;
using Pos.Commercial.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Pos.Commercial.E2E.Tests;

public sealed class RegistrationJourneyTests
{
    [Fact]
    public async Task Registration_matrix_and_accessibility_contract_pass_in_a_real_browser()
    {
        await using var environment = await CommercialEnvironment.StartAsync();
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });

        await VerifiedRegistrationIsIdempotentAndReplaySafe(browser, environment);
        await UnverifiedAndProviderFailuresCreateNoSession(browser, environment);
        await UnsafeReturnIntentIsRejected(browser, environment);
        await ResponsiveAccessibleStates(browser, environment);

        var logs = environment.ProcessLog;
        Assert.DoesNotContain(environment.Issuer.LastCode ?? "code-secret", logs, StringComparison.Ordinal);
        Assert.DoesNotContain("owner@example.vn", logs, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("id_token", logs, StringComparison.OrdinalIgnoreCase);
    }

    private static async Task VerifiedRegistrationIsIdempotentAndReplaySafe(IBrowser browser, CommercialEnvironment environment)
    {
        await using var context = await browser.NewContextAsync(new() { ViewportSize = new() { Width = 390, Height = 844 } });
        var page = await context.NewPageAsync();
        await page.GotoAsync(environment.AppUrl + "/account/register?returnUrl=%2Ffit%2Fresume");
        var action = page.GetByRole(AriaRole.Button, new() { Name = "Tiếp tục đăng ký an toàn" });
        await action.FocusAsync();
        Assert.True(await action.EvaluateAsync<bool>("element => element === document.activeElement"));
        await page.Keyboard.PressAsync("Enter");
        await page.WaitForURLAsync("**/fit/resume");
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Tiếp tục hành trình" })).ToBeVisibleAsync();

        var cookie = Assert.Single(await context.CookiesAsync(), x => x.Name == "__Host-bb-commercial");
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal(SameSiteAttribute.Lax, cookie.SameSite);
        Assert.DoesNotContain("owner", cookie.Value, StringComparison.OrdinalIgnoreCase);

        await using (var db = environment.CreateDb())
        {
            Assert.Equal(1, await db.CustomerAccounts.CountAsync());
            Assert.Equal(1, await db.FederatedIdentityLinks.CountAsync());
            Assert.Equal(1, await db.ServerSessions.CountAsync());
        }

        var callback = Assert.IsType<string>(environment.Issuer.LastCallback);
        await page.GotoAsync(callback);
        await page.WaitForURLAsync("**/account/registration-failed**");
        await Assertions.Expect(page.GetByText("Không có phiên đăng nhập nào được tạo")).ToBeVisibleAsync();
        await using var afterReplay = environment.CreateDb();
        Assert.Equal(1, await afterReplay.CustomerAccounts.CountAsync());
        Assert.Equal(1, await afterReplay.FederatedIdentityLinks.CountAsync());
    }

    private static async Task UnverifiedAndProviderFailuresCreateNoSession(IBrowser browser, CommercialEnvironment environment)
    {
        foreach (var scenario in new[] { FakeOidcMode.Unverified, FakeOidcMode.ProviderFailure })
        {
            environment.Issuer.Mode = scenario;
            await using var context = await browser.NewContextAsync();
            var page = await context.NewPageAsync();
            await page.GotoAsync(environment.AppUrl + "/account/register?returnUrl=%2Ftrial");
            await page.GetByRole(AriaRole.Button, new() { Name = "Tiếp tục đăng ký an toàn" }).ClickAsync();
            await page.WaitForURLAsync("**/account/registration-failed**");
            await Assertions.Expect(page.GetByText("Không có phiên đăng nhập nào được tạo")).ToBeVisibleAsync();
            Assert.DoesNotContain((await context.CookiesAsync()), x => x.Name == "__Host-bb-commercial");
        }
        environment.Issuer.Mode = FakeOidcMode.Verified;
        await using var db = environment.CreateDb();
        Assert.Equal(1, await db.CustomerAccounts.CountAsync());
    }

    private static async Task UnsafeReturnIntentIsRejected(IBrowser browser, CommercialEnvironment environment)
    {
        await using var context = await browser.NewContextAsync();
        var page = await context.NewPageAsync();
        var response = await page.GotoAsync(environment.AppUrl + "/account/register?returnUrl=https%3A%2F%2Fevil.example");
        Assert.Equal(200, response?.Status);
        var post = await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Button, new() { Name = "Tiếp tục đăng ký an toàn" }).ClickAsync(),
            response => response.Url.EndsWith("/account/register", StringComparison.Ordinal));
        Assert.Equal(400, post.Status);
        await Assertions.Expect(page.GetByText("identity.registration.invalid")).ToBeVisibleAsync();
    }

    private static async Task ResponsiveAccessibleStates(IBrowser browser, CommercialEnvironment environment)
    {
        foreach (var width in new[] { 320, 390, 1024, 1440 })
        {
            await using var context = await browser.NewContextAsync(new()
            {
                ViewportSize = new() { Width = width, Height = 900 },
                ReducedMotion = ReducedMotion.Reduce
            });
            var page = await context.NewPageAsync();
            await page.GotoAsync(environment.AppUrl + "/account/register");
            await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Tạo tài khoản" })).ToBeVisibleAsync();
            Assert.False(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth"));
            var axe = await page.RunAxe();
            Assert.DoesNotContain(axe.Violations, x => x.Impact is "critical" or "serious");
            if (width == 1024)
            {
                await page.EvaluateAsync("() => document.documentElement.style.zoom = '2'");
                Assert.False(await page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth > document.documentElement.clientWidth"));
            }
        }
    }
}

internal enum FakeOidcMode { Verified, Unverified, ProviderFailure }

internal sealed class FakeOidcIssuer : IAsyncDisposable
{
    private readonly RSA _rsa = RSA.Create(2048);
    private readonly ConcurrentDictionary<string, (string Nonce, string Challenge)> _codes = new();
    private WebApplication? _app;
    public string Url { get; }
    public FakeOidcMode Mode { get; set; }
    public string? LastCode { get; private set; }
    public string? LastCallback { get; private set; }

    public FakeOidcIssuer(int port) => Url = $"http://localhost:{port}";

    public async Task StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls(Url);
        _app = builder.Build();
        _app.MapGet("/.well-known/openid-configuration", () => Results.Json(new
        {
            issuer = Url, authorization_endpoint = Url + "/authorize", token_endpoint = Url + "/token",
            jwks_uri = Url + "/keys", response_types_supported = new[] { "code" },
            subject_types_supported = new[] { "public" }, id_token_signing_alg_values_supported = new[] { "RS256" },
            token_endpoint_auth_methods_supported = new[] { "client_secret_post", "client_secret_basic" }
        }));
        _app.MapGet("/keys", () =>
        {
            var parameters = _rsa.ExportParameters(false);
            return Results.Json(new { keys = new[] { new { kty = "RSA", use = "sig", kid = "e2e-key", alg = "RS256", n = Base64UrlEncoder.Encode(parameters.Modulus), e = Base64UrlEncoder.Encode(parameters.Exponent) } } });
        });
        _app.MapGet("/authorize", (HttpRequest request) =>
        {
            var redirect = request.Query["redirect_uri"].ToString();
            var state = request.Query["state"].ToString();
            if (Mode == FakeOidcMode.ProviderFailure)
            {
                LastCallback = $"{redirect}?error=server_error&state={Uri.EscapeDataString(state)}";
                return Results.Redirect(LastCallback);
            }
            var code = "code-secret-" + Guid.NewGuid().ToString("N");
            LastCode = code;
            _codes[code] = (request.Query["nonce"].ToString(), request.Query["code_challenge"].ToString());
            LastCallback = $"{redirect}?code={Uri.EscapeDataString(code)}&state={Uri.EscapeDataString(state)}";
            return Results.Redirect(LastCallback);
        });
        _app.MapPost("/token", async (HttpRequest request) =>
        {
            var form = await request.ReadFormAsync();
            var code = form["code"].ToString();
            if (!_codes.TryRemove(code, out var pending)) return Results.BadRequest(new { error = "invalid_grant" });
            var challenge = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(form["code_verifier"].ToString())));
            if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(challenge), Encoding.ASCII.GetBytes(pending.Challenge)))
                return Results.BadRequest(new { error = "invalid_grant" });
            var claims = new Dictionary<string, object>
            {
                ["sub"] = "customer-subject-1", ["email"] = "owner@example.vn",
                ["email_verified"] = Mode == FakeOidcMode.Verified, ["nonce"] = pending.Nonce
            };
            var token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                Issuer = Url, Audience = "commercial-e2e", Claims = claims,
                IssuedAt = DateTime.UtcNow, Expires = DateTime.UtcNow.AddMinutes(5),
                SigningCredentials = new(new RsaSecurityKey(_rsa) { KeyId = "e2e-key" }, SecurityAlgorithms.RsaSha256)
            });
            return Results.Json(new { access_token = "access-secret-e2e", token_type = "Bearer", expires_in = 300, id_token = token });
        });
        await _app.StartAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) await _app.DisposeAsync();
        _rsa.Dispose();
    }
}

internal sealed class CommercialEnvironment : IAsyncDisposable
{
    private readonly PostgreSqlContainer _postgres;
    private readonly Process _process;
    private readonly StringBuilder _processLog;
    public string AppUrl { get; }
    public FakeOidcIssuer Issuer { get; }
    public string ProcessLog => _processLog.ToString();
    private readonly DbContextOptions<CommercialDbContext> _options;

    private CommercialEnvironment(PostgreSqlContainer postgres, Process process, StringBuilder processLog,
        string appUrl, FakeOidcIssuer issuer, DbContextOptions<CommercialDbContext> options) =>
        (_postgres, _process, _processLog, AppUrl, Issuer, _options) = (postgres, process, processLog, appUrl, issuer, options);

    public static async Task<CommercialEnvironment> StartAsync()
    {
        var root = FindRoot();
        var postgres = new PostgreSqlBuilder("postgres:18.0-alpine").Build();
        await postgres.StartAsync();
        var options = new DbContextOptionsBuilder<CommercialDbContext>()
            .UseNpgsql(postgres.GetConnectionString(), x => x.MigrationsAssembly(typeof(CommercialDbContext).Assembly.FullName)).Options;
        await using (var db = new CommercialDbContext(options)) await db.Database.MigrateAsync();

        var issuer = new FakeOidcIssuer(FreePort());
        await issuer.StartAsync();
        var appUrl = $"http://localhost:{FreePort()}";
        var assembly = Path.Combine(root, "src", "Pos.Commercial.Web", "bin", "Release", "net10.0", "Pos.Commercial.Web.dll");
        var start = new ProcessStartInfo("dotnet", $"\"{assembly}\" --urls {appUrl}")
        {
            WorkingDirectory = root, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Testing";
        start.Environment["POS_COMMERCIAL_DATABASE"] = postgres.GetConnectionString();
        start.Environment["Commercial__Oidc__Authority"] = issuer.Url;
        start.Environment["Commercial__Oidc__ClientId"] = "commercial-e2e";
        start.Environment["Commercial__Oidc__ClientSecret"] = "client-secret-e2e";
        start.Environment["Logging__LogLevel__Default"] = "Warning";
        var processLog = new StringBuilder();
        var process = Process.Start(start) ?? throw new InvalidOperationException("Commercial Web did not start.");
        process.OutputDataReceived += (_, args) => { if (args.Data is not null) processLog.AppendLine(args.Data); };
        process.ErrorDataReceived += (_, args) => { if (args.Data is not null) processLog.AppendLine(args.Data); };
        process.BeginOutputReadLine(); process.BeginErrorReadLine();
        using var client = new HttpClient();
        var deadline = DateTimeOffset.UtcNow.AddSeconds(45);
        while (DateTimeOffset.UtcNow < deadline)
        {
            if (process.HasExited) throw new InvalidOperationException("Commercial Web exited: " + processLog);
            try { if ((await client.GetAsync(appUrl + "/health/ready")).IsSuccessStatusCode) break; } catch (HttpRequestException) { }
            await Task.Delay(200);
        }
        if (DateTimeOffset.UtcNow >= deadline) throw new TimeoutException("Commercial Web readiness timed out: " + processLog);
        return new(postgres, process, processLog, appUrl, issuer, options);
    }

    public CommercialDbContext CreateDb() => new(_options);

    public async ValueTask DisposeAsync()
    {
        if (!_process.HasExited) { _process.Kill(true); await _process.WaitForExitAsync(); }
        _process.Dispose();
        await Issuer.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private static int FreePort() { using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start(); return ((IPEndPoint)listener.LocalEndpoint).Port; }
    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
