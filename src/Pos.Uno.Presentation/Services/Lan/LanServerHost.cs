using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Pos.Core;
using WatsonWebserver;
using WatsonWebserver.Core;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.Uno.Services;

/// <summary>
/// Cross-platform HTTPS host for the immutable LAN Server build. The first production slice
/// deliberately exposes only session and licence reads; business routes are added only when
/// their transactional command contracts are registered.
/// </summary>
internal sealed partial class LanServerHost : IDisposable, ILanServerBootstrap
{
    private const string PasswordKey = "pos.lan.server-certificate-password.v1";
    private readonly LanSessionRegistry _sessions;
    private readonly ILicenseStatusSource _license;
    private readonly string _dataDirectory;
    private readonly IPAddress _address;
    private readonly int _port;
    private readonly IDiningTableStore? _tables;
    private readonly IProductStore? _products;
    private readonly IOpenBillStore? _openBills;
    private readonly ILanBillEventJournal? _billEvents;
    private readonly ILanWorkspaceSnapshotStore? _workspaceSnapshots;
    private readonly ILanWorkspaceEventJournal? _workspaceEvents;
    private readonly ILanPlainBillCreateStore? _plainBillCreates;
    private readonly ILanBillEditStore? _billEdits;
    private readonly ILanBillLockStore? _billLocks;
    private readonly ILanReleasePaymentStore? _releasePayments;
    private readonly ILanCashPaymentStore? _cashPayments;
    private readonly LanQrPaymentRecovery? _qrRecovery;
    private readonly ILanQrPaymentStore? _qrPayments;
    private readonly ILanTableCommandStore? _tableCommands;
    private readonly ILanTableReservationStore? _tableReservations;
    private readonly ILanSalesCatalogReader? _salesCatalog;
    private readonly ILanDraftBillStore? _draftBills;
    private readonly ILanCheckoutPreparationStore? _checkoutPreparation;
    private readonly ILanPreparedSettlementStore? _preparedSettlement;
    private readonly ILanPreparedDepositStore? _preparedDeposit;
    private readonly LanSessionQrCreation? _sessionQr;
    private readonly LanSessionQrSettlement? _sessionQrSettlement;
    private readonly IPosSecureStorage _secureStorage;
    private Webserver? _server;

    internal LanServerHost(
        LanSessionRegistry sessions,
        ILicenseStatusSource license,
        string dataDirectory,
        IEnumerable<string> arguments,
        IDiningTableStore? tables = null,
        IProductStore? products = null,
        IOpenBillStore? openBills = null,
        ILanBillEventJournal? billEvents = null,
        ILanPlainBillCreateStore? plainBillCreates = null,
        ILanBillEditStore? billEdits = null,
        ILanBillLockStore? billLocks = null,
        ILanCashPaymentStore? cashPayments = null,
        ILanTableCommandStore? tableCommands = null,
        ILanWorkspaceSnapshotStore? workspaceSnapshots = null,
        ILanWorkspaceEventJournal? workspaceEvents = null,
        ILanReleasePaymentStore? releasePayments = null,
        ILanTableReservationStore? tableReservations = null,
        LanQrPaymentRecovery? qrRecovery = null,
        ILanQrPaymentStore? qrPayments = null,
        ILanSalesCatalogReader? salesCatalog = null,
        ILanDraftBillStore? draftBills = null,
        ILanCheckoutPreparationStore? checkoutPreparation = null,
        ILanPreparedSettlementStore? preparedSettlement = null,
        ILanPreparedDepositStore? preparedDeposit = null,
        LanSessionQrCreation? sessionQr = null,
        LanSessionQrSettlement? sessionQrSettlement = null,
        IPosSecureStorage? secureStorage = null)
    {
        _secureStorage = secureStorage ?? new PosSecureStorage(new PosAppEnvironment(dataDirectory));
        _checkoutPreparation = checkoutPreparation;
        _preparedSettlement = preparedSettlement;
        _preparedDeposit = preparedDeposit;
        _sessionQr = sessionQr;
        _sessionQrSettlement = sessionQrSettlement;
        _draftBills = draftBills;
        _salesCatalog = salesCatalog;
        _sessions = sessions;
        _license = license;
        _dataDirectory = dataDirectory;
        _tables = tables;
        _products = products;
        _openBills = openBills;
        _billEvents = billEvents;
        _workspaceSnapshots = workspaceSnapshots;
        _workspaceEvents = workspaceEvents;
        _plainBillCreates = plainBillCreates;
        _billEdits = billEdits;
        _billLocks = billLocks;
        _releasePayments = releasePayments;
        _cashPayments = cashPayments;
        _qrRecovery = qrRecovery;
        _qrPayments = qrPayments;
        _tableCommands = tableCommands;
        _tableReservations = tableReservations;
        var args = arguments.ToArray();
        var rawAddress = Read(args, "--lan-listen=");
        if (rawAddress is null && OperatingSystem.IsAndroid())
        {
            if (!LanServerListenSelector.TrySelect(LanServerListenSelector.CurrentDeviceCandidates(), out var selected, out var selectionError))
                throw new InvalidOperationException(selectionError);
            rawAddress = selected!.ToString();
        }
        var rawPort = Read(args, "--lan-port=") ?? "8443";
#if DEBUG
        E2eLanCashFault.Configure(args);
        E2eLanSplitFault.Configure(args);
        E2eLanCheckoutFault.Configure(args);
        E2eLanDraftBillFault.Configure(args);
        E2eLanPreparedSettlementFault.Configure(args);
#endif
        if (!IPAddress.TryParse(rawAddress, out _address!) || !LanNetworkPolicy.IsPrivateOrLoopback(_address))
            throw new InvalidOperationException("LAN Server requires --lan-listen with a private literal IP address.");
        if (!int.TryParse(rawPort, out _port) || _port is < 1024 or > 65535)
            throw new InvalidOperationException("LAN Server --lan-port must be between 1024 and 65535.");
    }

