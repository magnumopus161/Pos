using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Pos.Core;

namespace Pos.Uno.Services;

public static class UnoLanNetworkPolicy
{
    public static bool IsPrivateOrLoopback(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168)
                || (bytes[0] == 169 && bytes[1] == 254);
        }
        return address.IsIPv6UniqueLocal;
    }
}

public enum UnoPairJoinOutcome
{
    Enrolled,
    NoWindow,
    Denied,
    Expired,
    Failed
}

public sealed record UnoPairJoinResult(UnoPairJoinOutcome Outcome, LanPairingEnrollment? Enrollment);

/// <summary>
/// Pure <see cref="HttpClient"/> + SRP6a bootstrap pairing transport bound to the observed TLS certificate SHA-256.
/// Contains zero MAUI dependency so it runs identically across Pos.Uno targets and unit tests.
/// </summary>
public sealed class UnoLanPairingTransport : IDisposable
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 12 };
    private readonly HttpClient _http;
    private readonly Uri _origin;
    private string? _observedPin;

    public UnoLanPairingTransport(string endpoint, string? scannedPin = null)
    {
        if (!LanDiscovery.TryValidateEndpoint(endpoint, UnoLanNetworkPolicy.IsPrivateOrLoopback, out var origin))
            throw new ArgumentException("Địa chỉ máy chủ LAN HTTPS nội bộ không hợp lệ.", nameof(endpoint));

        _origin = origin!;
        _observedPin = scannedPin;
        var handler = new HttpClientHandler
        {
            UseProxy = false,
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
            {
                if (certificate is null) return false;
                var pin = Convert.ToHexString(SHA256.HashData(certificate.RawData));
                if (_observedPin is null)
                {
                    _observedPin = pin;
                    return true;
                }
                return string.Equals(_observedPin, pin, StringComparison.OrdinalIgnoreCase);
            }
        };
        _http = new HttpClient(handler)
        {
            BaseAddress = _origin,
            Timeout = TimeSpan.FromSeconds(8)
        };
    }

    public async Task<UnoPairJoinResult> PairJoinAsync(string deviceName, CancellationToken token)
    {
        var ticket = await PostAsync<LanJoinRequestCommand, LanJoinTicketReply>(
            "api/v1/pairing/request",
            new LanJoinRequestCommand(deviceName),
            token).ConfigureAwait(false);
        if (ticket is null || ticket.RequestId == Guid.Empty)
            return new(UnoPairJoinOutcome.NoWindow, null);

        var command = new LanJoinStatusCommand(ticket.RequestId);
        for (var attempt = 0; attempt < 60; attempt++)
        {
            token.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromSeconds(2), token).ConfigureAwait(false);
            var status = await PostAsync<LanJoinStatusCommand, LanJoinStatusReply>(
                "api/v1/pairing/request/status",
                command,
                token).ConfigureAwait(false);
            if (status is null) continue;
            if (status.State == LanJoinStatusReply.Denied) return new(UnoPairJoinOutcome.Denied, null);
            if (status.State == LanJoinStatusReply.Unknown) return new(UnoPairJoinOutcome.Expired, null);
            if (status.State != LanJoinStatusReply.Approved) continue;

            if (status.Hint is not { } hint || status.Otp6 is not { } otp || !SameIdentity(hint.Endpoint, hint.CertificateSha256))
                return new(UnoPairJoinOutcome.Failed, null);

            var client = new LanPairingClient(hint, otp);
            var begin = await PostAsync<LanPairingBeginRequest, LanPairingBeginReply>(
                "api/v1/pairing/begin",
                client.BeginRequest,
                token).ConfigureAwait(false);
            if (begin is null) return new(UnoPairJoinOutcome.Failed, null);

            var evidence = client.ComputeEvidence(begin);
            if (evidence is null) return new(UnoPairJoinOutcome.Failed, null);

            var proof = await PostAsync<LanPairingEvidenceRequest, LanPairingEvidenceReply>(
                "api/v1/pairing/prove",
                evidence,
                token).ConfigureAwait(false);
            var enrollment = proof is null ? null : client.VerifyServerEvidence(proof);
            return enrollment is null
                ? new(UnoPairJoinOutcome.Failed, null)
                : new(UnoPairJoinOutcome.Enrolled, enrollment);
        }

        return new(UnoPairJoinOutcome.Expired, null);
    }

    private bool SameIdentity(string endpoint, string pin)
        => Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)
           && uri == _origin
           && string.Equals(pin, _observedPin, StringComparison.OrdinalIgnoreCase);

    private async Task<T?> PostAsync<TRequest, T>(string path, TRequest request, CancellationToken token)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(request, options: Json)
        };
        using var reply = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        return await ReadAsync<T>(reply, token).ConfigureAwait(false);
    }

    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken token)
    {
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 8192)
            return default;
        using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var buffer = new byte[8193];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), token).ConfigureAwait(false);
            if (read == 0) break;
            length += read;
        }
        if (length > 8192) return default;
        return JsonSerializer.Deserialize<T>(buffer.AsSpan(0, length), Json);
    }

    public void Dispose() => _http.Dispose();
}
