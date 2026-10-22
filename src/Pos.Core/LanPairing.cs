using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Agreement.Srp;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;
using Org.BouncyCastle.Security;

namespace Pos.Core;

// These DTOs are enrollment-only, not login credentials or authorization tokens.
public sealed record LanPairingHint(Guid GenerationId, string Endpoint, string CertificateSha256, DateTimeOffset ExpiresAt);
public sealed record LanPairingEnrollment(string Endpoint, string CertificateSha256);
public sealed record LanPairingIssuance(Guid GenerationId, string Endpoint, string CertificateSha256,
    string Otp6, DateTimeOffset ExpiresAt, string QrTokenHex)
{
    public LanPairingHint Hint => new(GenerationId, Endpoint, CertificateSha256, ExpiresAt);
    // Display ONLY on the physical server. Never put this payload in discovery or a public GET.
    public LanPairingQrCommand ToQrPayload() => new(GenerationId, Endpoint, CertificateSha256, QrTokenHex);
    public override string ToString() => "LanPairingIssuance [redacted]";
}
public sealed record LanPairingBeginRequest(Guid GenerationId, string ClientPublicAHex);
public sealed record LanPairingBeginReply(Guid ChallengeId, LanPairingHint Hint, string SaltHex, string ServerPublicBHex);
public sealed record LanPairingEvidenceRequest(Guid GenerationId, Guid ChallengeId, string ClientEvidenceM1Hex)
{
    public override string ToString() => "LanPairingEvidenceRequest [redacted]";
}
public sealed record LanPairingEvidenceReply(Guid ChallengeId, string ServerEvidenceM2Hex)
{
    public override string ToString() => "LanPairingEvidenceReply [redacted]";
}
public sealed record LanPairingQrCommand(Guid GenerationId, string Endpoint, string CertificateSha256, string QrTokenHex){
    public override string ToString() => "LanPairingQrCommand [redacted]";
    public string ToPayload() => JsonSerializer.Serialize(this);
    public static bool TryParseQrPayload(string? payload, out LanPairingQrCommand? command)
    {
        command = null;
        if (payload is null || payload.Length is < 1 or > 1024) return false;
        try
        {
            // Refuse duplicates/unknown fields to avoid parser disagreement at this trust boundary.
            using var document = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 2 });
            if (document.RootElement.ValueKind != JsonValueKind.Object) return false;
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in document.RootElement.EnumerateObject())
                if (property.Name is not (nameof(GenerationId) or nameof(Endpoint) or nameof(CertificateSha256) or nameof(QrTokenHex)) ||
                    !names.Add(property.Name)) return false;
            if (names.Count != 4) return false;
            var parsed = JsonSerializer.Deserialize<LanPairingQrCommand>(payload);
            if (parsed is null || parsed.GenerationId == Guid.Empty ||
                PairingEncoding.Endpoint(parsed.Endpoint) != parsed.Endpoint ||
                PairingEncoding.Pin(parsed.CertificateSha256) != parsed.CertificateSha256 ||
                !PairingEncoding.TryBytes(parsed.QrTokenHex, 32, out _)) return false;
            command = parsed;
            return true;
        }
        catch (JsonException) { return false; }
        catch (ArgumentException) { return false; }
    }
}

public enum LanJoinState { Pending, Approved, Denied }

/// <summary>Display-only view of the one device currently asking to enrol. Carries no secret.</summary>
public sealed record LanJoinRequestView(Guid RequestId, string DeviceName, DateTimeOffset ReceivedAt, LanJoinState State);

/// <summary>Acknowledges that a join request was accepted for consideration. Carries no secret.</summary>
public sealed record LanJoinTicket(Guid RequestId, string DeviceName);

/// <summary>
/// The one-time secret handed to a client after the operator approves its request. The approval replaces
/// the human typing the six digits; the secret itself still never appears in discovery or a public GET.
/// </summary>
public sealed record LanJoinApproval(Guid RequestId, string Otp6)
{
    public override string ToString() => "LanJoinApproval [redacted]";
}