    internal Uri Origin => new($"https://{(_address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? $"[{_address}]" : _address.ToString())}:{_port}/");
    internal string? CertificateSha256 { get; private set; }
    string? ILanServerInfo.CertificateSha256 => CertificateSha256;
    bool ILanServerInfo.IsRunning => _server is not null && CertificateSha256 is not null;
    string? ILanServerInfo.Endpoint => _server is null ? null : Origin.GetLeftPart(UriPartial.Authority);
    bool ILanServerBootstrap.IdentityRequiresRotation => IdentityRequiresRotation;
    Task ILanServerBootstrap.RotateIdentityAsync(CancellationToken cancellationToken) => RotateIdentityAsync(cancellationToken);

    /// <summary>
    /// True when a retained server identity exists but cannot serve the address this device must use
    /// (moved network, expired certificate, or an unreadable key). Rotation is the only recovery and it
    /// invalidates every enrolled Client pin, so it is never automatic.
    /// </summary>
    bool ILanServerInfo.CanApproveJoins => true;
    bool ILanServerInfo.PairingEnabled => PairingEnabled;
    LanJoinRequestView? ILanServerInfo.PendingJoin() => PendingJoin();
    bool ILanServerInfo.ApproveJoin(Guid requestId) => ApproveJoin(requestId);
    bool ILanServerInfo.DenyJoin(Guid requestId) => DenyJoin(requestId);
    bool ILanServerInfo.SetPairingEnabled(bool enabled)
    {
        PairingEnabled = enabled;
        return PairingEnabled == enabled;
    }

    internal bool IdentityRequiresRotation { get; private set; }

