using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using System.Threading;
namespace Pos.Core;

public interface ILanSessionClient
{
    Task<bool> HealthAsync(CancellationToken cancellationToken = default);
    Task<bool> LoginAsync(string username, string password, CancellationToken cancellationToken = default);
    Task<LanSessionSnapshot?> SessionAsync(CancellationToken cancellationToken = default);
    Task LogoutAsync(CancellationToken cancellationToken = default);
}

public enum LanSessionReadStatus
{
    Authenticated,
    Unauthorized,
    Unavailable
}

public sealed record LanSessionReadResult(LanSessionReadStatus Status, LanSessionSnapshot? Snapshot)
{
    public static LanSessionReadResult Authenticated(LanSessionSnapshot snapshot) =>
        new(LanSessionReadStatus.Authenticated, snapshot);

    public static LanSessionReadResult Unauthorized() =>
        new(LanSessionReadStatus.Unauthorized, null);

    public static LanSessionReadResult Unavailable() =>
        new(LanSessionReadStatus.Unavailable, null);
}

public interface ILanSessionReadClient
{
    Task<LanSessionReadResult> ReadSessionAsync(CancellationToken cancellationToken = default);
}

public interface ILanLicenseClient
{
    Task<LicenseStatus?> LicenseAsync(CancellationToken cancellationToken = default);
}

public interface ILanUnauthorizedNotifier
{
    event Action? Unauthorized;
}