/// <summary>
/// Client asks to enrol while the operator-opened window is open. Carries no secret and no SRP value: the
/// client only knows the six digits after the operator approves, so its public value is sent with Begin.
/// </summary>
public sealed record LanJoinRequestCommand(string DeviceName);
public sealed record LanJoinTicketReply(Guid RequestId, string DeviceName);

/// <summary>Client polls its own request. The reply carries the approved secret exactly once.</summary>
public sealed record LanJoinStatusCommand(Guid RequestId);
public sealed record LanJoinStatusReply(string State, LanPairingHint? Hint, string? Otp6)
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Denied = "denied";
    public const string Unknown = "unknown";
    public override string ToString() => $"LanJoinStatusReply [{State}]";
}

/// <summary>
/// Ephemeral, fixed-group SRP-6a enrollment using BouncyCastle's RFC5054 3072-bit group and SHA256.
/// Discovery is untrusted. OTP and verifier are never transport fields. This is not independently audited.
/// Host routes must bound JSON bodies, explicitly authorize Issue on the physical server, never log
/// enrollment bodies, and never interpret pairing success as login or business authorization.
/// </summary>
public sealed class LanPairingServer : IDisposable
{
    public const int MaximumBegins = 5;
    public const int MaximumAttempts = 5;
    /// <summary>How many join requests may be accepted per minute, so a prompt cannot be spammed.</summary>
    public const int MaximumJoinRequestsPerMinute = 6;
    /// <summary>Shortest gap between two accepted requests, so a repeated ask cannot flicker the prompt.</summary>
    public static readonly TimeSpan MinimumJoinInterval = TimeSpan.FromSeconds(3);
    /// <summary>How long a client's join request stays valid before it must ask again.</summary>
    public static readonly TimeSpan JoinLifetime = TimeSpan.FromMinutes(2);
    public const int MaximumDeviceNameLength = 64;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private readonly object gate = new();
    private readonly TimeProvider time;
    private State? current;
    private bool pairingEnabled = true;
    private string? serverEndpoint;
    private string? serverPin;
    private readonly Queue<DateTimeOffset> requestTimes = new();
    private Join? join;
    private bool disposed;


    // One device at a time: a newer request replaces a still-pending older one so a stalled client cannot
    // hold the slot, and expiry is checked on every read.
    private sealed class Join(Guid id, string deviceName, DateTimeOffset receivedAt)
    {
        public readonly Guid Id = id;
        public readonly string DeviceName = deviceName;
        public readonly DateTimeOffset ReceivedAt = receivedAt;
        public LanJoinState State = LanJoinState.Pending;
        // Held only between approval and the single hand-over, then zeroed.
        public byte[]? Otp;
    }

    private sealed class State(LanPairingHint hint, byte[] salt, BigInteger verifier, byte[] qrToken)
    {
        public readonly LanPairingHint Hint = hint;
        public readonly byte[] Salt = salt;
        public readonly BigInteger Verifier = verifier;
        public readonly byte[] QrToken = qrToken;
        public readonly Dictionary<Guid, Srp6Server> Pending = new();
        public int Begins;
        public int Attempts;
    }

    public LanPairingServer(TimeProvider? timeProvider = null) => time = timeProvider ?? TimeProvider.System;