    /// <summary>
    /// Replaces the retained server identity. Every Client must re-enrol afterwards, so callers must
    /// obtain an explicit operator confirmation and must never run this as a silent retry.
    /// </summary>
    internal async Task RotateIdentityAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_server is not null || !IdentityRequiresRotation)
            throw new InvalidOperationException("The LAN identity can only be rotated after a retained-identity failure, while the listener is stopped.");
        var directory = Path.Combine(_dataDirectory, "lan");
        var identityPath = Path.Combine(directory, "server-identity.pfx");
        if (File.Exists(identityPath)) File.Delete(identityPath);
        await DeletePasswordAsync(directory, cancellationToken).ConfigureAwait(false);
        IdentityRequiresRotation = false;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_server is not null) throw new InvalidOperationException("LAN Server is already running.");
        var certificate = await LoadOrCreateCertificateAsync(cancellationToken).ConfigureAwait(false);
        CertificateSha256 = Convert.ToHexString(SHA256.HashData(certificate.RawData));
        var settings = new WebserverSettings(_address.ToString(), _port, true);
        settings.Ssl.SslCertificate = certificate;
        settings.Headers.DefaultHeaders.Remove("Access-Control-Allow-Origin");
        settings.Headers.DefaultHeaders.Remove("Access-Control-Allow-Methods");
        settings.Headers.DefaultHeaders.Remove("Access-Control-Allow-Headers");
        settings.Headers.DefaultHeaders["Cache-Control"] = "no-store";
        settings.Headers.DefaultHeaders["X-Content-Type-Options"] = "nosniff";

        var server = new Webserver(settings, async context =>
        {
            context.Response.StatusCode = 404;
            await context.Response.Send("Not found", context.Token);
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/health", async context =>
            await JsonAsync(context, 200, new LanHealthResponse("ready", LanProtocol.Version)));
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/login", async context =>
        {
            var request = await BodyAsync<ServerLoginRequest>(context);
            if (request is null)
            {
                await EmptyAsync(context, 400);
                return;
            }
            var token = await _sessions.LoginAsync(request.Username ?? "", request.Password ?? "");
            if (token is null) await EmptyAsync(context, 401);
            else await JsonAsync(context, 200, new ServerLoginResponse(token));
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/session", async context =>
        {
            var snapshot = await _sessions.CurrentAsync(Bearer(context));
            if (snapshot is null) await EmptyAsync(context, 401);
            else await JsonAsync(context, 200, snapshot);
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/license", async context =>
        {
            if (await _sessions.CurrentAsync(Bearer(context)) is null)
            {
                await EmptyAsync(context, 401);
                return;
            }
            await JsonAsync(context, 200, await _license.GetLicenseStatusAsync(context.Token));
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/logout", async context =>
        {
            _sessions.Revoke(Bearer(context));
            await EmptyAsync(context, 204);
        });

        if (_openBills is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/sales-snapshot", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var request = await BodyAsync<LanBillIdRequest>(context);
                if (request?.Id is not { Length: > 0 and <= 128 } || request.Id.Any(char.IsControl))
                { await EmptyAsync(context, 400); return; }
                var bill = await _openBills.FindAsync(request.Id);
                if (bill is null) { await EmptyAsync(context, 404); return; }
                var snapshot = LanSalesBillSnapshot.FromBill(bill);
                if (snapshot is null) { await EmptyAsync(context, 409); return; }
                if (snapshot.DiningTable is not null)
                {
                    authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                    if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                }
                await JsonAsync(context, 200, snapshot);
            });
        }
        if (_workspaceSnapshots is not null && _workspaceEvents is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v2/workspace/snapshot", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                await JsonAsync(context, 200, await _workspaceSnapshots.CaptureAsync(actor, Capabilities(), context.Token));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v2/workspace/events", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var cursor = await BodyAsync<LanWorkspaceEventCursor>(context);
                if (cursor is null || cursor.AfterSequence < 0 || cursor.Limit is < 1 or > 64 || cursor.Epoch is { Length: > 64 })
                { await EmptyAsync(context, 400); return; }
                var deadline = DateTimeOffset.UtcNow.AddSeconds(8);
                do
                {
                    var page = await _workspaceEvents.ReadAsync(cursor.Epoch, cursor.AfterSequence, Math.Min(cursor.Limit, 64), context.Token);
                    if (page.ResyncRequired) { await JsonAsync(context, 409, page); return; }
                    if (page.Events.Count > 0 || DateTimeOffset.UtcNow >= deadline)
                    { await JsonAsync(context, 200, page); return; }
                    await Task.Delay(150, context.Token);
                } while (true);
            });
        }

        if (_tables is not null)
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/tables", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var areas = await _tables.AreasAsync();
                var visibleAreas = areas.Where(item => !item.IsArchived)
                    .Select(item => new LanAreaSummary(item.Id, item.Name, item.SortOrder)).ToArray();
                var rows = (await _tables.TablesAsync()).Where(item => !item.IsArchived &&
                        visibleAreas.Any(area => area.Id == item.AreaId))
                    .Select(item => new LanTableSummary(item.Id, item.AreaId, item.Name, item.Status, item.Seats,
                        item.UpdatedAt?.ToString("O") ?? "")).ToArray();
                await JsonAsync(context, 200, new LanTablesSnapshot(visibleAreas, rows));
            });
        if (_products is not null)
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/menu", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var rows = (await _products.SellableAsync()).Where(item => item.IsAvailable && !item.IsArchived)
                    .Select(item => new LanMenuItem(item.Id, item.Name, item.Price, item.Category, item.CategoryId)).ToArray();
                await JsonAsync(context, 200, new LanMenuSnapshot(rows));
            });
        if (_salesCatalog is not null)
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/catalog", async context =>
            {
                // Same gate as the sales screen itself; the projection carries no secrets or admin state.
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                await JsonAsync(context, 200, await _salesCatalog.ReadAsync(context.Token));
            });
        if (_openBills is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/bills/active", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var rows = (await _openBills.ActiveAsync())
                    .Select(item => new LanBillSummary(item.Id, item.OrderCode, item.Revision, item.State)).ToArray();
                await JsonAsync(context, 200, new LanActiveBillsSnapshot(rows));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/detail", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var request = await BodyAsync<LanBillIdRequest>(context);
                if (request is null || string.IsNullOrWhiteSpace(request.Id) || request.Id.Length > 128)
                { await EmptyAsync(context, 400); return; }
                var bill = await _openBills.FindAsync(request.Id);
                if (bill is null || bill.State is not (OpenBillState.Open or OpenBillState.PaymentInProgress))
                { await EmptyAsync(context, 404); return; }
                var cart = bill.RestoreCart();
                await JsonAsync(context, 200, new LanBillDetail(
                    new LanBillSummary(bill.Id, bill.OrderCode, bill.Revision, bill.State),
                    LanBillLine.FromCart(cart)));
            });
        }
        if (_billEvents is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/bills/events/snapshot", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                await JsonAsync(context, 200, await _billEvents.ActiveBillSnapshotAsync());
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/events", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                if (authorization.Actor is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var cursor = await BodyAsync<LanBillEventCursor>(context);
                if (cursor is null || cursor.AfterSequence < 0 || cursor.Epoch is { Length: > 64 })
                { await EmptyAsync(context, 400); return; }
                var deadline = DateTimeOffset.UtcNow.AddSeconds(8);
                do
                {
                    var page = await _billEvents.ReadAsync(cursor.Epoch, cursor.AfterSequence);
                    if (page.ResyncRequired || page.Events.Count > 0 || DateTimeOffset.UtcNow >= deadline)
                    { await JsonAsync(context, 200, page); return; }
                    await Task.Delay(100, context.Token);
                } while (true);
            });
        }
        if (_tableReservations is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/reservations", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanReserveTableCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                await ReservationResultAsync(context, await _tableReservations.ReserveAsync(command, actor.UserId, actor.WorkSessionId));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/reservations/move", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanMoveTableReservationCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                await ReservationResultAsync(context, await _tableReservations.MoveAsync(command, actor.UserId, actor.WorkSessionId));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/reservations/release", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanReleaseTableReservationCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                await ReservationResultAsync(context, await _tableReservations.ReleaseAsync(command, actor.UserId, actor.WorkSessionId));
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/tables/reservations/current", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var result = await _tableReservations.FindCurrentAsync(actor.UserId, actor.WorkSessionId);
                if (result is null) { await EmptyAsync(context, 404); return; }
                await JsonAsync(context, 200, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/reservations/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var lookup = await BodyAsync<LanTableReservationLookup>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (lookup is null || lookup.ReservationId == Guid.Empty) { await EmptyAsync(context, 400); return; }
                var result = await _tableReservations.FindAsync(lookup.ReservationId, actor.UserId, actor.WorkSessionId);
                if (result is null) { await EmptyAsync(context, 404); return; }
                await JsonAsync(context, 200, result);
            });
        }
        if (_draftBills is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/draft", async context =>
            {
                var command = await BodyAsync<LanSaveDraftBillCommand>(context);
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess,
                    requireTables: command?.TableId is not null);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (!LanDraftBillValidation.IsValid(command)) { await EmptyAsync(context, 400); return; }
                var draftCommand = command!;
                var license = authorization.LicenseStatus!;
                var promotionsAllowed = SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Promotions);
                var loyaltyAllowed = SubscriptionAccess.AllowsExistingOrSubscription(license, LicenseModules.Loyalty);
                var permissions = authorization.Permissions ?? Array.Empty<PosPermission>();
                var customerPermissionMissing = draftCommand.CustomerId is not null &&
                    !permissions.Contains(PosPermission.CustomersLookup) && !permissions.Contains(PosPermission.CustomersManage);
                var customerModuleMissing = draftCommand.CustomerId is not null &&
                    !SubscriptionAccess.AllowsExistingOrSubscription(license, SubscriptionModules.CustomerProfiles);
                var couponModuleMissing = draftCommand.CouponId is not null && !promotionsAllowed;
                var loyaltyModuleMissing = draftCommand.LoyaltyPoints is not null && !loyaltyAllowed;
                if (customerPermissionMissing || customerModuleMissing || couponModuleMissing || loyaltyModuleMissing)
                {
                    // Exact actor/shift-bound receipts remain replayable after a permission or entitlement change;
                    // no new customer attachment or coupon discount may be created without current access.
                    var receipt = await _draftBills.FindDraftBillReceiptAsync(draftCommand, actor.UserId, actor.WorkSessionId);
                    if (receipt is not null) { await JsonAsync(context, 200, receipt); return; }
                    await EmptyAsync(context, customerPermissionMissing ? 401 : 403);
                    return;
                }
                var result = await _draftBills.SaveDraftBillAsync(draftCommand, actor.UserId, actor.WorkSessionId, promotionsAllowed, loyaltyAllowed);