public interface ILanBusinessClient
{
    /// <summary>Queries only the original QR intent. Null/Missing/Unknown/Conflict never authorize intent clear or a new payment;
    /// Recorded is a session observation, not proof of committed order settlement.</summary>
    Task<LanQrRecoveryResponse?> RecoverQrPaymentAsync(LanCreateQrPaymentCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanQrRecoveryResponse?>(null);
    /// <summary>Explicit verified QR order commit, separate from provider observation. Unknown replies require exact receipt lookup.</summary>
    Task<LanQrSettlementResponse?> SettleQrPaymentAsync(LanCreateQrPaymentCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanQrSettlementResponse?>(null);
    /// <summary>Receipt-only lookup: never queries provider or infers commit from funded session. Null remains unknown.</summary>
    Task<LanQrSettlementResponse?> FindCommittedQrSettlementAsync(LanCreateQrPaymentCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanQrSettlementResponse?>(null);
    Task<LanCashPaymentResult?> PayCheckoutAsync(LanCheckoutPaymentCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanCashPaymentResult?>(null);
    Task<LanCashPaymentResult?> FindCommittedCheckoutPaymentAsync(LanCheckoutPaymentCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanCashPaymentResult?>(null);
    /// <summary>Prepares a saved bill for payment. Null is Unknown (transport, 401/403/501/503, malformed or oversized reply):
    /// never rejection and never permission to send a new command ID; look up the ORIGINAL command first.</summary>
    Task<LanCheckoutPreparationResult?> PrepareCheckoutAsync(LanPrepareCheckoutCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanCheckoutPreparationResult?>(null);
    /// <summary>Read-only exact receipt lookup of the original preparation; null remains unresolved (also for changed intent).</summary>
    Task<LanCheckoutPreparationResult?> FindCheckoutPreparationReceiptAsync(LanPrepareCheckoutCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanCheckoutPreparationResult?>(null);
    /// <summary>Settles the stored prepared session. A payment intent: Unknown requires exact receipt lookup before any resend.</summary>
    Task<LanCashPaymentResult?> SettlePreparedCheckoutAsync(LanSettlePreparedCheckoutCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanCashPaymentResult?>(null);
    /// <summary>Read-only exact receipt lookup of the original settlement; null is unresolved, never proof the POST failed.</summary>
    Task<LanCashPaymentResult?> FindPreparedCheckoutSettlementAsync(LanSettlePreparedCheckoutCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanCashPaymentResult?>(null);
    /// <summary>Applies a booking deposit to the prepared session. Unknown requires exact receipt lookup before any resend.</summary>
    Task<LanApplyDepositResult?> ApplyPreparedDepositAsync(LanApplyDepositCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanApplyDepositResult?>(null);
    /// <summary>Asks the SERVER to observe the bound provider request; never creates or settles a payment.</summary>
    Task<LanSessionQrResult?> RefreshSessionQrAsync(LanSessionQrStatusCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSessionQrResult?>(null);
    /// <summary>Read-only exact observation receipt; no provider call.</summary>
    Task<LanSessionQrResult?> FindSessionQrStatusAsync(LanSessionQrStatusCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSessionQrResult?>(null);
    /// <summary>Asks the Server for a QR on the prepared session. A payment intent: Unknown requires the exact receipt.</summary>
    Task<LanSessionQrResult?> CreateSessionQrAsync(LanCreateSessionQrCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSessionQrResult?>(null);
    /// <summary>Settles the QR-funded session. A settlement intent: Unknown requires the exact receipt before resend.</summary>
    Task<LanSessionQrResult?> SettleSessionQrAsync(LanSettleSessionQrCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSessionQrResult?>(null);
    /// <summary>Read-only exact receipt lookup of the settlement; null is unresolved, never proof the POST failed.</summary>
    Task<LanSessionQrResult?> FindSessionQrSettlementAsync(LanSettleSessionQrCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSessionQrResult?>(null);    /// <summary>Read-only exact receipt lookup of the session QR; null is unresolved, never proof the POST failed.</summary>
    Task<LanSessionQrResult?> FindSessionQrAsync(LanCreateSessionQrCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSessionQrResult?>(null);    /// <summary>Read-only exact receipt lookup of the deposit; null is unresolved, never proof the POST failed.</summary>
    Task<LanApplyDepositResult?> FindPreparedDepositAsync(LanApplyDepositCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanApplyDepositResult?>(null);
    Task<LanWorkspaceSnapshot?> WorkspaceSnapshotAsync(CancellationToken cancellationToken = default);
    Task<LanWorkspaceEventPage?> WorkspaceEventsAsync(string? epoch, long afterSequence, int limit = 64,
        CancellationToken cancellationToken = default);
    Task<LanTablesSnapshot?> TablesAsync(CancellationToken cancellationToken = default);
    Task<LanMenuSnapshot?> MenuAsync(CancellationToken cancellationToken = default);
    /// <summary>Full redacted sales catalogue/options/combos/VAT projection; null is unavailable, never an empty catalogue.</summary>
    Task<LanSalesCatalogSnapshot?> SalesCatalogAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSalesCatalogSnapshot?>(null);
    Task<LanActiveBillsSnapshot?> ActiveBillsAsync(CancellationToken cancellationToken = default);
    Task<LanActiveBillCursorSnapshot?> ActiveBillCursorAsync(CancellationToken cancellationToken = default);
    Task<LanBillEventPage?> BillEventsAsync(string? epoch, long afterSequence,
        CancellationToken cancellationToken = default);
    Task<LanBillDetail?> BillDetailAsync(string id, CancellationToken cancellationToken = default);
    Task<LanSalesBillSnapshot?> SalesBillSnapshotAsync(string id, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSalesBillSnapshot?>(null);
    Task<LanTableReservationResult?> ReserveTableAsync(LanReserveTableCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanTableReservationResult?>(null);
    Task<LanTableReservationResult?> MoveTableReservationAsync(LanMoveTableReservationCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanTableReservationResult?>(null);
    Task<LanTableReservationResult?> ReleaseTableReservationAsync(LanReleaseTableReservationCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanTableReservationResult?>(null);
    /// <summary>Exact reservation ownership lookup after a lost response; null remains unknown.</summary>
    Task<LanTableReservationResult?> FindTableReservationAsync(Guid reservationId, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanTableReservationResult?>(null);
    /// <summary>Restores this actor/shift's sole active reservation after client restart.</summary>
    Task<LanTableReservationResult?> FindCurrentTableReservationAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<LanTableReservationResult?>(null);
    Task<LanDraftBillResult?> SaveDraftBillAsync(LanSaveDraftBillCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanDraftBillResult?>(null);
    Task<LanDraftBillResult?> FindDraftBillReceiptAsync(LanSaveDraftBillCommand intent, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanDraftBillResult?>(null);
    Task<LanCreateBillResult?> CreatePlainBillAsync(LanCreatePlainBillCommand command, CancellationToken cancellationToken = default);
    /// <summary>Proof of a committed create intent after a lost reply. Null means unknown, never failure.</summary>
    Task<LanCreateBillResult?> FindCommittedPlainBillAsync(LanCreatePlainBillCommand intent, CancellationToken cancellationToken = default);
    Task<LanBillEditResult?> ChangeBillQuantityAsync(LanChangeBillQuantityCommand command, CancellationToken cancellationToken = default);
    /// <summary>Receipt lookup for the original intent; null is unknown, never proof the command failed.</summary>
    Task<LanBillEditResult?> FindCommittedBillQuantityAsync(LanChangeBillQuantityCommand intent, CancellationToken cancellationToken = default);
    Task<LanBillEditResult?> ChangeBillLineNoteAsync(LanChangeBillLineNoteCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanBillEditResult?>(null);
    /// <summary>Receipt lookup for the original note intent; null is unknown, never proof the command failed.</summary>
    Task<LanBillEditResult?> FindCommittedBillLineNoteAsync(LanChangeBillLineNoteCommand intent, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanBillEditResult?>(null);
    Task<LanBillEditResult?> ChangeBillLineOptionsAsync(LanChangeBillLineOptionsCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanBillEditResult?>(null);
    /// <summary>Receipt lookup for the original note intent; null is unknown, never proof the command failed.</summary>
    Task<LanBillEditResult?> FindCommittedBillLineOptionsAsync(LanChangeBillLineOptionsCommand intent, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanBillEditResult?>(null);
    Task<LanBillEditResult?> AddBillLineAsync(LanAddBillLineCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanBillEditResult?>(null);
    Task<LanBillEditResult?> FindCommittedBillLineAdditionAsync(LanAddBillLineCommand intent, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanBillEditResult?>(null);
    Task<LanBillEditResult?> RemoveBillLineAsync(LanRemoveBillLineCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanBillEditResult?>(null);
    Task<LanBillEditResult?> FindCommittedBillLineRemovalAsync(LanRemoveBillLineCommand intent, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanBillEditResult?>(null);
    Task<LanSplitBillResult?> SplitBillAsync(LanSplitBillCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSplitBillResult?>(null);
    Task<LanSplitBillResult?> FindCommittedBillSplitAsync(LanSplitBillCommand intent, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanSplitBillResult?>(null);
    Task<LanMergeBillResult?> MergeBillAsync(LanMergeBillCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanMergeBillResult?>(null);
    Task<LanMergeBillResult?> FindCommittedBillMergeAsync(LanMergeBillCommand intent, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanMergeBillResult?>(null);
    Task<LanTransferBillResult?> TransferBillAsync(LanTransferBillCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanTransferBillResult?>(null);
    Task<LanTransferBillResult?> FindCommittedBillTransferAsync(LanTransferBillCommand intent, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanTransferBillResult?>(null);
    Task<LanVoidFinalLineResult?> VoidFinalLineAsync(LanVoidFinalLineCommand command, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanVoidFinalLineResult?>(null);
    Task<LanVoidFinalLineResult?> FindCommittedFinalLineVoidAsync(LanVoidFinalLineCommand intent, CancellationToken cancellationToken = default) =>
        Task.FromResult<LanVoidFinalLineResult?>(null);
    Task<LanLockBillResult?> LockBillAsync(LanLockBillCommand command, CancellationToken cancellationToken = default);
    /// <summary>Receipt lookup for the original lock intent; mandatory before retrying after a lost reply.</summary>
    Task<LanLockBillResult?> FindCommittedBillLockAsync(LanLockBillCommand intent, CancellationToken cancellationToken = default);
    Task<LanCashPaymentResult?> PayCashAsync(LanCashPaymentCommand command, CancellationToken cancellationToken = default);
    /// <summary>Receipt lookup for the original cash intent; null is unknown, never proof the POST failed.</summary>
    Task<LanCashPaymentResult?> FindCommittedCashPaymentAsync(LanCashPaymentCommand intent, CancellationToken cancellationToken = default);
    Task<LanReleasePaymentResult?> ReleasePaymentAsync(LanReleasePaymentCommand command, CancellationToken cancellationToken = default);
    /// <summary>Receipt lookup for the original empty-session release intent; null is unknown, never proof the POST failed.</summary>
    Task<LanReleasePaymentResult?> FindCommittedReleasePaymentAsync(LanReleasePaymentCommand intent, CancellationToken cancellationToken = default);
    Task<LanCleanTableResult?> MarkCleanAsync(LanCleanTableCommand command, CancellationToken cancellationToken = default);
    /// <summary>Receipt lookup for the original cleanup intent; never inferred from current table status.</summary>
    Task<LanCleanTableResult?> FindCommittedCleanAsync(LanCleanTableCommand intent, CancellationToken cancellationToken = default);
}

/// <summary>
/// Portable in-memory pinned HTTPS client. Accepts explicit local/private IP origins only;
/// neither Windows nor Android auto-discovers a host or trusts a new certificate.
/// Not registered by MAUI or used for POS business operations.
/// </summary>
public sealed partial class LanPinnedClient : ILanSessionClient, ILanSessionReadClient, ILanLicenseClient, ILanBusinessClient, ILanUnauthorizedNotifier, ILanServiceInvoker, IDisposable
{
    private readonly HttpClient _http;
    private readonly HttpClient _serviceHttp;
    private string? _token;
    public event Action? Unauthorized;
    public Uri Endpoint => _http.BaseAddress!;
    private string? CurrentToken => Volatile.Read(ref _token);
    private void SetToken(string? token) => Volatile.Write(ref _token, token);

    public LanPinnedClient(Uri endpoint, string certificateSha256)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (endpoint.Scheme != Uri.UriSchemeHttps || !IsPrivateIpOrigin(endpoint) ||
            endpoint.AbsolutePath != "/" || !string.IsNullOrEmpty(endpoint.Query) ||
            !string.IsNullOrEmpty(endpoint.Fragment) || !string.IsNullOrEmpty(endpoint.UserInfo))
            throw new ArgumentException("A private-IP HTTPS origin without path or credentials is required.", nameof(endpoint));
        ArgumentNullException.ThrowIfNull(certificateSha256);
        if (certificateSha256.Length != 64 || !certificateSha256.All(Uri.IsHexDigit))
            throw new ArgumentException("A SHA-256 certificate fingerprint is required.", nameof(certificateSha256));
        var expected = Convert.FromHexString(certificateSha256);
        var handler = new HttpClientHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                certificate is not null && certificate.NotBefore.ToUniversalTime() <= DateTime.UtcNow &&
                certificate.NotAfter.ToUniversalTime() > DateTime.UtcNow &&
                CryptographicOperations.FixedTimeEquals(SHA256.HashData(certificate.RawData), expected)
        };
        _http = new HttpClient(handler) { BaseAddress = endpoint, Timeout = TimeSpan.FromSeconds(10) };
        // Shared-service calls include reports, backups and diagnostics that legitimately take longer.
        _serviceHttp = new HttpClient(handler, disposeHandler: false) { BaseAddress = endpoint, Timeout = TimeSpan.FromSeconds(120) };
    }

    public async Task<bool> HealthAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await _http.GetAsync("api/v1/health", cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;
            var health = await ReadJsonOrNullAsync<LanHealthResponse>(response.Content, cancellationToken).ConfigureAwait(false);
            return LanProtocol.IsCompatible(health);
        }
        catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken)) { return false; }
    }

    public async Task<bool> LoginAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        SetToken(null);
        try
        {
            // A pinned certificate alone does not establish a compatible business protocol.
            if (!await HealthAsync(cancellationToken).ConfigureAwait(false)) return false;
            using var response = await _http.PostAsJsonAsync("api/v1/login", new LoginRequest(username, password), cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return false;
            var login = await ReadJsonOrNullAsync<LoginResponse>(response.Content, cancellationToken).ConfigureAwait(false);
            if (login?.Token is not { Length: 43 } token) return false;
            SetToken(token);
            return true;
        }
        catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken)) { return false; }
    }

    public async Task<LanSessionSnapshot?> SessionAsync(CancellationToken cancellationToken = default)
    {
        var result = await ReadSessionAsync(cancellationToken).ConfigureAwait(false);
        return result.Status == LanSessionReadStatus.Authenticated ? result.Snapshot : null;
    }

    public async Task<LanSessionReadResult> ReadSessionAsync(CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return LanSessionReadResult.Unauthorized();
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/session");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                ClearTokenOnUnauthorized(response, token);
                return LanSessionReadResult.Unauthorized();
            }
            if (!response.IsSuccessStatusCode) return LanSessionReadResult.Unavailable();
            var snapshot = await ReadJsonOrNullAsync<LanSessionSnapshot>(response.Content, cancellationToken).ConfigureAwait(false);
            return snapshot is null ? LanSessionReadResult.Unavailable() : LanSessionReadResult.Authenticated(snapshot);
        }
        catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken))
        {
            return LanSessionReadResult.Unavailable();
        }
    }

    public async Task<LicenseStatus?> LicenseAsync(CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/license");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
            ClearTokenOnUnauthorized(response, token);
            return response.IsSuccessStatusCode
                ? await ReadJsonOrNullAsync<LicenseStatus>(response.Content, cancellationToken).ConfigureAwait(false)
                : null;
        }
        catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken))
        {
            // A lost licence reply is an unreachable server, not an expired licence; callers must not
            // render "bản quyền đã hết" for a network outage on the shared Client page.
            throw new IOException(ServiceUnavailableMessage, error);
        }
    }

    public async Task<LanActor?> MeAsync(CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanActor>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanWorkspaceSnapshot?> WorkspaceSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v2/workspace/snapshot");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        var snapshot = response.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanWorkspaceSnapshot>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
        return snapshot is { ProtocolVersion: LanProtocol.Version } ? snapshot : null;
    }

    public async Task<LanWorkspaceEventPage?> WorkspaceEventsAsync(string? epoch, long afterSequence, int limit = 64,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || afterSequence < 0 || limit is < 1 or > 64 || epoch is { Length: > 64 }) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v2/workspace/events")
        { Content = JsonContent.Create(new LanWorkspaceEventCursor(epoch, afterSequence, limit)) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (response.StatusCode == HttpStatusCode.Conflict)
            return new LanWorkspaceEventPage(epoch, afterSequence, true, []);
        return response.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanWorkspaceEventPage>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanSalesBillSnapshot?> SalesBillSnapshotAsync(string id, CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || string.IsNullOrWhiteSpace(id) || id.Length > 128 || id.Any(char.IsControl)) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/sales-snapshot")
        { Content = JsonContent.Create(new { Id = id }) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        var snapshot = response.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanSalesBillSnapshot>(response.Content, cancellationToken).ConfigureAwait(false) : null;
        if (CurrentToken != token || snapshot?.BillId != id) return null;
        try { snapshot.RestoreBill(); return snapshot; }
        catch (InvalidOperationException) { return null; }
    }

    public async Task<LanTablesSnapshot?> TablesAsync(CancellationToken cancellationToken = default)
    {
        var snapshot = await WorkspaceSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return snapshot?.Tables;
    }

    public async Task<LanMenuSnapshot?> MenuAsync(CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/menu");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanMenuSnapshot>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanSalesCatalogSnapshot?> SalesCatalogAsync(CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/catalog");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        var snapshot = response.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanSalesCatalogSnapshot>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
        return CurrentToken == token ? snapshot : null; // A previous actor's late response is not current data.
    }

    public async Task<LanActiveBillsSnapshot?> ActiveBillsAsync(CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/bills/active");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanActiveBillsSnapshot>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanActiveBillCursorSnapshot?> ActiveBillCursorAsync(CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/bills/events/snapshot");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanActiveBillCursorSnapshot>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanBillEventPage?> BillEventsAsync(string? epoch, long afterSequence,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || afterSequence < 0 || epoch is { Length: > 64 }) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/events")
        { Content = JsonContent.Create(new LanBillEventCursor(epoch, afterSequence)) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanBillEventPage>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanBillDetail?> BillDetailAsync(string id, CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || string.IsNullOrWhiteSpace(id) || id.Length > 128) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/bills/detail?id={Uri.EscapeDataString(id)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (response.IsSuccessStatusCode)
            return await ReadJsonOrNullAsync<LanBillDetail>(response.Content, cancellationToken).ConfigureAwait(false);
        // Portable production host uses a bounded JSON body; retain GET compatibility with
        // the earlier Windows probe while clients and servers roll forward together.
        if (response.StatusCode != HttpStatusCode.NotFound) return null;
        using var fallback = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/detail")
        { Content = JsonContent.Create(new { id }) };
        fallback.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var fallbackResponse = await SendOrNullAsync(fallback, cancellationToken).ConfigureAwait(false);
        if (fallbackResponse is null) return null;
        ClearTokenOnUnauthorized(fallbackResponse, token);
        return fallbackResponse.IsSuccessStatusCode
            ? await ReadJsonOrNullAsync<LanBillDetail>(fallbackResponse.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <summary>Wait up to eight seconds for an authoritative newer bill revision; null means unknown/unchanged.</summary>
    public async Task<LanBillRevision?> WaitForBillRevisionAsync(string id, int afterRevision,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || string.IsNullOrWhiteSpace(id) || id.Length > 128 || afterRevision < 0) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"api/v1/bills/revision?id={Uri.EscapeDataString(id)}&afterRevision={afterRevision}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (!response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NoContent) return null;
        var revision = await ReadJsonOrNullAsync<LanBillRevision>(response.Content, cancellationToken).ConfigureAwait(false);
        return revision is { } update && update.BillId == id && update.Revision > afterRevision ? update : null;
    }

    public Task<LanTableReservationResult?> ReserveTableAsync(LanReserveTableCommand command,
        CancellationToken cancellationToken = default) =>
        ReservationCommandAsync("api/v1/tables/reservations", command, command.ReservationId, cancellationToken);

    public Task<LanTableReservationResult?> MoveTableReservationAsync(LanMoveTableReservationCommand command,
        CancellationToken cancellationToken = default) =>
        ReservationCommandAsync("api/v1/tables/reservations/move", command, command.ReservationId, cancellationToken);

    public Task<LanTableReservationResult?> ReleaseTableReservationAsync(LanReleaseTableReservationCommand command,
        CancellationToken cancellationToken = default) =>
        ReservationCommandAsync("api/v1/tables/reservations/release", command, command.ReservationId, cancellationToken);

    public async Task<LanTableReservationResult?> FindTableReservationAsync(Guid reservationId,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || reservationId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/tables/reservations/receipt")
        { Content = JsonContent.Create(new LanTableReservationLookup(reservationId)) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (!response.IsSuccessStatusCode) return null;
        var result = await ReadJsonOrNullAsync<LanTableReservationResult>(response.Content, cancellationToken).ConfigureAwait(false);
        return result is { Outcome: LanTableReservationOutcome.Replayed } ? result : null;
    }

    public async Task<LanTableReservationResult?> FindCurrentTableReservationAsync(
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/tables/reservations/current");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (!response.IsSuccessStatusCode) return null;
        var result = await ReadJsonOrNullAsync<LanTableReservationResult>(response.Content, cancellationToken).ConfigureAwait(false);
        return result is { Outcome: LanTableReservationOutcome.Replayed, TableStatus: DiningTableStatus.Occupied }
            ? result : null;
    }

    private async Task<LanTableReservationResult?> ReservationCommandAsync<T>(string path, T command,
        Guid reservationId, CancellationToken cancellationToken)
    {
        var token = CurrentToken;
        if (token is null || reservationId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanTableReservationResult>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public Task<LanDraftBillResult?> SaveDraftBillAsync(LanSaveDraftBillCommand command, CancellationToken cancellationToken = default) =>
        DraftBillRequestAsync("api/v1/bills/draft", command, false, cancellationToken);

    public Task<LanDraftBillResult?> FindDraftBillReceiptAsync(LanSaveDraftBillCommand intent, CancellationToken cancellationToken = default) =>
        DraftBillRequestAsync("api/v1/bills/draft/receipt", intent, true, cancellationToken);

    private async Task<LanDraftBillResult?> DraftBillRequestAsync(string path, LanSaveDraftBillCommand intent,
        bool receiptOnly, CancellationToken cancellationToken)
    {
        var token = CurrentToken;
        if (token is null || !LanDraftBillValidation.IsValid(intent)) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(intent) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (!response.IsSuccessStatusCode && response.StatusCode is not HttpStatusCode.Conflict and not HttpStatusCode.BadRequest) return null;
        var result = await ReadJsonOrNullAsync<LanDraftBillResult>(response.Content, cancellationToken).ConfigureAwait(false);
        // Ignore an old actor's late reply. Unknown is not a failed command or permission to create another ID.
        if (CurrentToken != token || result is null) return null;
        if (response.StatusCode == HttpStatusCode.BadRequest) return result.Outcome == LanDraftBillOutcome.Invalid ? result : null;
        if (response.StatusCode == HttpStatusCode.Conflict)
        {
            if (receiptOnly) return null;
            if (result.Outcome == LanDraftBillOutcome.Conflict) return result;
            // A stale VAT policy is a definitive, non-persisted refusal that carries the refreshed authoritative policy.
            return result is { Outcome: LanDraftBillOutcome.VatPolicyChanged, VatRate: >= 0 and <= 1,
                VatMode: VatPricingMode.TaxExclusive or VatPricingMode.TaxInclusive, VatPolicyRevision: >= 0 } ? result : null;
        }
        return result.Outcome == LanDraftBillOutcome.Replayed || (!receiptOnly && result.Outcome == LanDraftBillOutcome.Applied)
            ? result is { BillId.Length: > 0, OrderCode.Length: > 0, Revision: 1, Total: >= 0, VatRate: >= 0 and <= 1 } ? result : null
            : null;
    }

    public async Task<LanCreateBillResult?> CreatePlainBillAsync(LanCreatePlainBillCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/plain")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        // Conflict is authoritative; a failed/missing reply is unknown, never success.
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanCreateBillResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanCreateBillResult?> FindCommittedPlainBillAsync(LanCreatePlainBillCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/plain/receipt")
        { Content = JsonContent.Create(intent) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (!response.IsSuccessStatusCode) return null;
        var receipt = await ReadJsonOrNullAsync<LanCreateBillResult>(response.Content, cancellationToken).ConfigureAwait(false);
        return receipt is { Outcome: LanCreateBillOutcome.Replayed, Revision: 1 } &&
            !string.IsNullOrWhiteSpace(receipt.BillId) && !string.IsNullOrWhiteSpace(receipt.OrderCode)
            ? receipt : null; // Server checks entire original intent and actor/shift before returning it.
    }

    public async Task<LanBillEditResult?> ChangeBillQuantityAsync(LanChangeBillQuantityCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/quantity")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanBillEditResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanBillEditResult?> FindCommittedBillQuantityAsync(LanChangeBillQuantityCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/bills/quantity/{intent.CommandId:D}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        // Older Windows probe exposes GET by id only; the portable production host requires the full
        // intent so the server can revalidate actor, shift and payload. Fall through on 404.
        if (response.StatusCode == HttpStatusCode.NotFound)
            return await PostReceiptAsync<LanChangeBillQuantityCommand, LanChangeBillQuantityReceipt, LanBillEditResult>(
                "api/v1/bills/quantity/receipt", intent, token,
                x => x.Command == intent && x.ResultRevision > intent.ExpectedRevision
                    ? new(LanBillEditOutcome.Applied, x.ResultRevision) : null,
                cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        var legacy = await ReadJsonOrNullAsync<LanChangeBillQuantityReceipt>(response.Content, cancellationToken).ConfigureAwait(false);
        return legacy?.Command == intent && legacy.ResultRevision > intent.ExpectedRevision
            ? new(LanBillEditOutcome.Applied, legacy.ResultRevision) : null;
    }

    public async Task<LanBillEditResult?> ChangeBillLineNoteAsync(LanChangeBillLineNoteCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/line-note")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanBillEditResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanBillEditResult?> FindCommittedBillLineNoteAsync(LanChangeBillLineNoteCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        return await PostReceiptAsync<LanChangeBillLineNoteCommand, LanChangeBillLineNoteReceipt, LanBillEditResult>(
            "api/v1/bills/line-note/receipt", intent, token,
            x => x.Command == intent && x.ResultRevision > intent.ExpectedRevision
                ? new(LanBillEditOutcome.Applied, x.ResultRevision) : null,
            cancellationToken);
    }

    public async Task<LanBillEditResult?> ChangeBillLineOptionsAsync(LanChangeBillLineOptionsCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/line-options")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanBillEditResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanBillEditResult?> FindCommittedBillLineOptionsAsync(LanChangeBillLineOptionsCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        return await PostReceiptAsync<LanChangeBillLineOptionsCommand, LanChangeBillLineOptionsReceipt, LanBillEditResult>(
            "api/v1/bills/line-options/receipt", intent, token,
            x => x.Command.CommandId == intent.CommandId && x.Command.BillId == intent.BillId &&
                x.Command.ExpectedRevision == intent.ExpectedRevision && x.Command.LineIndex == intent.LineIndex &&
                x.Command.ExpectedLineFingerprint == intent.ExpectedLineFingerprint &&
                x.Command.Selections is not null && intent.Selections is not null && x.Command.Selections.SequenceEqual(intent.Selections) && x.ResultRevision > intent.ExpectedRevision
                ? new(LanBillEditOutcome.Applied, x.ResultRevision) : null,
            cancellationToken);
    }

    public async Task<LanBillEditResult?> AddBillLineAsync(LanAddBillLineCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/add-line")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanBillEditResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanBillEditResult?> FindCommittedBillLineAdditionAsync(LanAddBillLineCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        return await PostReceiptAsync<LanAddBillLineCommand, LanAddBillLineReceipt, LanBillEditResult>(
            "api/v1/bills/add-line/receipt", intent, token,
            x => x.Command.CommandId == intent.CommandId && x.Command.BillId == intent.BillId &&
                x.Command.ExpectedRevision == intent.ExpectedRevision && x.Command.ProductId == intent.ProductId &&
                x.Command.Quantity == intent.Quantity && x.Command.Note == intent.Note &&
                x.Command.Selections is not null && intent.Selections is not null &&
                x.Command.Selections.SequenceEqual(intent.Selections) && x.ResultRevision > intent.ExpectedRevision
                ? new(LanBillEditOutcome.Applied, x.ResultRevision) : null, cancellationToken);
    }

    public async Task<LanBillEditResult?> RemoveBillLineAsync(LanRemoveBillLineCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/remove-line")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanBillEditResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanBillEditResult?> FindCommittedBillLineRemovalAsync(LanRemoveBillLineCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        return await PostReceiptAsync<LanRemoveBillLineCommand, LanRemoveBillLineReceipt, LanBillEditResult>(
            "api/v1/bills/remove-line/receipt", intent, token,
            x => x.Command == intent && x.ResultRevision > intent.ExpectedRevision
                ? new(LanBillEditOutcome.Applied, x.ResultRevision) : null, cancellationToken);
    }

    public async Task<LanSplitBillResult?> SplitBillAsync(LanSplitBillCommand command, CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/split") { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanSplitBillResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanSplitBillResult?> FindCommittedBillSplitAsync(LanSplitBillCommand intent, CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        return await PostReceiptAsync<LanSplitBillCommand, LanSplitBillReceipt, LanSplitBillResult>("api/v1/bills/split/receipt", intent, token,
            x => x.Command.CommandId == intent.CommandId && x.Command.SourceBillId == intent.SourceBillId &&
                x.Command.ExpectedSourceRevision == intent.ExpectedSourceRevision && x.Command.SourceTableId == intent.SourceTableId &&
                x.Command.ExpectedSourceTableRevision == intent.ExpectedSourceTableRevision && x.Command.TargetTableId == intent.TargetTableId &&
                x.Command.ExpectedTargetTableRevision == intent.ExpectedTargetTableRevision && x.Command.Lines.SequenceEqual(intent.Lines) &&
                x.ResultSourceRevision > intent.ExpectedSourceRevision && x.ResultTargetRevision == 1 &&
                !string.IsNullOrWhiteSpace(x.TargetBillId) && !string.IsNullOrWhiteSpace(x.TargetOrderCode) &&
                !string.IsNullOrWhiteSpace(x.ResultSourceTableRevision) && x.ResultSourceTableRevision != intent.ExpectedSourceTableRevision &&
                !string.IsNullOrWhiteSpace(x.ResultTargetTableRevision) && x.ResultTargetTableRevision != intent.ExpectedTargetTableRevision
                ? new(LanBillEditOutcome.Replayed, x.ResultSourceRevision,
                    TargetBill: new(x.TargetBillId, x.TargetOrderCode, x.ResultTargetRevision, OpenBillState.Open)) : null, cancellationToken);
    }

    public async Task<LanMergeBillResult?> MergeBillAsync(LanMergeBillCommand command, CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/merge") { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanMergeBillResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanMergeBillResult?> FindCommittedBillMergeAsync(LanMergeBillCommand intent, CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        return await PostReceiptAsync<LanMergeBillCommand, LanMergeBillReceipt, LanMergeBillResult>("api/v1/bills/merge/receipt", intent, token,
            x => x.Command == intent && x.ResultSourceRevision > intent.ExpectedSourceRevision && x.ResultTargetRevision > intent.ExpectedTargetRevision &&
                !string.IsNullOrWhiteSpace(x.ResultSourceTableRevision) && x.ResultSourceTableRevision != intent.ExpectedSourceTableRevision &&
                !string.IsNullOrWhiteSpace(x.ResultTargetTableRevision) && x.ResultTargetTableRevision != intent.ExpectedTargetTableRevision
                ? new(LanBillEditOutcome.Applied, x.ResultTargetRevision) : null, cancellationToken);
    }

    public async Task<LanTransferBillResult?> TransferBillAsync(LanTransferBillCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/transfer")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanTransferBillResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanTransferBillResult?> FindCommittedBillTransferAsync(LanTransferBillCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        return await PostReceiptAsync<LanTransferBillCommand, LanTransferBillReceipt, LanTransferBillResult>(
            "api/v1/bills/transfer/receipt", intent, token,
            x => x.Command == intent && x.ResultRevision > intent.ExpectedRevision &&
                !string.IsNullOrWhiteSpace(x.ResultSourceTableRevision) && x.ResultSourceTableRevision != intent.ExpectedSourceTableRevision &&
                !string.IsNullOrWhiteSpace(x.ResultTargetTableRevision) && x.ResultTargetTableRevision != intent.ExpectedTargetTableRevision
                ? new(LanBillEditOutcome.Applied, x.ResultRevision) : null, cancellationToken);
    }

    public async Task<LanVoidFinalLineResult?> VoidFinalLineAsync(LanVoidFinalLineCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/void-final-line")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanVoidFinalLineResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanVoidFinalLineResult?> FindCommittedFinalLineVoidAsync(LanVoidFinalLineCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        return await PostReceiptAsync<LanVoidFinalLineCommand, LanVoidFinalLineReceipt, LanVoidFinalLineResult>(
            "api/v1/bills/void-final-line/receipt", intent, token,
            x => x.Command == intent && x.ResultRevision > intent.ExpectedRevision &&
                !string.IsNullOrWhiteSpace(x.ResultTableRevision) && x.ResultTableRevision != intent.ExpectedTableRevision
                ? new(LanBillEditOutcome.Applied, x.ResultRevision) : null, cancellationToken);
    }

    public async Task<LanLockBillResult?> LockBillAsync(LanLockBillCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/lock")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanLockBillResult>(response.Content, cancellationToken).ConfigureAwait(false) : null;
    }

    public async Task<LanLockBillResult?> FindCommittedBillLockAsync(LanLockBillCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/bills/lock/{intent.CommandId:D}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return await PostReceiptAsync<LanLockBillCommand, LanLockBillReceipt, LanLockBillResult>(
                "api/v1/bills/lock/receipt", intent, token,
                x => x.Command == intent && x.ResultRevision > intent.ExpectedRevision
                    ? new(LanBillLockOutcome.Applied, x.ResultRevision) : null,
                cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        var legacy = await ReadJsonOrNullAsync<LanLockBillReceipt>(response.Content, cancellationToken).ConfigureAwait(false);
        return legacy?.Command == intent && legacy.ResultRevision > intent.ExpectedRevision
            ? new(LanBillLockOutcome.Applied, legacy.ResultRevision) : null;
    }

    public async Task<LanCashPaymentResult?> PayCashAsync(LanCashPaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/payments/cash")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanCashPaymentResult>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanCashPaymentResult?> FindCommittedCashPaymentAsync(LanCashPaymentCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/payments/cash/receipt")
        { Content = JsonContent.Create(intent) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (!response.IsSuccessStatusCode) return null;
        var result = await ReadJsonOrNullAsync<LanCashPaymentResult>(response.Content, cancellationToken).ConfigureAwait(false);
        return result is { Outcome: LanCashPaymentOutcome.Replayed } ? result : null;
    }


    public Task<LanQrSettlementResponse?> SettleQrPaymentAsync(LanCreateQrPaymentCommand command,
        CancellationToken cancellationToken = default) => SendQrSettlementAsync(command, receiptOnly: false, cancellationToken);

    public Task<LanQrSettlementResponse?> FindCommittedQrSettlementAsync(LanCreateQrPaymentCommand command,
        CancellationToken cancellationToken = default) => SendQrSettlementAsync(command, receiptOnly: true, cancellationToken);

    private async Task<LanQrSettlementResponse?> SendQrSettlementAsync(LanCreateQrPaymentCommand command,
        bool receiptOnly, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(command.BillId)
            || command.BillId.Length > 128 || command.BillId.Any(char.IsControl) || command.ExpectedBillRevision < 1) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            receiptOnly ? "api/v1/payments/qr/settle/receipt" : "api/v1/payments/qr/settle")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (receiptOnly && response.StatusCode != HttpStatusCode.OK) return null;
        if (!receiptOnly && response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.BadRequest
            or HttpStatusCode.NotFound or HttpStatusCode.Conflict or HttpStatusCode.ServiceUnavailable)) return null;
        var result = await ReadJsonOrNullAsync<LanQrSettlementResponse>(response.Content, cancellationToken).ConfigureAwait(false);
        if (result is null) return null;
        if (response.StatusCode == HttpStatusCode.OK)
        {
            if (receiptOnly ? result.Outcome != LanQrSettlementOutcome.Replayed
                : result.Outcome is not (LanQrSettlementOutcome.Applied or LanQrSettlementOutcome.Replayed)) return null;
            return result.BillId == command.BillId && result.BillRevision > command.ExpectedBillRevision
                && !string.IsNullOrWhiteSpace(result.OrderCode) && result.OrderCode.Length <= 128
                && !result.OrderCode.Any(char.IsControl) && result.Total is >= 0 and <= 1_000_000_000m
                && (result.TableId is null ? result.TableRevision is null
                    : !string.IsNullOrWhiteSpace(result.TableId) && result.TableId.Length <= 128
                      && !string.IsNullOrWhiteSpace(result.TableRevision) && result.TableRevision.Length <= 128)
                ? result : null;
        }
        var expected = response.StatusCode switch
        {
            HttpStatusCode.BadRequest => LanQrSettlementOutcome.Invalid,
            HttpStatusCode.NotFound => LanQrSettlementOutcome.Missing,
            HttpStatusCode.Conflict => LanQrSettlementOutcome.Conflict,
            _ => LanQrSettlementOutcome.Unknown
        };
        return result.Outcome == expected && result.OrderCode is null && result.BillId is null
            && result.BillRevision is null && result.TableId is null && result.TableRevision is null && result.Total is null
            ? result : null;
    }

    public async Task<LanQrRecoveryResponse?> RecoverQrPaymentAsync(LanCreateQrPaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(command.BillId)
            || command.BillId.Length > 128 || command.ExpectedBillRevision < 1) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/payments/qr/recover")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        var expected = response.StatusCode switch
        {
            HttpStatusCode.OK => LanQrRecoveryOutcome.Recorded,
            HttpStatusCode.NotFound => LanQrRecoveryOutcome.Missing,
            HttpStatusCode.Conflict => LanQrRecoveryOutcome.Conflict,
            HttpStatusCode.ServiceUnavailable => LanQrRecoveryOutcome.Unknown,
            _ => (LanQrRecoveryOutcome?)null
        };
        if (expected is null) return null;
        var result = await ReadJsonOrNullAsync<LanQrRecoveryResponse>(response.Content, cancellationToken).ConfigureAwait(false);
        if (result is null || result.Outcome != expected) return null;
        if (result.Outcome == LanQrRecoveryOutcome.Recorded)
            return !string.IsNullOrWhiteSpace(result.OrderCode) && result.OrderCode.Length <= 128
                && result.Total is >= 0 and <= 1_000_000_000m
                && result.Status is { } status && Enum.IsDefined(status) ? result : null;
        return result.OrderCode is null && result.Total is null && result.Status is null ? result : null;
    }

    public async Task<LanCashPaymentResult?> PayCheckoutAsync(LanCheckoutPaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/payments/checkout")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanCashPaymentResult>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanCashPaymentResult?> FindCommittedCheckoutPaymentAsync(LanCheckoutPaymentCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/payments/checkout/receipt")
        { Content = JsonContent.Create(intent) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (!response.IsSuccessStatusCode) return null;
        var result = await ReadJsonOrNullAsync<LanCashPaymentResult>(response.Content, cancellationToken).ConfigureAwait(false);
        return result is { Outcome: LanCashPaymentOutcome.Replayed } ? result : null;
    }


    public async Task<LanReleasePaymentResult?> ReleasePaymentAsync(LanReleasePaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/release-payment")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanReleasePaymentResult>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanReleasePaymentResult?> FindCommittedReleasePaymentAsync(LanReleasePaymentCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/release-payment/receipt")
        { Content = JsonContent.Create(intent) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (!response.IsSuccessStatusCode) return null;
        var receipt = await ReadJsonOrNullAsync<LanReleasePaymentReceipt>(response.Content, cancellationToken).ConfigureAwait(false);
        return receipt?.Command == intent
            ? new LanReleasePaymentResult(LanReleasePaymentOutcome.Replayed, receipt.BillId,
                receipt.ResultBillRevision, OpenBillState.Open, receipt.TableId,
                receipt.ResultTableRevision, receipt.TableId is null ? null : DiningTableStatus.Occupied)
            : null;
    }

    public async Task<LanCleanTableResult?> MarkCleanAsync(LanCleanTableCommand command,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/tables/mark-clean")
        {
            Content = JsonContent.Create(command)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        // A lost/ambiguous reply is NOT success. The caller must retry the same command ID
        // or query the server; a new ID could duplicate another business operation.
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await ReadJsonOrNullAsync<LanCleanTableResult>(response.Content, cancellationToken).ConfigureAwait(false)
            : null;
    }

    public async Task<LanCleanTableResult?> FindCommittedCleanAsync(LanCleanTableCommand intent,
        CancellationToken cancellationToken = default)
    {
        var token = CurrentToken;
        if (token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/tables/mark-clean/{intent.CommandId:D}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (response.StatusCode == HttpStatusCode.NotFound)
            // Do not accept another intent's committed result even if its ID, actor and shift match.
            return await PostReceiptAsync<LanCleanTableCommand, LanCleanTableReceipt, LanCleanTableResult>(
                "api/v1/tables/mark-clean/receipt", intent, token,
                x => x.Command == intent && !string.IsNullOrWhiteSpace(x.ResultRevision)
                    ? new LanCleanTableResult(LanCommandOutcome.Applied, x.ResultRevision) : null,
                cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        var legacy = await ReadJsonOrNullAsync<LanCleanTableReceipt>(response.Content, cancellationToken).ConfigureAwait(false);
        // Do not accept another intent's committed result even if its ID, actor and shift match.
        return legacy?.Command == intent && !string.IsNullOrWhiteSpace(legacy.ResultRevision)
            ? new LanCleanTableResult(LanCommandOutcome.Applied, legacy.ResultRevision)
            : null; // Null is unknown/unauthorized/mismatched, never proof that a POST failed.
    }

    // A receipt lookup is only evidence about the original intent. Null covers unknown, unauthorized,
    // missing and mismatched results; callers must never treat it as proof that the POST failed.
    // The client sends its own intent and the server answers with the committed command plus result.
    private async Task<TResult?> PostReceiptAsync<TIntent, TReceipt, TResult>(string path, TIntent intent, string token,
        Func<TReceipt, TResult?> select, CancellationToken cancellationToken)
        where TIntent : class where TReceipt : class where TResult : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        { Content = JsonContent.Create(intent) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (!response.IsSuccessStatusCode) return null;
        var receipt = await ReadJsonOrNullAsync<TReceipt>(response.Content, cancellationToken).ConfigureAwait(false);
        return receipt is null ? null : select(receipt);
    }

    private async Task<HttpResponseMessage?> SendOrNullAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try { return await _http.SendAsync(request, cancellationToken).ConfigureAwait(false); }
        catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken)) { return null; }
    }

    private async Task<HttpResponseMessage?> SendOrNullAsync(HttpRequestMessage request,
        HttpCompletionOption completionOption, CancellationToken cancellationToken)
    {
        try { return await _http.SendAsync(request, completionOption, cancellationToken).ConfigureAwait(false); }
        catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken)) { return null; }
    }

    private static async Task<T?> ReadJsonOrNullAsync<T>(HttpContent content, CancellationToken cancellationToken)
    {
        try { return await content.ReadFromJsonAsync<T>(cancellationToken).ConfigureAwait(false); }
        catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken)) { return default; }
    }

    private static bool IsTransportOrBodyError(Exception error, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested &&
        error is HttpRequestException or OperationCanceledException or IOException or JsonException or NotSupportedException;

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = CurrentToken;
        if (token is null) return;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/logout");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await SendOrNullAsync(request, cancellationToken).ConfigureAwait(false);
            if (response is not null) ClearTokenOnUnauthorized(response, token);
        }
        finally
        {
            Interlocked.CompareExchange(ref _token, null, token);
        }
    }

    private void ClearTokenOnUnauthorized(HttpResponseMessage response, string tokenUsed)
    {
        if (response.StatusCode != HttpStatusCode.Unauthorized) return;
        if (Interlocked.CompareExchange(ref _token, null, tokenUsed) != tokenUsed) return;
        var handler = Unauthorized;
        handler?.Invoke();
    }

    private static bool IsPrivateIpOrigin(Uri endpoint)
    {
        if (endpoint.HostNameType is not (UriHostNameType.IPv4 or UriHostNameType.IPv6) ||
            !IPAddress.TryParse(endpoint.DnsSafeHost, out var address)) return false;
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        {
            var octets = address.GetAddressBytes();
            return octets[0] == 10 || (octets[0] == 172 && octets[1] is >= 16 and <= 31) ||
                (octets[0] == 192 && octets[1] == 168) || (octets[0] == 169 && octets[1] == 254);
        }
        // IPv6 ULA only. Link-local scope identifiers require separate enrollment rules.
        var bytes = address.GetAddressBytes();
        return !address.IsIPv4MappedToIPv6 && (bytes[0] & 0xfe) == 0xfc;
    }

    public void Dispose()
    {
        SetToken(null);
        _serviceHttp.Dispose();
        _http.Dispose();
    }

    private sealed record LoginRequest(string Username, string Password);
    private sealed record LoginResponse(string Token);
}