    // Only an explicit physical-server/operator action may call this; no automatic reissuance on failure.
    public LanPairingIssuance Issue(string endpoint, string pin)
    {
        var normalizedEndpoint = PairingEncoding.Endpoint(endpoint);
        var normalizedPin = PairingEncoding.Pin(pin);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            // A typed code and a pending join prompt are mutually exclusive: issuing a code clears the prompt.
            ClearJoin();
            return IssueLocked(normalizedEndpoint, normalizedPin);
        }
    }

    // Caller holds the gate. Invalidates any previous generation; leaves the one-tap hand-over state alone.
    private LanPairingIssuance IssueLocked(string normalizedEndpoint, string normalizedPin)
    {
        Invalidate();
        var hint = new LanPairingHint(Guid.NewGuid(), normalizedEndpoint, normalizedPin, time.GetUtcNow() + Lifetime);
        var otp = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var password = Encoding.ASCII.GetBytes(otp);
        var salt = RandomNumberGenerator.GetBytes(32);
        var qr = RandomNumberGenerator.GetBytes(32);
        try
        {
            var generator = new Srp6VerifierGenerator();
            generator.Init(PairingEncoding.Group.N, PairingEncoding.Group.G, new Sha256Digest());
            var verifier = generator.GenerateVerifier(salt, PairingEncoding.Identity(hint), password);
            current = new State(hint, salt, verifier, qr);
            return new(hint.GenerationId, hint.Endpoint, hint.CertificateSha256, otp, hint.ExpiresAt, Convert.ToHexString(qr));
        }
        finally { CryptographicOperations.ZeroMemory(password); }
    }

    // Public hint has no OTP, QR token or verifier. Null means explicit operator issuance is needed.
    public LanPairingHint? GetHint()
    {
        lock (gate) return Active()?.Hint;
    }

    /// <summary>
    /// Records the server's own pairing identity once, so a join request can be accepted and approved without
    /// an operator having to arm anything first. Called by the host with its own origin and certificate pin.
    /// </summary>
    public void Configure(string endpoint, string pin)
    {
        var normalizedEndpoint = PairingEncoding.Endpoint(endpoint);
        var normalizedPin = PairingEncoding.Pin(pin);
        lock (gate) { serverEndpoint = normalizedEndpoint; serverPin = normalizedPin; }
    }

    /// <summary>
    /// Shop-level switch for accepting new devices. On by default; turning it off drops any pending request so
    /// no prompt can be raised while the shop is not enrolling.
    /// </summary>
    public bool PairingEnabled
    {
        get { lock (gate) return pairingEnabled; }
        set { lock (gate) { pairingEnabled = value; if (!value) ClearJoin(); } }
    }

    /// <summary>The device currently asking to enrol, or null. Display-only.</summary>
    public LanJoinRequestView? PendingJoin()
    {
        lock (gate)
        {
            var current = LiveJoin();
            return current is null ? null : new(current.Id, current.DeviceName, current.ReceivedAt, current.State);
        }
    }

    /// <summary>
    /// Registers a client that asks to enrol. Only the display name is validated: the client cannot produce a
    /// public SRP value before the operator approves and hands it the secret.
    ///
    /// A request is what raises the prompt on the server, so accepting one must be cheap for the honest client
    /// and bounded for anyone else: one live request at a time (the newest replaces a stalled one), a short
    /// debounce between accepted requests, and a per-minute cap.
    /// </summary>
    public LanJoinTicket? RequestJoin(string? deviceName)
    {
        var name = NormalizeDeviceName(deviceName);
        lock (gate)
        {
            if (disposed || !pairingEnabled || serverEndpoint is null || serverPin is null || name is null) return null;
            var now = time.GetUtcNow();
            while (requestTimes.Count > 0 && now - requestTimes.Peek() >= TimeSpan.FromMinutes(1)) requestTimes.Dequeue();
            if (requestTimes.Count >= MaximumJoinRequestsPerMinute) return null;
            if (join is not null && now - join.ReceivedAt < MinimumJoinInterval) return null;
            requestTimes.Enqueue(now);
            join = new(Guid.NewGuid(), name, now);
            return new(join.Id, name);
        }
    }

    /// <summary>
    /// Operator approval. Generates the one-time secret internally (never displayed, never typed) and arms
    /// exactly one SRP generation for that request.
    /// </summary>
    public bool ApproveJoin(Guid requestId)
    {
        lock (gate)
        {
            var current = LiveJoin();
            if (current is null || current.Id != requestId || current.State != LanJoinState.Pending) return false;
            if (serverEndpoint is null || serverPin is null) return false;
            var issuance = IssueLocked(serverEndpoint, serverPin);
            current.Otp = Encoding.ASCII.GetBytes(issuance.Otp6);
            current.State = LanJoinState.Approved;
            return true;
        }
    }

    public bool DenyJoin(Guid requestId)
    {
        lock (gate)
        {
            var current = LiveJoin();
            if (current is null || current.Id != requestId || current.State != LanJoinState.Pending) return false;
            current.State = LanJoinState.Denied;
            return true;
        }
    }

    /// <summary>
    /// Hands the approved secret to the requesting client exactly once; the server-side copy is zeroed on
    /// hand-over. Returns null while pending, after denial, after expiry, or on a second call.
    /// </summary>
    public LanJoinApproval? TakeApproval(Guid requestId)
    {
        lock (gate)
        {
            var current = LiveJoin();
            if (current is null || current.Id != requestId || current.State != LanJoinState.Approved || current.Otp is null) return null;
            var otp = Encoding.ASCII.GetString(current.Otp);
            try { return new(current.Id, otp); }
            finally
            {
                CryptographicOperations.ZeroMemory(current.Otp);
                current.Otp = null;
            }
        }
    }

    private Join? LiveJoin()
    {
        if (join is null) return null;
        if (time.GetUtcNow() >= join.ReceivedAt + JoinLifetime) { ClearJoin(); return null; }
        return join;
    }

    private void ClearJoin()
    {
        if (join?.Otp is { } otp) CryptographicOperations.ZeroMemory(otp);
        join = null;
    }

    private static string? NormalizeDeviceName(string? value)
    {
        if (value is null) return null;
        var trimmed = value.Trim();
        if (trimmed.Length is < 1 or > MaximumDeviceNameLength || trimmed.Any(char.IsControl)) return null;
        return trimmed;
    }

    public LanPairingBeginReply? Begin(LanPairingBeginRequest? request)
    {
        lock (gate)
        {
            var state = Active();
            if (state is null || request is null || request.GenerationId != state.Hint.GenerationId) return null;
            // GLOBAL budget: every candidate, including malformed A, spends a slot. No IP-keyed map.
            if (state.Begins >= MaximumBegins || state.Attempts >= MaximumAttempts || state.Pending.Count >= MaximumBegins) return null;
            state.Begins++;
            if (!PairingEncoding.TryNumber(request.ClientPublicAHex, 384, out var a)) return null;
            try
            {
                var srp = new Srp6Server();
                srp.Init(PairingEncoding.Group.N, PairingEncoding.Group.G, state.Verifier, new Sha256Digest(), new SecureRandom());
                var b = srp.GenerateServerCredentials();
                // Vetted BC validates A mod N != 0, including A=0 and A=N. No custom SRP arithmetic.
                srp.CalculateSecret(a);
                var id = Guid.NewGuid();
                state.Pending.Add(id, srp);
                return new(id, state.Hint, Convert.ToHexString(state.Salt), PairingEncoding.Hex(b, 384));
            }
            catch (CryptoException) { return null; }
            catch (ArgumentException) { return null; }
        }
    }

    public LanPairingEvidenceReply? VerifyEvidenceMessage(LanPairingEvidenceRequest? request)
    {
        lock (gate)
        {
            var state = Active();
            if (state is null || request is null || request.GenerationId != state.Hint.GenerationId ||
                !state.Pending.Remove(request.ChallengeId, out var srp)) return null;
            // Removal is BEFORE parsing or proof verification: every challenge is single-attempt.
            if (++state.Attempts > MaximumAttempts) { Invalidate(); return null; }
            if (!PairingEncoding.TryNumber(request.ClientEvidenceM1Hex, 32, out var m1)) return null;
            try
            {
                if (!srp.VerifyClientEvidenceMessage(m1)) return null;
                var reply = new LanPairingEvidenceReply(request.ChallengeId, PairingEncoding.Hex(srp.CalculateServerEvidenceMessage(), 32));
                Invalidate(); // Winner invalidates OTP, QR and every other pending challenge atomically.
                return reply;
            }
            catch (CryptoException) { return null; }
            catch (ArgumentException) { return null; }
        }
    }

    // The QR was scanned from the physical server, so it pins TLS BEFORE this command is sent.
    // Configure only after a successful response matching the scanned endpoint/pin. Never send OTP here.
    public LanPairingEnrollment? ConsumeQr(LanPairingQrCommand? command)
    {
        lock (gate)
        {
            var state = Active();
            if (state is null || command is null || command.GenerationId != state.Hint.GenerationId) return null;
            if (++state.Attempts > MaximumAttempts) { Invalidate(); return null; }
            if (!string.Equals(command.Endpoint, state.Hint.Endpoint, StringComparison.Ordinal) ||
                !string.Equals(command.CertificateSha256, state.Hint.CertificateSha256, StringComparison.Ordinal) ||
                !PairingEncoding.TryBytes(command.QrTokenHex, 32, out var token)) return null;
            try
            {
                if (!CryptographicOperations.FixedTimeEquals(token, state.QrToken)) return null;
                var result = new LanPairingEnrollment(state.Hint.Endpoint, state.Hint.CertificateSha256);
                Invalidate();
                return result;
            }
            finally { CryptographicOperations.ZeroMemory(token); }
        }
    }

    private State? Active()
    {
        if (disposed) return null;
        if (current is not null && time.GetUtcNow() >= current.Hint.ExpiresAt) Invalidate();
        return current;
    }
    private void Invalidate()
    {
        if (current is null) return;
        CryptographicOperations.ZeroMemory(current.QrToken);
        CryptographicOperations.ZeroMemory(current.Salt);
        current.Pending.Clear();
        current = null; // BC immutable big integers are GC-managed; no secret persistence or logging.
    }
    public void Cancel() { lock (gate) { Invalidate(); ClearJoin(); } }
    public void Dispose() { lock (gate) { Invalidate(); ClearJoin(); disposed = true; } }
}