#if DEBUG
                // Hold only the first Applied reply after the durable Server commit; receipt lookups stay available.
                if (result.Outcome == LanDraftBillOutcome.Applied && E2eLanDraftBillFault.TryConsumeAfterCommit())
                    await Task.Delay(TimeSpan.FromMinutes(5));
#endif
                await JsonAsync(context, result.Outcome switch
                {
                    LanDraftBillOutcome.Invalid => 400,
                    LanDraftBillOutcome.Conflict or LanDraftBillOutcome.VatPolicyChanged => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/draft/receipt", async context =>
            {
                var intent = await BodyAsync<LanSaveDraftBillCommand>(context);
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess,
                    requireTables: intent?.TableId is not null);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (!LanDraftBillValidation.IsValid(intent)) { await EmptyAsync(context, 400); return; }
                var receipt = await _draftBills.FindDraftBillReceiptAsync(intent!, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404);
                else await JsonAsync(context, receipt.Outcome == LanDraftBillOutcome.Invalid ? 400 : 200, receipt);
            });
        }
        if (_plainBillCreates is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/plain", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanCreatePlainBillCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _plainBillCreates.CreatePlainBillAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanCreateBillOutcome.Invalid => 400,
                    LanCreateBillOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/plain/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanCreatePlainBillCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _plainBillCreates.FindCommittedPlainBillAsync(command, actor.UserId, actor.WorkSessionId);
                if (result is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, result);
            });
        }
        if (_billEdits is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/quantity", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanChangeBillQuantityCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _billEdits.ChangeQuantityAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            // Timeout recovery for quantity edits: the client must be able to prove whether its own
            // command committed. The server revalidates the whole intent, not only the command ID,
            // and reauthorizes actor, shift, licence and entitlement on every lookup, including replay.
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/quantity/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanChangeBillQuantityCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await _billEdits.FindQuantityReceiptAsync(intent.CommandId, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, receipt?.Command == intent ? 200 : 404, receipt);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/line-note", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanChangeBillLineNoteCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _billEdits.ChangeLineNoteAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/line-note/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanChangeBillLineNoteCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await _billEdits.FindLineNoteReceiptAsync(intent, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
            if (_billEdits is ILanBillLineOptionsStore optionsStore)
            {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/line-options", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanChangeBillLineOptionsCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await optionsStore.ChangeLineOptionsAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/line-options/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanChangeBillLineOptionsCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await optionsStore.FindLineOptionsReceiptAsync(intent, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
            }
        }
        if (_billEdits is ILanBillLineAdditionStore additionStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/add-line", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanAddBillLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await additionStore.AddLineAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/add-line/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanAddBillLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await additionStore.FindAddLineReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanBillSplitStore splitStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/split", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanSplitBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await splitStore.SplitBillAsync(command, actor.UserId, actor.WorkSessionId);
#if DEBUG
                if (result.Outcome == LanBillEditOutcome.Applied && E2eLanSplitFault.TryConsume())
                    await Task.Delay(TimeSpan.FromMinutes(5));
#endif
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400, LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409, _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/split/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanSplitBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await splitStore.FindSplitBillReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanBillMergeStore mergeStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/merge", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanMergeBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await mergeStore.MergeBillAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400, LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409, _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/merge/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanMergeBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await mergeStore.FindMergeBillReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanBillTransferStore transferStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/transfer", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanTransferBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await transferStore.TransferBillAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/transfer/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanTransferBillCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await transferStore.FindTransferBillReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanVoidFinalLineStore finalLineStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/void-final-line", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanVoidFinalLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await finalLineStore.VoidFinalLineAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/void-final-line/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanVoidFinalLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await finalLineStore.FindVoidFinalLineReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billEdits is ILanBillLineRemovalStore removalStore)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/remove-line", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanRemoveBillLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await removalStore.RemoveLineAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillEditOutcome.Invalid => 400,
                    LanBillEditOutcome.Missing => 404,
                    LanBillEditOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/remove-line/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesAccess, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanRemoveBillLineCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var receipt = await removalStore.FindRemoveLineReceiptAsync(command, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_billLocks is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/lock", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanLockBillCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _billLocks.LockAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanBillLockOutcome.Invalid => 400,
                    LanBillLockOutcome.Missing => 404,
                    LanBillLockOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            // Same rule for the payment lock: a lost reply must never push the client to invent a new
            // command ID, because that could double the money-side intent.
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/lock/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanLockBillCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await _billLocks.FindCommittedAsync(intent.CommandId, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, receipt?.Command == intent ? 200 : 404, receipt);
            });
        }
        if (_releasePayments is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/release-payment", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanReleasePaymentCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                if (command.ExpectedTableId is not null)
                {
                    authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                    actor = authorization.Actor;
                    if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                }
                var result = await _releasePayments.ReleasePaymentAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanReleasePaymentOutcome.Invalid => 400,
                    LanReleasePaymentOutcome.Missing => 404,
                    LanReleasePaymentOutcome.Conflict or LanReleasePaymentOutcome.ChangedIntent => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/bills/release-payment/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var intent = await BodyAsync<LanReleasePaymentCommand>(context);
                if (intent is null) { await EmptyAsync(context, 400); return; }
                if (intent.ExpectedTableId is not null)
                {
                    authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                    actor = authorization.Actor;
                    if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                }
                var receipt = await _releasePayments.FindReleasePaymentReceiptAsync(intent, actor.UserId, actor.WorkSessionId);
                if (receipt is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, receipt);
            });
        }
        if (_qrRecovery is not null)
        {
            // Recovery only: never creates a provider request or locally settles an order.
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/recover", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await JsonAsync(context, authorization.StatusCode, new { error = "forbidden" }); return; }
                var command = await BodyAsync<LanCreateQrPaymentCommand>(context);
                if (!ValidQrIntent(command))
                { await JsonAsync(context, 400, new { error = "invalid" }); return; }
                var result = await _qrRecovery.RecoverAsync(command!, actor.UserId, actor.WorkSessionId, context.Token);
                await JsonAsync(context, result.Outcome switch
                {
                    LanQrRecoveryOutcome.Missing => 404,
                    LanQrRecoveryOutcome.Conflict => 409,
                    LanQrRecoveryOutcome.Unknown => 503,
                    _ => 200
                }, LanQrRecoveryResponse.FromResult(result));
            });
        }
        if (_qrPayments is not null)
        {
            // Explicit order settlement, separate from query-only provider observation.
            // Optional prototype only; production DI and operator capability remain disabled.
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/settle", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanCreateQrPaymentCommand>(context);
                if (!ValidQrIntent(command)) { await EmptyAsync(context, 400); return; }
                var result = LanQrSettlementResponse.FromResult(await _qrPayments.SettleQrAsync(command!, actor.UserId, actor.WorkSessionId));
                await JsonAsync(context, result.Outcome switch
                {
                    LanQrSettlementOutcome.Applied or LanQrSettlementOutcome.Replayed => 200,
                    LanQrSettlementOutcome.Missing => 404,
                    LanQrSettlementOutcome.Conflict => 409,
                    LanQrSettlementOutcome.Invalid => 400,
                    _ => 503
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/settle/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanCreateQrPaymentCommand>(context);
                if (!ValidQrIntent(command)) { await EmptyAsync(context, 400); return; }
                var receipt = await _qrPayments.FindQrSettlementAsync(command!, actor.UserId, actor.WorkSessionId);
                if (receipt is null) { await EmptyAsync(context, 404); return; }
                await JsonAsync(context, 200, LanQrSettlementResponse.FromResult(receipt));
            });
        }
        if (_cashPayments is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/cash", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanCashPaymentCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _cashPayments.PayCashAsync(command, actor.UserId, actor.DisplayName, actor.WorkSessionId);
#if DEBUG
                if (E2eLanCashFault.TryConsumeDropAfterCommit(command.CommandId, out var delay))
                {
                    await Task.Delay(delay, context.Token);
                    return;
                }
#endif
                await JsonAsync(context, result.Outcome switch
                {
                    LanCashPaymentOutcome.Invalid => 400,
                    LanCashPaymentOutcome.Missing => 404,
                    LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/cash/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanCashPaymentCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var result = await _cashPayments.FindCashPaymentAsync(intent, actor.UserId, actor.WorkSessionId);
                if (result is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, result);
            });
        }
        if (_cashPayments is ILanCheckoutPaymentStore checkoutPayments)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/checkout", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanCheckoutPaymentCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await checkoutPayments.PayCheckoutAsync(command, actor.UserId, actor.DisplayName, actor.WorkSessionId);
