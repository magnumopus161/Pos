using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Pos.Core;

namespace Pos.App;

internal enum PairJoinOutcome { Enrolled, NoWindow, Denied, Expired, Failed }

internal sealed record PairJoinResult(PairJoinOutcome Outcome, LanPairingEnrollment? Enrollment);

/// <summary>Bootstrap only: no account password, bearer or business command is sent on this channel.
/// OTP trust is established by SRP proofs bound to the observed certificate, never TOFU.</summary>
internal sealed class LanPairingTransport : IDisposable
{
    private readonly HttpClient _http;
    private string? _observedPin;
    private readonly Uri _origin;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 12 };
    internal LanPairingTransport(string endpoint, string? scannedPin = null)
    {
        if (!LanDiscovery.TryValidateEndpoint(endpoint, LanNetworkPolicy.IsPrivateOrLoopback, out var origin))
            throw new ArgumentException("Invalid private HTTPS origin.");
        _origin = origin!;
        _observedPin = scannedPin;
        var handler = new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false };
        handler.ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
        {
            if (certificate is null) return false;
            var pin = Convert.ToHexString(SHA256.HashData(certificate.RawData));
            if (_observedPin is null) { _observedPin = pin; return true; }
            return string.Equals(_observedPin, pin, StringComparison.OrdinalIgnoreCase);
        };
        _http = new(handler) { BaseAddress = _origin, Timeout = TimeSpan.FromSeconds(8) };
    }
    internal async Task<LanPairingEnrollment?> PairOtpAsync(string otp, CancellationToken token)
    {
        var hint = await GetAsync<LanPairingHint>("api/v1/pairing/hint", token);
        if (hint is null || !SameIdentity(hint.Endpoint, hint.CertificateSha256)) return null;
        var client = new LanPairingClient(hint, otp);
        var begin = await PostAsync<LanPairingBeginRequest, LanPairingBeginReply>("api/v1/pairing/begin", client.BeginRequest, token);
        if (begin is null) return null;
        var evidence = client.ComputeEvidence(begin);
        if (evidence is null) return null;
        var proof = await PostAsync<LanPairingEvidenceRequest, LanPairingEvidenceReply>("api/v1/pairing/prove", evidence, token);
        return proof is null ? null : client.VerifyServerEvidence(proof);
    }
    internal async Task<LanPairingEnrollment?> PairQrAsync(LanPairingQrCommand command, CancellationToken token)
    {
        if (!SameIdentity(command.Endpoint, command.CertificateSha256)) return null;
        var result = await PostAsync<LanPairingQrCommand, LanPairingEnrollment>("api/v1/pairing/qr", command, token);
        return result is not null && SameIdentity(result.Endpoint, result.CertificateSha256) ? result : null;
    }

    /// <summary>
    /// One-tap enrolment: ask to join inside the operator-opened window, then wait for the operator's decision.
    /// The approved secret arrives exactly once, is used for the same SRP proof, and is never shown to anyone.
    /// </summary>
    internal async Task<PairJoinResult> PairJoinAsync(string deviceName, CancellationToken token)
    {
        var ticket = await PostAsync<LanJoinRequestCommand, LanJoinTicketReply>("api/v1/pairing/request",
            new(deviceName), token);
        if (ticket is null || ticket.RequestId == Guid.Empty) return new(PairJoinOutcome.NoWindow, null);
        var command = new LanJoinStatusCommand(ticket.RequestId);
        // Two-minute request lifetime on the server; poll a little under it so a slow answer is not lost.
        for (var attempt = 0; attempt < 60; attempt++)
        {
            token.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromSeconds(2), token);
            var status = await PostAsync<LanJoinStatusCommand, LanJoinStatusReply>("api/v1/pairing/request/status", command, token);
            if (status is null) continue;
            if (status.State == LanJoinStatusReply.Denied) return new(PairJoinOutcome.Denied, null);
            if (status.State == LanJoinStatusReply.Unknown) return new(PairJoinOutcome.Expired, null);
            if (status.State != LanJoinStatusReply.Approved) continue;
            if (status.Hint is not { } hint || status.Otp6 is not { } otp || !SameIdentity(hint.Endpoint, hint.CertificateSha256))
                return new(PairJoinOutcome.Failed, null);
            var client = new LanPairingClient(hint, otp);
            var begin = await PostAsync<LanPairingBeginRequest, LanPairingBeginReply>("api/v1/pairing/begin", client.BeginRequest, token);
            if (begin is null) return new(PairJoinOutcome.Failed, null);
            var evidence = client.ComputeEvidence(begin);
            if (evidence is null) return new(PairJoinOutcome.Failed, null);
            var proof = await PostAsync<LanPairingEvidenceRequest, LanPairingEvidenceReply>("api/v1/pairing/prove", evidence, token);
            var enrollment = proof is null ? null : client.VerifyServerEvidence(proof);
            return enrollment is null ? new(PairJoinOutcome.Failed, null) : new(PairJoinOutcome.Enrolled, enrollment);
        }
        return new(PairJoinOutcome.Expired, null);
    }
    private bool SameIdentity(string endpoint, string pin) =>
        Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri == _origin &&
        string.Equals(pin, _observedPin, StringComparison.OrdinalIgnoreCase);
    private async Task<T?> GetAsync<T>(string path, CancellationToken token)
    {
        using var reply = await _http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, token);
        return await ReadAsync<T>(reply, token);
    }
    private async Task<T?> PostAsync<TRequest, T>(string path, TRequest request, CancellationToken token)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(request, options: Json) };
        using var reply = await _http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, token);
        return await ReadAsync<T>(reply, token);
    }
    private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken token)
    {
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > 8192) return default;
        using var stream = await response.Content.ReadAsStreamAsync(token);
        var buffer = new byte[8193];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), token);
            if (read == 0) break;
            length += read;
        }
        if (length > 8192) return default;
        return JsonSerializer.Deserialize<T>(buffer.AsSpan(0, length), Json);
    }
    public void Dispose() => _http.Dispose();
}