/// <summary>One attempt per instance. Accept a certificate pin only after mutual SRP evidence succeeds.</summary>
public sealed class LanPairingClient : IDisposable
{
    private readonly object gate = new();
    private readonly LanPairingHint hint;
    private readonly TimeProvider time;
    private byte[]? password;
    private DeferredSaltClient? srp;
    private Guid challenge;
    private bool evidenceComputed;
    private bool finished;
    public LanPairingBeginRequest BeginRequest { get; }

    // SRP A does not depend on salt/password. Retain BC's generated private value while deferred
    // salt supplies x, using its supported extension point; ALL SRP math remains in vetted BC.
    private sealed class DeferredSaltClient : Srp6Client
    {
        private BigInteger? privateValue;
        protected override BigInteger SelectPrivateValue() => privateValue ??= base.SelectPrivateValue();
    }

    public LanPairingClient(LanPairingHint hint, string otp6, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(hint);
        if (!PairingEncoding.ValidHint(hint)) throw new ArgumentException("Invalid pairing hint.", nameof(hint));
        if (otp6 is null || otp6.Length != 6 || otp6.Any(c => c < '0' || c > '9'))
            throw new ArgumentException("OTP must contain six ASCII digits.", nameof(otp6));
        this.hint = hint;
        time = timeProvider ?? TimeProvider.System;
        password = Encoding.ASCII.GetBytes(otp6);
        srp = new DeferredSaltClient();
        srp.Init(PairingEncoding.Group.N, PairingEncoding.Group.G, new Sha256Digest(), new SecureRandom());
        var a = srp.GenerateClientCredentials(new byte[32], PairingEncoding.Identity(hint), password);
        BeginRequest = new(hint.GenerationId, PairingEncoding.Hex(a, 384));
    }