#if DEBUG
                // Fault only after a real commit; receipt requests remain unaffected.
                if (result.Outcome == LanCashPaymentOutcome.Applied && E2eLanCheckoutFault.TryConsume())
                    await Task.Delay(TimeSpan.FromMinutes(5));
#endif
                await JsonAsync(context, result.Outcome switch
                {
                    LanCashPaymentOutcome.Invalid => 400,
                    LanCashPaymentOutcome.Missing => 404,
                    LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/checkout/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                var actor = authorization.Actor;
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                var command = await BodyAsync<LanCheckoutPaymentCommand>(context);
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await checkoutPayments.FindCheckoutPaymentAsync(command, actor.UserId, actor.WorkSessionId);
                if (result is null) await EmptyAsync(context, 404); else await JsonAsync(context, 200, result);
            });
        }
        if (_tableCommands is not null)
        {
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/mark-clean", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.DiningManage, requireTables: true);
                var actor = authorization.Actor;
                var command = await BodyAsync<LanCleanTableCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (command is null) { await EmptyAsync(context, 400); return; }
                var result = await _tableCommands.MarkCleanAsync(command, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, result.Outcome switch
                {
                    LanCommandOutcome.Invalid => 400,
                    LanCommandOutcome.Missing => 404,
                    LanCommandOutcome.Conflict => 409,
                    _ => 200
                }, result);
            });
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/tables/mark-clean/receipt", async context =>
            {
                var authorization = await AuthorizeBusinessAsync(context, PosPermission.DiningManage, requireTables: true);
                var actor = authorization.Actor;
                var intent = await BodyAsync<LanCleanTableCommand>(context);
                if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                if (intent is null) { await EmptyAsync(context, 400); return; }
                var receipt = await _tableCommands.FindCommittedAsync(intent.CommandId, actor.UserId, actor.WorkSessionId);
                await JsonAsync(context, receipt?.Command == intent ? 200 : 404, receipt);
            });
        }
        RegisterCheckoutPreparationRoutes(server);
        RegisterPreparedSettlementRoutes(server);
        RegisterPreparedDepositRoutes(server);
        RegisterSessionQrRoutes(server);
        // The pairing server needs the host's own identity up front: a join request is what raises the operator's
        // prompt, so nothing has to be armed in advance any more.
        Pairing.Configure(Origin.AbsoluteUri, CertificateSha256);
        RegisterPairingRoutes(server);
        RegisterSharedServiceRoutes(server);
        _server = server;
        try { server.Start(); StartDiscovery(); }
        catch
        {
            _server = null;
            server.Dispose();
            throw;
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    public void Dispose()
    {
        StopPairingDiscovery();
        var server = Interlocked.Exchange(ref _server, null);
        server?.Dispose();
    }

    private LanWorkspaceCapabilities Capabilities()
    {
        // Capabilities describe mounted contracts, not permission or proof of payment.
        // Every command still revalidates the current actor, shift and entitlement.
        var independentEdc = _cashPayments is ILanCheckoutPaymentStore;
        var actions = new List<string>
        {
            "workspace.snapshot", "workspace.events", "bill.create_plain", "bill.quantity",
            "bill.line_note", "bill.lock", "table.mark_clean"
        };
        if (_cashPayments is not null) actions.Add("payment.cash");
        if (independentEdc) actions.Add("payment.checkout");
        var flags = new List<string> { "workspace-v2", "events-refetch-hints" };
        if (independentEdc) flags.Add("independent-edc-staff-confirmation");
        var unsupported = new List<string>
        {
            "qr-payment", "provider-payment", "edc-terminal-control", "deposit-payment",
            "refund", "receipt-printing", "cash-drawer", "admin-catalogue"
        };
        if (_cashPayments is null) unsupported.Add("cash-payment");
        if (!independentEdc) unsupported.AddRange(["edc-payment", "split-payment"]);
        return new(
            Routes: ["/", "/login", "/logout", "/access-denied", "/not-found"],
            Actions: actions,
            Flags: flags,
            MaxPageSize: 64,
            LongPollSeconds: 8,
            CashOnlyPayments: !independentEdc,
            UnsupportedWorkflows: unsupported,
            CanReadSales: true,
            HasTablesModule: true,
            HasOpenShift: true);
    }

    private async Task<AuthorizationResult> AuthorizeBusinessAsync(
        HttpContextBase context, PosPermission permission, bool requireTables = false, PosPermission? alsoRequires = null)
    {
        var token = Bearer(context);
        var current = await _sessions.CurrentAsync(token).ConfigureAwait(false);
        if (current is null) return new(null, 401);
        if (!current.Permissions.Contains(permission) || (alsoRequires is { } extra && !current.Permissions.Contains(extra)))
        {
            _sessions.Revoke(token);
            return new(null, 401, Permissions: current.Permissions);
        }
        if (!current.HasOpenShift || string.IsNullOrWhiteSpace(current.WorkSessionId))
            return new(null, 403, Permissions: current.Permissions);
        LicenseStatus status;
        try { status = await _license.GetLicenseStatusAsync(context.Token).ConfigureAwait(false); }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Licence enforcement was removed: an unreadable/corrupt distribution state must never turn a business
            // request into a 500 or a denial. The (informational) status is replaced by the unrestricted one.
            status = LicensePolicy.Evaluate(null, DateTimeOffset.UtcNow, null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
        }
        if (!status.CanStartSale ||
            !SubscriptionAccess.AllowsExistingOrSubscription(status, LicenseModules.Sales) ||
            (requireTables && !SubscriptionAccess.AllowsExistingOrSubscription(status, LicenseModules.Tables)))
            return new(null, 403, status, current.Permissions);
        return new(new LanActor(current.UserId, current.DisplayName, current.WorkSessionId), 200, status, current.Permissions);
    }

    private static bool ValidQrIntent(LanCreateQrPaymentCommand? command) =>
        command is not null && command.CommandId != Guid.Empty && !string.IsNullOrWhiteSpace(command.BillId)
        && command.BillId.Length <= 128 && !command.BillId.Any(char.IsControl) && command.ExpectedBillRevision > 0;

    private sealed record AuthorizationResult(LanActor? Actor, int StatusCode,
        LicenseStatus? LicenseStatus = null, IReadOnlyList<PosPermission>? Permissions = null);

    private async Task<X509Certificate2> LoadOrCreateCertificateAsync(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(_dataDirectory, "lan");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "server-identity.pfx");
        var password = await LoadPasswordAsync(directory, cancellationToken).ConfigureAwait(false);
        if (File.Exists(path) && string.IsNullOrWhiteSpace(password))
        {
            IdentityRequiresRotation = true;
            throw new InvalidOperationException("LAN certificate key is unavailable; do not silently replace an enrolled server identity.");
        }
        if (File.Exists(path))
        {
            var existing = X509CertificateLoader.LoadPkcs12FromFile(path, password!, X509KeyStorageFlags.Exportable);
            if (existing.HasPrivateKey && existing.NotBefore.ToUniversalTime() <= DateTime.UtcNow &&
                existing.NotAfter.ToUniversalTime() > DateTime.UtcNow.AddDays(14) && CertificateContainsAddress(existing, _address))
                return existing;
            existing.Dispose();
            IdentityRequiresRotation = true;
            throw new InvalidOperationException("LAN certificate expired or does not match the configured address; supervised rotation is required.");
        }

        password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        using var key = RSA.Create(3072);
        var request = new CertificateRequest($"CN=ORKOI POS LAN {_address}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, true));
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(_address);
        request.CertificateExtensions.Add(san.Build());
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(397));
        var bytes = generated.Export(X509ContentType.Pkcs12, password);
        var temporary = path + ".new";
        await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
        await SavePasswordAsync(directory, password, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, false);
        return X509CertificateLoader.LoadPkcs12(bytes, password, X509KeyStorageFlags.Exportable);
    }

    private async Task<string?> LoadPasswordAsync(string directory, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(directory, ".server-identity-key");
            if (!File.Exists(path)) return null;
            var encrypted = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var clear = ProtectedData.Unprotect(encrypted, Encoding.UTF8.GetBytes(PasswordKey), DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(clear); }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return await _secureStorage.GetAsync(PasswordKey).ConfigureAwait(false);
    }

    private async Task SavePasswordAsync(string directory, string password, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            var clear = Encoding.UTF8.GetBytes(password);
            byte[]? encrypted = null;
            try
            {
                encrypted = ProtectedData.Protect(clear, Encoding.UTF8.GetBytes(PasswordKey), DataProtectionScope.CurrentUser);
                var path = Path.Combine(directory, ".server-identity-key");
                var temporary = path + ".new";
                await File.WriteAllBytesAsync(temporary, encrypted, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, path, false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(clear);
                if (encrypted is not null) CryptographicOperations.ZeroMemory(encrypted);
            }
            return;
        }
        cancellationToken.ThrowIfCancellationRequested();
        await _secureStorage.SetAsync(PasswordKey, password).ConfigureAwait(false);
    }

    /// <summary>Removes the stored PFX password; the identity is unusable until a new one is created.</summary>
    private Task DeletePasswordAsync(string directory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(directory, ".server-identity-key");
            if (File.Exists(path)) File.Delete(path);
            return Task.CompletedTask;
        }
        _secureStorage.Remove(PasswordKey);
        return Task.CompletedTask;
    }

    private static bool CertificateContainsAddress(X509Certificate2 certificate, IPAddress address)
    {
        var san = certificate.Extensions.OfType<X509Extension>()
            .FirstOrDefault(extension => extension.Oid?.Value == "2.5.29.17");
        return san?.Format(false).Contains(address.ToString(), StringComparison.OrdinalIgnoreCase) == true;
    }

    private static async Task<T?> BodyAsync<T>(HttpContextBase context)
    {
        if (context.Request.ContentLength is > 4096) return default;
        await context.Request.ReadBodyAsync(context.Token).ConfigureAwait(false);
        if (context.Request.DataAsBytes is not { Length: > 0 and <= 4096 } bytes) return default;
        try { return JsonSerializer.Deserialize<T>(bytes, LanJson.Options); }
        catch (JsonException) { return default; }
    }

    private static string? Bearer(HttpContextBase context)
    {
        var value = context.Request.Headers.Get("Authorization");
        return value?.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) == true ? value[7..].Trim() : null;
    }

    private static Task ReservationResultAsync(HttpContextBase context, LanTableReservationResult result) =>
        JsonAsync(context, result.Outcome switch
        {
            LanTableReservationOutcome.Invalid => 400,
            LanTableReservationOutcome.Missing => 404,
            LanTableReservationOutcome.Conflict => 409,
            _ => 200,
        }, result);

    private static async Task JsonAsync<T>(HttpContextBase context, int status, T value)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        await context.Response.Send(JsonSerializer.Serialize(value, LanJson.Options), context.Token);
    }

    private static async Task EmptyAsync(HttpContextBase context, int status)
    {
        context.Response.StatusCode = status;
        await context.Response.Send(context.Token);
    }

    private static string? Read(IEnumerable<string> args, string prefix) => args
        .FirstOrDefault(value => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?[prefix.Length..].Trim('"');
}

