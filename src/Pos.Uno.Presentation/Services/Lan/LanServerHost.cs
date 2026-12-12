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
        MapRoutes(server);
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