    public LanPairingEvidenceRequest? ComputeEvidence(LanPairingBeginReply? reply)
    {
        lock (gate)
        {
            if (finished || evidenceComputed) return null;
            evidenceComputed = true; // Even malformed replies cannot restart this ephemeral attempt.
            if (reply is null || reply.ChallengeId == Guid.Empty || reply.Hint != hint ||
                time.GetUtcNow() >= hint.ExpiresAt ||
                !PairingEncoding.TryBytes(reply.SaltHex, 32, out var salt) ||
                !PairingEncoding.TryNumber(reply.ServerPublicBHex, 384, out var b)) { Finish(); return null; }
            try
            {
                var a = srp!.GenerateClientCredentials(salt, PairingEncoding.Identity(hint), password!);
                if (PairingEncoding.Hex(a, 384) != BeginRequest.ClientPublicAHex) { Finish(); return null; }
                srp.CalculateSecret(b);
                challenge = reply.ChallengeId;
                return new(hint.GenerationId, challenge, PairingEncoding.Hex(srp.CalculateClientEvidenceMessage(), 32));
            }
            catch (CryptoException) { Finish(); return null; }
            catch (ArgumentException) { Finish(); return null; }
            finally { if (password is not null) CryptographicOperations.ZeroMemory(password); password = null; }
        }
    }