internal sealed record ServerLoginRequest(string? Username, string? Password);
internal sealed record ServerLoginResponse(string Token);
internal sealed partial record LanBillIdRequest(string? Id);

internal static class LanNetworkPolicy
{
    internal static bool IsPrivateOrLoopback(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10 || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31) ||
                (bytes[0] == 192 && bytes[1] == 168) || (bytes[0] == 169 && bytes[1] == 254);
        }
        return address.IsIPv6UniqueLocal;
    }
}

#if DEBUG
internal static class E2eLanCheckoutFault
{
    private static int _pending;
    internal static void Configure(IReadOnlyList<string> args) =>
        Interlocked.Exchange(ref _pending, args.Contains("--e2e-lan-drop-first-checkout-response") ? 1 : 0);
    internal static bool TryConsume() => Interlocked.Exchange(ref _pending, 0) == 1;
}

internal static class E2eLanDraftBillFault
{
    private static int _pending;
    internal static void Configure(IReadOnlyList<string> args) =>
        Interlocked.Exchange(ref _pending, args.Contains("--e2e-lan-drop-first-draft-response") ? 1 : 0);
    internal static bool TryConsumeAfterCommit() => Interlocked.Exchange(ref _pending, 0) == 1;
}

internal static class E2eLanPreparedSettlementFault
{
    // Bit 1: hold the first settle request BEFORE committing (nothing commits, no reply). Bit 2: hold the first
    // settle receipt lookup. Bit 4: hold the first settle REPLY AFTER committing, which is the "the Server
    // committed but the Client never learned it" case the reconcile surface exists for.
    private static int _pending;
    internal static void Configure(IReadOnlyList<string> args) =>
        Interlocked.Exchange(ref _pending,
            (args.Contains("--e2e-lan-drop-first-settle-response") ? 1 : 0) |
            (args.Contains("--e2e-lan-drop-first-settle-receipt-response") ? 2 : 0) |
            (args.Contains("--e2e-lan-drop-first-settle-reply-after-commit") ? 4 : 0));

