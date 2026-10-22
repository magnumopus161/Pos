using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pos.Core;

public enum LanDiscoveryRole { Local, Client, Server }
public enum LanDiscoveryStatus { Found, NoResponse, Unavailable, Disabled }

/// <summary>Untrusted UI hint only. Never use this record as enrolment, TLS trust or authentication.</summary>
public sealed record LanDiscoveryCandidate(Uri Endpoint, string DisplayName, Guid ServerInstanceId, int ProtocolVersion);
public sealed record LanDiscoveryResult(LanDiscoveryStatus Status, IReadOnlyList<LanDiscoveryCandidate> Candidates, string? Explanation);
public sealed record LanDiscoveryStartResult(LanDiscoveryStatus Status, LanDiscoveryResponder? Responder, string? Explanation);
public sealed record LanDiscoveryTarget(IPAddress LocalAddress, IPAddress BroadcastAddress);

/// <summary>Bounded, unauthenticated discovery; secure pairing remains a completely separate operation.</summary>
public static class LanDiscovery
{
    public const int Port = 45873;
    public const int ProtocolVersion = 2;
    public const int MaximumDatagramBytes = 2048;
    public const int MaximumCandidates = 32;
    public const int MaximumDisplayNameCharacters = 80;
    public static readonly TimeSpan MaximumTimeout = TimeSpan.FromSeconds(3);
    public const string NetworkExplanation = "Discovery is unavailable or no server replied. Check Windows Firewall UDP 45873, the Server listen address, Wi-Fi client isolation and that both devices share the same LAN. Manual secure pairing is still available; discovery does not establish trust.";
    private const string Marker = "pos-lan-discovery";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { MaxDepth = 8 };
    private sealed record Packet(string Kind, string Service, int ProtocolVersion, string Nonce,
        string? Endpoint = null, string? DisplayName = null, Guid? ServerInstanceId = null);

    // Core cannot depend on Pos.App. Composition MUST inject LanNetworkPolicy.IsPrivateOrLoopback.
    public static bool IsAllowedAddress(IPAddress address, Func<IPAddress, bool> privateAddressPolicy)
    {
        ArgumentNullException.ThrowIfNull(privateAddressPolicy);
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        var privateLiteral = b[0] == 127 || b[0] == 10 ||
            (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
        return privateLiteral && privateAddressPolicy(address);
    }

    public static bool TryValidateEndpoint(string? value, Func<IPAddress, bool> privateAddressPolicy, out Uri? endpoint)
    {
        endpoint = null;
        if (value is null || value.Length > 256 || !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0 || uri.Query.Length != 0 ||
            uri.Fragment.Length != 0 || uri.AbsolutePath != "/" || uri.Port is < 1 or > 65535 ||
            uri.HostNameType != UriHostNameType.IPv4 || !IPAddress.TryParse(uri.Host, out var address) ||
            !IsAllowedAddress(address, privateAddressPolicy)) return false;
        // Do not accept URI canonicalization of integer/octal/shorthand IP literals.
        var authority = value[8..].Split('/')[0];
        var host = authority.Split(':')[0];
        if (!string.Equals(host, address.ToString(), StringComparison.Ordinal)) return false;
        endpoint = uri;
        return true;
    }

    public static string SanitizeDisplayName(string? value)
    {
        var result = new StringBuilder(MaximumDisplayNameCharacters);
        foreach (var rune in (value ?? "").EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) continue;
            if (result.Length + rune.Utf16SequenceLength > MaximumDisplayNameCharacters) break;
            result.Append(rune.ToString());
        }
        return result.ToString().Trim();
    }