    public LanPairingEnrollment? VerifyServerEvidence(LanPairingEvidenceReply? reply)
    {
        lock (gate)
        {
            if (finished || !evidenceComputed || challenge == Guid.Empty) return null;
            try
            {
                if (reply is null || reply.ChallengeId != challenge || time.GetUtcNow() >= hint.ExpiresAt ||
                    !PairingEncoding.TryNumber(reply.ServerEvidenceM2Hex, 32, out var m2) ||
                    !srp!.VerifyServerEvidenceMessage(m2)) return null;
                return new(hint.Endpoint, hint.CertificateSha256);
            }
            catch (CryptoException) { return null; }
            catch (ArgumentException) { return null; }
            finally { Finish(); }
        }
    }

    private void Finish()
    {
        finished = true;
        if (password is not null) CryptographicOperations.ZeroMemory(password);
        password = null;
        srp = null;
    }
    public void Dispose() { lock (gate) Finish(); }
}

internal static class PairingEncoding
{
    internal static readonly Srp6GroupParameters Group = Srp6StandardGroups.rfc5054_3072;
    internal static string Endpoint(string value)
    {
        if (value is null || value.Length is < 1 or > 256 || value.Any(char.IsControl) ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
            uri.Host.Length == 0 || uri.UserInfo.Length != 0 || uri.AbsolutePath != "/" ||
            uri.Query.Length != 0 || uri.Fragment.Length != 0)
            throw new ArgumentException("Invalid pairing endpoint.", nameof(value));
        return uri.GetLeftPart(UriPartial.Authority);
    }
    internal static string Pin(string value)
    {
        if (!TryBytes(value, 32, out _)) throw new ArgumentException("Invalid certificate SHA256 pin.", nameof(value));
        return value.ToUpperInvariant();
    }
    internal static bool ValidHint(LanPairingHint hint)
    {
        try { return hint.GenerationId != Guid.Empty && Endpoint(hint.Endpoint) == hint.Endpoint && Pin(hint.CertificateSha256) == hint.CertificateSha256; }
        catch (ArgumentException) { return false; }
    }
    internal static byte[] Identity(LanPairingHint hint) => Encoding.UTF8.GetBytes(
        "pos.lan.pairing.srp6.v1\n" + hint.GenerationId.ToString("D") + "\n" + hint.Endpoint + "\n" + hint.CertificateSha256);
    internal static bool TryBytes(string? hex, int bytes, out byte[] value)
    {
        value = Array.Empty<byte>();
        if (hex is null || hex.Length != bytes * 2 || hex.Any(c => !Uri.IsHexDigit(c))) return false;
        value = Convert.FromHexString(hex);
        return true;
    }
    internal static bool TryNumber(string? hex, int bytes, out BigInteger value)
    {
        value = BigInteger.Zero;
        if (!TryBytes(hex, bytes, out var raw)) return false;
        value = new BigInteger(1, raw);
        return true;
    }
    internal static string Hex(BigInteger value, int bytes) => Convert.ToHexString(value.ToByteArrayUnsigned()).PadLeft(bytes * 2, '0');
}