    internal static bool TryConsume(bool receiptOnly) => TryConsumeBit(receiptOnly ? 2 : 1);

    internal static bool TryConsumeAfterCommit() => TryConsumeBit(4);

    private static bool TryConsumeBit(int bit)
    {
        while (true)
        {
            var current = Volatile.Read(ref _pending);
            if ((current & bit) == 0) return false;
            if (Interlocked.CompareExchange(ref _pending, current & ~bit, current) == current) return true;
        }
    }
}

internal static class E2eLanSplitFault
{
    private static int _pending;
    internal static void Configure(IReadOnlyList<string> args) =>
        Interlocked.Exchange(ref _pending, args.Contains("--e2e-lan-drop-first-split-response") ? 1 : 0);
    internal static bool TryConsume() => Interlocked.Exchange(ref _pending, 0) == 1;
}

internal static class E2eLanCashFault
{
    private static readonly ConcurrentDictionary<Guid, TimeSpan> DropAfterCommitCommands = new();
    private static int _dropFirstPending;

    public static void Configure(IReadOnlyList<string> args)
    {
        // Configuration replaces any previous seam state, so a scenario (or its test) can reset it.
        DropAfterCommitCommands.Clear();
        Interlocked.Exchange(ref _dropFirstPending, 0);
        // Drop the first committed cash response without knowing its command id. The shared checkout mints
        // command ids itself, so a scenario cannot predict one the way the removed prototype could.
        if (args.Any(argument => argument.Equals("--e2e-lan-drop-first-cash-response", StringComparison.OrdinalIgnoreCase)))
            Interlocked.Exchange(ref _dropFirstPending, 1);
        var rawCommandId = Read(args, "--e2e-lan-drop-cash-response-command=");
        if (!Guid.TryParse(rawCommandId, out var commandId)) return;
        var rawDelay = Read(args, "--e2e-lan-drop-cash-response-delay-ms=");
        var delayMs = int.TryParse(rawDelay, out var parsed) && parsed > 0 ? parsed : 300_000;
        DropAfterCommitCommands[commandId] = TimeSpan.FromMilliseconds(delayMs);
    }

    public static bool TryConsumeDropAfterCommit(Guid commandId, out TimeSpan delay)
    {
        if (DropAfterCommitCommands.TryRemove(commandId, out delay)) return true;
        if (Interlocked.CompareExchange(ref _dropFirstPending, 0, 1) != 1) return false;
        delay = TimeSpan.FromMinutes(5);
        return true;
    }

    private static string? Read(IReadOnlyList<string> args, string prefix) => args
        .FirstOrDefault(value => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?[prefix.Length..].Trim('"');
}
#endif

internal static class LanJson
{
    internal static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
}