    public static string CreateNonce() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
    private static bool ValidNonce(string? nonce) => nonce is { Length: 32 } && nonce.All(Uri.IsHexDigit);
    public static byte[] EncodeQuery(string nonce)
    {
        if (!ValidNonce(nonce)) throw new ArgumentException("Invalid discovery nonce.", nameof(nonce));
        return JsonSerializer.SerializeToUtf8Bytes(new Packet("query", Marker, ProtocolVersion, nonce), Json);
    }
    public static bool TryReadQuery(ReadOnlyMemory<byte> bytes, out string? nonce)
    {
        nonce = null;
        var packet = ReadPacket(bytes);
        if (packet is not { Kind: "query", Service: Marker, ProtocolVersion: ProtocolVersion } || !ValidNonce(packet.Nonce) ||
            packet.Endpoint is not null || packet.DisplayName is not null || packet.ServerInstanceId is not null) return false;
        nonce = packet.Nonce;
        return true;
    }
    public static byte[] EncodeResponse(string nonce, Uri endpoint, string displayName, Guid instanceId,
        Func<IPAddress, bool> privateAddressPolicy)
    {
        if (!ValidNonce(nonce) || instanceId == Guid.Empty || !TryValidateEndpoint(endpoint.AbsoluteUri, privateAddressPolicy, out _))
            throw new ArgumentException("Invalid discovery response metadata.");
        return JsonSerializer.SerializeToUtf8Bytes(new Packet("response", Marker, ProtocolVersion, nonce,
            endpoint.AbsoluteUri, SanitizeDisplayName(displayName), instanceId), Json);
    }
    public static bool TryReadResponse(ReadOnlyMemory<byte> bytes, string expectedNonce, IPAddress source,
        Func<IPAddress, bool> privateAddressPolicy, out LanDiscoveryCandidate? candidate)
    {
        candidate = null;
        var packet = ReadPacket(bytes);
        if (!ValidNonce(expectedNonce) || packet is not { Kind: "response", Service: Marker, ProtocolVersion: ProtocolVersion } ||
            !string.Equals(packet.Nonce, expectedNonce, StringComparison.Ordinal) || packet.ServerInstanceId is not { } id || id == Guid.Empty ||
            !TryValidateEndpoint(packet.Endpoint, privateAddressPolicy, out var endpoint) ||
            !IPAddress.Parse(endpoint!.Host).Equals(source)) return false;
        candidate = new(endpoint, SanitizeDisplayName(packet.DisplayName), id, ProtocolVersion);
        return true;
    }
    private static Packet? ReadPacket(ReadOnlyMemory<byte> bytes)
    {
        if (bytes.Length is 0 or > MaximumDatagramBytes) return null;
        try { return JsonSerializer.Deserialize<Packet>(bytes.Span, Json); }
        catch (JsonException) { return null; }
    }

    // Two bounded re-sends (cumulative 0.7 s and 1.5 s) of the same query within the 3 s discovery deadline.
    private static readonly TimeSpan[] ResendDelays = [TimeSpan.FromMilliseconds(700), TimeSpan.FromMilliseconds(800)];
    private static readonly string[] WifiNamePrefixes = ["wlan", "swlan", "wifi", "ap"];
    private static readonly string[] EthernetNamePrefixes = ["eth", "en"];

    /// <summary>
    /// Explicit interface types win. Only <see cref="NetworkInterfaceType.Unknown"/> (what Android's .NET reports for
    /// <c>wlan0</c>, observed on a real device) may fall back to Android's stable interface names, and only for an
    /// exact prefix plus numeric suffix: a Tunnel/Ppp/mobile interface named like Wi-Fi is never eligible.
    /// </summary>
    public static bool IsEligibleInterface(NetworkInterfaceType type, string? name, bool allowAndroidNameFallback = false)
    {
        if (type is NetworkInterfaceType.Wireless80211 or NetworkInterfaceType.Ethernet) return true;
        if (type != NetworkInterfaceType.Unknown || !allowAndroidNameFallback || string.IsNullOrEmpty(name)) return false;
        var lower = name.ToLowerInvariant();
        return WifiNamePrefixes.Concat(EthernetNamePrefixes).Any(prefix =>
            lower.Length > prefix.Length && lower.StartsWith(prefix, StringComparison.Ordinal) &&
            lower.AsSpan(prefix.Length).IndexOfAnyExceptInRange('0', '9') < 0);
    }

