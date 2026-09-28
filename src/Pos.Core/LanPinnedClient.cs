using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
namespace Pos.Core;

/// <summary>
/// Portable in-memory pinned HTTPS client. Accepts explicit local/private IP origins only;
/// neither Windows nor Android auto-discovers a host or trusts a new certificate.
/// Not registered by MAUI or used for POS business operations.
/// </summary>
public sealed class LanPinnedClient : IDisposable
{
    private readonly HttpClient _http;
    private string? _token;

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
    }

    public async Task<bool> HealthAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync("api/v1/health", cancellationToken);
        if (!response.IsSuccessStatusCode) return false;
        var health = await response.Content.ReadFromJsonAsync<LanHealthResponse>(cancellationToken);
        return LanProtocol.IsCompatible(health);
    }

    public async Task<bool> LoginAsync(string username, string password, CancellationToken cancellationToken = default)
    {
        _token = null;
        // A pinned certificate alone does not establish a compatible business protocol.
        if (!await HealthAsync(cancellationToken)) return false;
        using var response = await _http.PostAsJsonAsync("api/v1/login", new LoginRequest(username, password), cancellationToken);
        if (!response.IsSuccessStatusCode) return false;
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>(cancellationToken);
        if (login?.Token is not { Length: 43 } token) return false;
        _token = token;
        return true;
    }

    public async Task<LanActor?> MeAsync(CancellationToken cancellationToken = default)
    {
        if (_token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<LanActor>(cancellationToken)
            : null;
    }

    public async Task<LanTablesSnapshot?> TablesAsync(CancellationToken cancellationToken = default)
    {
        if (_token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/tables");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<LanTablesSnapshot>(cancellationToken)
            : null;
    }

    public async Task<LanMenuSnapshot?> MenuAsync(CancellationToken cancellationToken = default)
    {
        if (_token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/menu");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<LanMenuSnapshot>(cancellationToken)
            : null;
    }

    public async Task<LanActiveBillsSnapshot?> ActiveBillsAsync(CancellationToken cancellationToken = default)
    {
        if (_token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, "api/v1/bills/active");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<LanActiveBillsSnapshot>(cancellationToken)
            : null;
    }

    public async Task<LanBillDetail?> BillDetailAsync(string id, CancellationToken cancellationToken = default)
    {
        if (_token is null || string.IsNullOrWhiteSpace(id) || id.Length > 128) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/bills/detail?id={Uri.EscapeDataString(id)}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode
            ? await response.Content.ReadFromJsonAsync<LanBillDetail>(cancellationToken)
            : null;
    }

    /// <summary>Wait up to eight seconds for an authoritative newer bill revision; null means unknown/unchanged.</summary>
    public async Task<LanBillRevision?> WaitForBillRevisionAsync(string id, int afterRevision,
        CancellationToken cancellationToken = default)
    {
        if (_token is null || string.IsNullOrWhiteSpace(id) || id.Length > 128 || afterRevision < 0) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get,
            $"api/v1/bills/revision?id={Uri.EscapeDataString(id)}&afterRevision={afterRevision}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NoContent) return null;
        var revision = await response.Content.ReadFromJsonAsync<LanBillRevision>(cancellationToken);
        return revision is { } update && update.BillId == id && update.Revision > afterRevision ? update : null;
    }

    public async Task<LanCreateBillResult?> CreatePlainBillAsync(LanCreatePlainBillCommand command,
        CancellationToken cancellationToken = default)
    {
        if (_token is null || command.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/plain")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        // Conflict is authoritative; a failed/missing reply is unknown, never success.
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await response.Content.ReadFromJsonAsync<LanCreateBillResult>(cancellationToken) : null;
    }

    public async Task<LanCreateBillResult?> FindCommittedPlainBillAsync(LanCreatePlainBillCommand intent,
        CancellationToken cancellationToken = default)
    {
        if (_token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/plain/receipt")
        { Content = JsonContent.Create(intent) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        var receipt = await response.Content.ReadFromJsonAsync<LanCreateBillResult>(cancellationToken);
        return receipt is { Outcome: LanCreateBillOutcome.Replayed, Revision: 1 } &&
            !string.IsNullOrWhiteSpace(receipt.BillId) && !string.IsNullOrWhiteSpace(receipt.OrderCode)
            ? receipt : null; // Server checks entire original intent and actor/shift before returning it.
    }

    public async Task<LanBillEditResult?> ChangeBillQuantityAsync(LanChangeBillQuantityCommand command,
        CancellationToken cancellationToken = default)
    {
        if (_token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/quantity")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await response.Content.ReadFromJsonAsync<LanBillEditResult>(cancellationToken) : null;
    }

    public async Task<LanBillEditResult?> FindCommittedBillQuantityAsync(LanChangeBillQuantityCommand intent,
        CancellationToken cancellationToken = default)
    {
        if (_token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/bills/quantity/{intent.CommandId:D}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        var receipt = await response.Content.ReadFromJsonAsync<LanChangeBillQuantityReceipt>(cancellationToken);
        return receipt?.Command == intent && receipt.ResultRevision > intent.ExpectedRevision
            ? new(LanBillEditOutcome.Applied, receipt.ResultRevision) : null;
    }

    public async Task<LanLockBillResult?> LockBillAsync(LanLockBillCommand command,
        CancellationToken cancellationToken = default)
    {
        if (_token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/bills/lock")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await response.Content.ReadFromJsonAsync<LanLockBillResult>(cancellationToken) : null;
    }

    public async Task<LanLockBillResult?> FindCommittedBillLockAsync(LanLockBillCommand intent,
        CancellationToken cancellationToken = default)
    {
        if (_token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/bills/lock/{intent.CommandId:D}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        var receipt = await response.Content.ReadFromJsonAsync<LanLockBillReceipt>(cancellationToken);
        return receipt?.Command == intent && receipt.ResultRevision > intent.ExpectedRevision
            ? new(LanBillLockOutcome.Applied, receipt.ResultRevision) : null;
    }

    public async Task<LanCleanTableResult?> MarkCleanAsync(LanCleanTableCommand command,
        CancellationToken cancellationToken = default)
    {
        if (_token is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/tables/mark-clean")
        {
            Content = JsonContent.Create(command)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        // A lost/ambiguous reply is NOT success. The caller must retry the same command ID
        // or query the server; a new ID could duplicate another business operation.
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Conflict
            ? await response.Content.ReadFromJsonAsync<LanCleanTableResult>(cancellationToken)
            : null;
    }

    public async Task<LanCleanTableResult?> FindCommittedCleanAsync(LanCleanTableCommand intent,
        CancellationToken cancellationToken = default)
    {
        if (_token is null || intent.CommandId == Guid.Empty) return null;
        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/v1/tables/mark-clean/{intent.CommandId:D}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode) return null;
        var receipt = await response.Content.ReadFromJsonAsync<LanCleanTableReceipt>(cancellationToken);
        // Do not accept another intent's committed result even if its ID, actor and shift match.
        return receipt?.Command == intent && !string.IsNullOrWhiteSpace(receipt.ResultRevision)
            ? new LanCleanTableResult(LanCommandOutcome.Applied, receipt.ResultRevision)
            : null; // Null is unknown/unauthorized/mismatched, never proof that a POST failed.
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        var token = _token;
        _token = null;
        if (token is null) return;
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/logout");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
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
        _token = null;
        _http.Dispose();
    }

    private sealed record LoginRequest(string Username, string Password);
    private sealed record LoginResponse(string Token);
}
