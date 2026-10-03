#if WINDOWS
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Hosting;
using Pos.Core;

[assembly: InternalsVisibleTo("Pos.App.Tests")]

namespace Pos.App;

/// <summary>
/// Internal TLS/actor transport probe. Deliberately NOT started by the POS app, advertised on
/// the LAN, or registered by MAUI. It can explicitly mount one narrow idempotent
/// mark-clean test command. A real server still needs certificate enrolment, operational
/// migrations/retention, full checkout-to-cleaning E2E and platform client adapters.
/// </summary>
internal sealed class LanApiTransportProbe(
    LanSessionRegistry sessions, IDiningTableStore? tables = null,
    Func<CancellationToken, Task<LicenseStatus>>? currentLicense = null,
    ILanTableCommandStore? tableCommands = null,
    IProductStore? products = null, IOpenBillStore? openBills = null,
    ILanBillLockStore? billLocks = null, ILanBillEditStore? billEdits = null,
    ILanPlainBillCreateStore? plainBillCreates = null) : IAsyncDisposable
{
    private WebApplication? _app;
    private int _revisionWaits;
    private readonly object _rateGate = new();
    private readonly Dictionary<IPAddress, (DateTimeOffset Window, int Count)> _loginAttempts = new();
    public Uri? BaseAddress { get; private set; }

    public async Task StartLoopbackAsync(X509Certificate2 certificate, CancellationToken cancellationToken = default)
    {
        if (_app is not null) throw new InvalidOperationException("Transport already started.");
        if (!certificate.HasPrivateKey || DateTimeOffset.UtcNow < certificate.NotBefore ||
            DateTimeOffset.UtcNow >= certificate.NotAfter)
            throw new InvalidOperationException("A currently valid TLS certificate with a private key is required.");
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxRequestBodySize = 4096;
            options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(https =>
            {
                https.ServerCertificate = certificate;
                https.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
            }));
        });
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            context.Response.Headers.XContentTypeOptions = "nosniff";
            if (!context.Request.IsHttps || context.Connection.RemoteIpAddress is not { } address || !IPAddress.IsLoopback(address))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
            await next();
        });
        app.MapGet("/api/v1/health", () => Results.Ok(new LanHealthResponse("ready", LanProtocol.Version)));
        app.MapPost("/api/v1/login", async (HttpContext context, LanLoginRequest request) =>
        {
            if (!Permit(context.Connection.RemoteIpAddress!)) return Results.StatusCode(429);
            var token = await sessions.LoginAsync(request.Username ?? "", request.Password ?? "");
            return token is null ? Results.Unauthorized() : Results.Ok(new LanLoginResponse(token));
        });
        app.MapGet("/api/v1/session", async (HttpContext context) =>
        {
            var session = await sessions.CurrentAsync(Bearer(context));
            return session is null ? Results.Unauthorized() : Results.Ok(session);
        });
        if (currentLicense is not null)
            app.MapGet("/api/v1/license", async (HttpContext context) =>
            {
                var session = await sessions.CurrentAsync(Bearer(context));
                if (session is null) return Results.Unauthorized();
                return Results.Ok(await currentLicense(context.RequestAborted));
            });
        app.MapGet("/api/v1/me", async (HttpContext context) =>
        {
            var actor = await sessions.AuthorizeAsync(Bearer(context), PosPermission.SalesAccess);
            return actor is null ? Results.Unauthorized() : Results.Ok(actor);
        });
        app.MapPost("/api/v1/logout", (HttpContext context) =>
        {
            sessions.Revoke(Bearer(context));
            return Results.NoContent();
        });

        async Task<(IResult? Denial, LanActor? Actor)> AuthorizeBusinessAsync(HttpContext context,
            PosPermission permission, bool requireOpenShift = true)
        {
            var token = Bearer(context);
            var session = await sessions.CurrentAsync(token);
            if (session is null) return (Results.Unauthorized(), null);
            if (!session.Permissions.Contains(permission))
            {
                sessions.Revoke(token);
                return (Results.Unauthorized(), null);
            }
            if (requireOpenShift && !session.HasOpenShift)
                return (Results.StatusCode(StatusCodes.Status403Forbidden), null);
            return (null, new LanActor(session.UserId, session.DisplayName, session.WorkSessionId));
        }
        // Mounted only when BOTH server-owned dependencies are supplied. No client-supplied
        // actor, entitlement, archived selector, raw entity or order code crosses this boundary.
        if (tables is not null && currentLicense is not null)
            app.MapGet("/api/v1/tables", async (HttpContext context) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales) ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Tables))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var areas = await tables.AreasAsync();
                var activeTables = await tables.TablesAsync();
                var visibleAreas = areas.Where(area => !area.IsArchived)
                    .Select(area => new LanAreaSummary(area.Id, area.Name, area.SortOrder)).ToArray();
                var visibleTables = activeTables.Where(table => !table.IsArchived && visibleAreas.Any(area => area.Id == table.AreaId))
                    .Select(table => new LanTableSummary(table.Id, table.AreaId, table.Name, table.Status, table.Seats,
                        table.UpdatedAt?.ToString("O") ?? ""))
                    .ToArray();
                return Results.Ok(new LanTablesSnapshot(visibleAreas, visibleTables));
            });
        // Current pinned `TablesAsync` is a projection of the v2 workspace snapshot. Keep the
        // probe's authorization/redaction guard identical and expose only the tables part.
        if (tables is not null && currentLicense is not null)
            app.MapGet("/api/v2/workspace/snapshot", async (HttpContext context) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales) ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Tables))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var areas = (await tables.AreasAsync()).Where(area => !area.IsArchived)
                    .Select(area => new LanAreaSummary(area.Id, area.Name, area.SortOrder)).ToArray();
                var visibleTables = (await tables.TablesAsync())
                    .Where(table => !table.IsArchived && areas.Any(area => area.Id == table.AreaId))
                    .Select(table => new LanTableSummary(table.Id, table.AreaId, table.Name, table.Status, table.Seats,
                        table.UpdatedAt?.ToString("O") ?? "")).ToArray();
                return Results.Ok(new LanWorkspaceSnapshot(LanProtocol.Version, 1, null, 0, DateTimeOffset.UtcNow,
                    new LanWorkspaceCapabilities([], [], [], 64, 0, true, [], true, true, actor!.WorkSessionId is not null),
                    new LanMenuSnapshot([]), new LanTablesSnapshot(areas, visibleTables), [], []));
            });
        // A display-only menu is never an authority for bill prices. Future writes must
        // read current server products, pricing, role, shift and licence again.
        if (products is not null && currentLicense is not null)
            app.MapGet("/api/v1/menu", async (HttpContext context) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var sellable = await products.SellableAsync();
                return Results.Ok(new LanMenuSnapshot(sellable.Where(item => item.IsAvailable && !item.IsArchived)
                    .Select(item => new LanMenuItem(item.Id, item.Name, item.Price, item.Category, item.CategoryId))
                    .ToArray()));
            });
        // Discovery only: never expose cart snapshots, customer data or payment details.
        if (openBills is not null && currentLicense is not null)
            app.MapGet("/api/v1/bills/active", async (HttpContext context) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var bills = await openBills.ActiveAsync();
                return Results.Ok(new LanActiveBillsSnapshot(bills.Select(bill =>
                    new LanBillSummary(bill.Id, bill.OrderCode, bill.Revision, bill.State)).ToArray()));
            });
        if (openBills is not null && currentLicense is not null)
            app.MapGet("/api/v1/bills/detail", async (HttpContext context, string id) =>
            {
                if (string.IsNullOrWhiteSpace(id) || id.Length > 128) return Results.BadRequest();
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var bill = await openBills.FindAsync(id);
                if (bill is null || bill.State is not (OpenBillState.Open or OpenBillState.PaymentInProgress))
                    return Results.NotFound();
                var cart = bill.RestoreCart();
                return Results.Ok(new LanBillDetail(new LanBillSummary(bill.Id, bill.OrderCode, bill.Revision, bill.State),
                    LanBillLine.FromCart(cart)));
            });
        // Bounded revision wait catches commits made by every local bill writer, even another
        // SQLite connection. A reconnecting client sends its last observed revision; it never
        // treats a timeout or a notification as proof that its own command committed.
        if (openBills is not null && currentLicense is not null)
            app.MapGet("/api/v1/bills/revision", async (HttpContext context, string id, int afterRevision) =>
            {
                if (string.IsNullOrWhiteSpace(id) || id.Length > 128 || afterRevision < 0)
                    return Results.BadRequest();
                if (Interlocked.Increment(ref _revisionWaits) > 64)
                {
                    Interlocked.Decrement(ref _revisionWaits);
                    return Results.StatusCode(StatusCodes.Status429TooManyRequests);
                }
                try
                {
                    var deadline = DateTimeOffset.UtcNow.AddSeconds(8);
                    do
                    {
                    var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                    if (denial is not null) return denial;
                    var license = await currentLicense(context.RequestAborted);
                    if (!license.CanStartSale ||
                        !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales))
                        return Results.StatusCode(StatusCodes.Status403Forbidden);
                    var bill = await openBills.FindAsync(id);
                    if (bill is null) return Results.NotFound();
                    if (bill.Revision > afterRevision)
                        return Results.Ok(new LanBillRevision(bill.Id, bill.Revision, bill.State));
                    if (DateTimeOffset.UtcNow >= deadline) return Results.NoContent();
                        await Task.Delay(150, context.RequestAborted);
                    } while (true);
                }
                finally { Interlocked.Decrement(ref _revisionWaits); }
            });
        // Test-only narrow bill creation. Require a fresh actor, shift, Sales AND Tables
        // entitlement for both mutation and original-intent lookup, even after commit.
        if (plainBillCreates is not null && currentLicense is not null)
        {
            async Task<(IResult? Denial, LanActor? Actor)> AllowedPlainBillActor(HttpContext context)
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (denial is not null) return (denial, null);
                var license = await currentLicense(context.RequestAborted);
                return license.CanStartSale &&
                    SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales) &&
                    SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Tables)
                    ? (null, actor) : (Results.StatusCode(StatusCodes.Status403Forbidden), null);
            }
            app.MapPost("/api/v1/bills/plain", async (HttpContext context, LanCreatePlainBillCommand command) =>
            {
                var (denial, actor) = await AllowedPlainBillActor(context);
                if (denial is not null) return denial;
                var result = await plainBillCreates.CreatePlainBillAsync(command, actor!.UserId, actor.WorkSessionId!);
                return result.Outcome switch
                {
                    LanCreateBillOutcome.Invalid => Results.BadRequest(),
                    LanCreateBillOutcome.Conflict => Results.Conflict(result),
                    _ => Results.Ok(result)
                };
            });
            app.MapPost("/api/v1/bills/plain/receipt", async (HttpContext context, LanCreatePlainBillCommand command) =>
            {
                var (denial, actor) = await AllowedPlainBillActor(context);
                if (denial is not null) return denial;
                var receipt = await plainBillCreates.FindCommittedPlainBillAsync(command, actor!.UserId, actor.WorkSessionId!);
                return receipt is null ? Results.NotFound() : Results.Ok(receipt);
            });
        }
        if (billEdits is not null && currentLicense is not null)
        {
            app.MapPost("/api/v1/bills/quantity", async (HttpContext context, LanChangeBillQuantityCommand command) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var result = await billEdits.ChangeQuantityAsync(command, actor!.UserId, actor.WorkSessionId!);
                return result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => Results.BadRequest(),
                    LanBillEditOutcome.Missing => Results.NotFound(),
                    LanBillEditOutcome.Conflict => Results.Conflict(result),
                    _ => Results.Ok(result)
                };
            });
            app.MapGet("/api/v1/bills/quantity/{commandId:guid}", async (HttpContext context, Guid commandId) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var receipt = await billEdits.FindQuantityReceiptAsync(commandId, actor!.UserId, actor.WorkSessionId!);
                return receipt is null ? Results.NotFound() : Results.Ok(receipt);
            });
        }
        if (billLocks is not null && currentLicense is not null)
        {
            app.MapPost("/api/v1/bills/lock", async (HttpContext context, LanLockBillCommand command) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var result = await billLocks.LockAsync(command, actor!.UserId, actor.WorkSessionId!);
                return result.Outcome switch
                {
                    LanBillLockOutcome.Invalid => Results.BadRequest(),
                    LanBillLockOutcome.Missing => Results.NotFound(),
                    LanBillLockOutcome.Conflict => Results.Conflict(result),
                    _ => Results.Ok(result)
                };
            });
            app.MapGet("/api/v1/bills/lock/{commandId:guid}", async (HttpContext context, Guid commandId) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var receipt = await billLocks.FindCommittedAsync(commandId, actor!.UserId, actor.WorkSessionId!);
                return receipt is null ? Results.NotFound() : Results.Ok(receipt);
            });
        }
        // Explicitly mounted test probe only. Authorization and signed entitlement are rechecked
        // even for a replay; the ledger and table state commit in one SQLite transaction.
        if (tables is not null && currentLicense is not null && tableCommands is not null)
            app.MapPost("/api/v1/tables/mark-clean", async (HttpContext context, LanCleanTableCommand command) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.DiningManage);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales) ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Tables))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var result = await tableCommands.MarkCleanAsync(command, actor!.UserId, actor.WorkSessionId!);
                return result.Outcome switch
                {
                    LanCommandOutcome.Invalid => Results.BadRequest(),
                    LanCommandOutcome.Missing => Results.NotFound(),
                    LanCommandOutcome.Conflict => Results.Conflict(result),
                    _ => Results.Ok(result)
                };
            });
        if (tables is not null && currentLicense is not null && tableCommands is not null)
            app.MapGet("/api/v1/tables/mark-clean/{commandId:guid}", async (HttpContext context, Guid commandId) =>
            {
                var (denial, actor) = await AuthorizeBusinessAsync(context, PosPermission.DiningManage);
                if (denial is not null) return denial;
                var license = await currentLicense(context.RequestAborted);
                if (!license.CanStartSale ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Sales) ||
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Tables))
                    return Results.StatusCode(StatusCodes.Status403Forbidden);
                var receipt = await tableCommands.FindCommittedAsync(commandId, actor!.UserId, actor.WorkSessionId!);
                return receipt is null ? Results.NotFound() : Results.Ok(receipt);
            });
        try
        {
            await app.StartAsync(cancellationToken);
            _app = app;
            BaseAddress = new Uri(app.Urls.Single());
        }
        catch { await app.DisposeAsync(); throw; }
    }

    private bool Permit(IPAddress address)
    {
        lock (_rateGate)
        {
            var now = DateTimeOffset.UtcNow;
            if (_loginAttempts.Count >= 256)
                foreach (var key in _loginAttempts.Where(x => now - x.Value.Window >= TimeSpan.FromMinutes(1))
                             .Select(x => x.Key).ToArray()) _loginAttempts.Remove(key);
            if (!_loginAttempts.TryGetValue(address, out var state) || now - state.Window >= TimeSpan.FromMinutes(1))
            {
                if (_loginAttempts.Count >= 256 && !_loginAttempts.ContainsKey(address)) return false;
                state = (now, 0);
            }
            _loginAttempts[address] = (state.Window, state.Count + 1);
            return state.Count < 10;
        }
    }

    private static string? Bearer(HttpContext context)
    {
        var header = context.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) && header.Length == 50
            ? header[7..] : null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null) { await _app.DisposeAsync(); _app = null; BaseAddress = null; }
    }
}

internal sealed record LanLoginRequest(string? Username, string? Password);
internal sealed record LanLoginResponse(string Token);
#endif