    public static IReadOnlyList<LanDiscoveryTarget> GetBroadcastTargets(Func<IPAddress, bool> privateAddressPolicy)
    {
        var targets = new List<LanDiscoveryTarget>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up || !IsEligibleInterface(nic.NetworkInterfaceType, nic.Name, allowAndroidNameFallback: OperatingSystem.IsAndroid())) continue;
            var name = (nic.Name + " " + nic.Description).ToLowerInvariant();
            if (new[] { "vpn", "tunnel", "wireguard", "tailscale", "zerotier", "tap", "tun", "virtual", "hyper-v", "docker", "wsl", "loopback" }.Any(name.Contains)) continue;
            foreach (var unicast in nic.GetIPProperties().UnicastAddresses)
            {
                var ip = unicast.Address;
                if (!IsAllowedAddress(ip, privateAddressPolicy) || IPAddress.IsLoopback(ip) || unicast.IPv4Mask is not { } mask) continue;
                var a = ip.GetAddressBytes();
                var m = mask.GetAddressBytes();
                var bits = string.Concat(m.Select(b => Convert.ToString(b, 2).PadLeft(8, '0')));
                var prefix = bits.IndexOf('0');
                if (prefix is < 1 or > 30 || bits[prefix..].Contains('1')) continue;
                var broadcast = new IPAddress(a.Zip(m, (b, n) => (byte)(b | ~n)).ToArray());
                if (!targets.Any(t => t.LocalAddress.Equals(ip))) targets.Add(new(ip, broadcast));
                if (targets.Count == MaximumCandidates) return targets;
            }
        }
        return targets;
    }

    public static Task<LanDiscoveryResult> DiscoverAsync(LanDiscoveryRole role, Func<IPAddress, bool> privateAddressPolicy,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        DiscoverCoreAsync(role, privateAddressPolicy, timeout, null, cancellationToken);

    /// <summary>Unit network test seam only; production discovery never sends loopback queries.</summary>
    public static Task<LanDiscoveryResult> DiscoverLoopbackForTestAsync(Func<IPAddress, bool> privateAddressPolicy,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        DiscoverCoreAsync(LanDiscoveryRole.Client, privateAddressPolicy, timeout,
            [new(IPAddress.Loopback, IPAddress.Loopback)], cancellationToken);

    private static async Task<LanDiscoveryResult> DiscoverCoreAsync(LanDiscoveryRole role, Func<IPAddress, bool> policy,
        TimeSpan? timeout, IReadOnlyList<LanDiscoveryTarget>? testTargets, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (role == LanDiscoveryRole.Local) return new(LanDiscoveryStatus.Disabled, [], "LAN discovery is disabled for Local role.");
        var duration = timeout ?? MaximumTimeout;
        if (duration <= TimeSpan.Zero || duration > MaximumTimeout) throw new ArgumentOutOfRangeException(nameof(timeout));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(duration);
        var candidates = new Dictionary<string, LanDiscoveryCandidate>(StringComparer.Ordinal);
        var gate = new object();
        var failures = 0;
        try
        {
            var targets = testTargets ?? GetBroadcastTargets(policy);
            if (targets.Count == 0) return new(LanDiscoveryStatus.Unavailable, [], NetworkExplanation);
            var nonce = CreateNonce();
            var query = EncodeQuery(nonce);
            await Task.WhenAll(targets.Select(async target =>
            {
                try
                {
                    using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
                    socket.Bind(new IPEndPoint(target.LocalAddress, 0));
                    var destination = new IPEndPoint(target.BroadcastAddress, Port);
                    await socket.SendToAsync(query, SocketFlags.None, destination, deadline.Token);
                    // Measured on a real Wi-Fi LAN (Android client, Windows Server): a single broadcast datagram was
                    // lost in roughly one search in four. Re-send the SAME query (same nonce) a bounded number of
                    // times inside the existing deadline; duplicates collapse by endpoint and the responder is rate-limited.
                    using var targetStop = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
                    var resends = Task.Run(async () =>
                    {
                        try
                        {
                            foreach (var delay in ResendDelays)
                            {
                                await Task.Delay(delay, targetStop.Token).ConfigureAwait(false);
                                await socket.SendToAsync(query, SocketFlags.None, destination, targetStop.Token).ConfigureAwait(false);
                            }
                        }
                        catch (OperationCanceledException) { }
                        catch (ObjectDisposedException) { }
                        catch (SocketException) { }
                    });
                    try
                    {
                        var buffer = new byte[MaximumDatagramBytes + 1];
                        while (!deadline.IsCancellationRequested)
                        {
                            var received = await socket.ReceiveFromAsync(buffer.AsMemory(), SocketFlags.None,
                                new IPEndPoint(IPAddress.Any, 0), deadline.Token);
                            var source = (IPEndPoint)received.RemoteEndPoint;
                            if (source.Port != Port || !TryReadResponse(buffer.AsMemory(0, received.ReceivedBytes), nonce, source.Address, policy, out var hint)) continue;
                            lock (gate)
                            {
                                var key = hint!.Endpoint.AbsoluteUri;
                                if (candidates.Count < MaximumCandidates && !candidates.ContainsKey(key)) candidates.Add(key, hint);
                            }
                        }
                    }
                    finally
                    {
                        // Never dispose the socket under an in-flight resend; stop only THIS target's resends.
                        await targetStop.CancelAsync().ConfigureAwait(false);
                        await resends.ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (deadline.IsCancellationRequested) { }
                catch (SocketException) { Interlocked.Increment(ref failures); }
            }));
        }
        catch (NetworkInformationException) { failures++; }
        catch (SocketException) { failures++; }
        cancellationToken.ThrowIfCancellationRequested();
        // A socket failure is unavailable, never a synthetic or partial trusted candidate.
        if (failures != 0) return new(LanDiscoveryStatus.Unavailable, [], NetworkExplanation);
        return new(candidates.Count > 0 ? LanDiscoveryStatus.Found : LanDiscoveryStatus.NoResponse,
            candidates.Values.ToArray(), candidates.Count > 0 ? null : NetworkExplanation);
    }
}

/// <summary>One UDP responder bound only to the actual HTTPS listen IP. No wildcard/public listener.</summary>
public sealed class LanDiscoveryResponder : IAsyncDisposable
{
    private readonly Socket _socket;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _loop;
    private readonly Uri _endpoint;
    private readonly string _name;
    private readonly Guid _id;
    private readonly Func<IPAddress, bool> _policy;
    private int _disposed;
    private int _unavailable;
    public bool IsUnavailable => Volatile.Read(ref _unavailable) != 0;
    public string? Explanation => IsUnavailable ? LanDiscovery.NetworkExplanation : null;

    private LanDiscoveryResponder(Socket socket, Uri endpoint, string name, Guid id, Func<IPAddress, bool> policy)
    {
        _socket = socket; _endpoint = endpoint; _name = LanDiscovery.SanitizeDisplayName(name); _id = id; _policy = policy;
        _loop = RunAsync();
    }
    public static LanDiscoveryStartResult TryStart(LanDiscoveryRole role, IPAddress actualListenAddress, Uri endpoint,
        string displayName, Guid serverInstanceId, Func<IPAddress, bool> privateAddressPolicy)
    {
        if (role != LanDiscoveryRole.Server) return new(LanDiscoveryStatus.Disabled, null, "Only the LAN Server role responds to discovery.");
        if (!LanDiscovery.IsAllowedAddress(actualListenAddress, privateAddressPolicy) || serverInstanceId == Guid.Empty ||
            !LanDiscovery.TryValidateEndpoint(endpoint.AbsoluteUri, privateAddressPolicy, out var validated) ||
            !IPAddress.Parse(validated!.Host).Equals(actualListenAddress))
            return new(LanDiscoveryStatus.Unavailable, null, "Discovery requires the actual private IPv4 HTTPS listen address.");
        Socket? socket = null;
        try
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Bind(new IPEndPoint(actualListenAddress, LanDiscovery.Port));
            return new(LanDiscoveryStatus.Found, new(socket, validated, displayName, serverInstanceId, privateAddressPolicy), null);
        }
        catch (SocketException)
        {
            socket?.Dispose();
            return new(LanDiscoveryStatus.Unavailable, null, LanDiscovery.NetworkExplanation);
        }
    }
    private async Task RunAsync()
    {
        var buffer = new byte[LanDiscovery.MaximumDatagramBytes + 1];
        long lastResponse = 0;
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var received = await _socket.ReceiveFromAsync(buffer.AsMemory(), SocketFlags.None,
                    new IPEndPoint(IPAddress.Any, 0), _stop.Token);
                var source = (IPEndPoint)received.RemoteEndPoint;
                if (!LanDiscovery.IsAllowedAddress(source.Address, _policy) ||
                    !LanDiscovery.TryReadQuery(buffer.AsMemory(0, received.ReceivedBytes), out var nonce)) continue;
                var now = Stopwatch.GetTimestamp();
                // Global ten-per-second cap: bounded state even under spoofed source floods.
                if (lastResponse != 0 && Stopwatch.GetElapsedTime(lastResponse, now) < TimeSpan.FromMilliseconds(100)) continue;
                lastResponse = now;
                var response = LanDiscovery.EncodeResponse(nonce!, _endpoint, _name, _id, _policy);
                await _socket.SendToAsync(response, SocketFlags.None, source, _stop.Token);
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (ObjectDisposedException) when (_stop.IsCancellationRequested) { }
        catch (SocketException) { if (!_stop.IsCancellationRequested) Interlocked.Exchange(ref _unavailable, 1); }
    }
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        await _stop.CancelAsync();
        _socket.Dispose();
        await _loop.ConfigureAwait(false);
        _stop.Dispose();
    }
}
