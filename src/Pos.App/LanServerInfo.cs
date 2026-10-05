using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Pos.App;

/// <summary>
/// Read-only description of the running LAN Server that an operator needs in order to enrol a
/// Client: the HTTPS origin and the SHA-256 pin of the server certificate. The pin is a public
/// fingerprint, never the private key or the key password.
/// </summary>
internal interface ILanServerInfo
{
    bool IsRunning { get; }
    string? Endpoint { get; }
    string? CertificateSha256 { get; }
    string? StartupError => null;

    /// <summary>True when a retained identity cannot serve the current address and the operator may
    /// explicitly regenerate it. Regeneration forces every enrolled Client to enrol again.</summary>
    bool RotationOffered => false;
}

/// <summary>
/// The listen lifecycle the Android bootstrap drives. Kept narrow so the bootstrap can be tested
/// without constructing a real listener.
/// </summary>
internal interface ILanServerBootstrap : ILanServerInfo
{
    bool IdentityRequiresRotation { get; }
    Task StartAsync(CancellationToken cancellationToken = default);
    Task RotateIdentityAsync(CancellationToken cancellationToken = default);
}

/// <summary>An IPv4 address together with the network interface that reports it.</summary>
internal sealed record LanListenCandidate(IPAddress Address, string InterfaceName, NetworkInterfaceType InterfaceType = NetworkInterfaceType.Unknown);

/// <summary>
/// Chooses the address a LAN Server listens on when no explicit <c>--lan-listen</c> argument can be
/// supplied (Android has no command line). The result is always a private literal IP; a wildcard,
/// public or ambiguous result fails closed so the Server never opens a surprise network surface.
/// Wi-Fi is preferred, then Ethernet. Mobile-data, VPN, tunnel and unknown interfaces are never used,
/// because carrier networks also hand out private (CGNAT) addresses that no shop device can reach.
/// </summary>
internal static class LanServerListenSelector
{
    private static readonly string[] WifiPrefixes = ["wlan", "swlan", "wifi", "ap"];
    private static readonly string[] EthernetPrefixes = ["eth", "en"];

    /// <summary>0 = Wi-Fi, 1 = Ethernet, null = not a usable shop-LAN interface.</summary>
    internal static int? Tier(LanListenCandidate candidate)
    {
        var name = candidate.InterfaceName.ToLowerInvariant();
        // Explicit interface types override names. Only Unknown may use Android's stable naming
        // fallback; a Tunnel called "wlan0" must never become an allowed Wi-Fi interface.
        if (candidate.InterfaceType == NetworkInterfaceType.Wireless80211) return 0;
        if (candidate.InterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet) return 1;
        if (candidate.InterfaceType != NetworkInterfaceType.Unknown) return null;
        if (WifiPrefixes.Any(prefix => MatchesInterfaceName(name, prefix))) return 0;
        if (EthernetPrefixes.Any(prefix => MatchesInterfaceName(name, prefix))) return 1;
        return null;
    }

    private static bool MatchesInterfaceName(string name, string prefix) =>
        name.StartsWith(prefix, StringComparison.Ordinal) && name.Length > prefix.Length &&
        name.AsSpan(prefix.Length).IndexOfAnyExceptInRange('0', '9') < 0;

    internal static bool TrySelect(IEnumerable<LanListenCandidate> candidates, out IPAddress? address, out string? error)
    {
        var usable = candidates
            .Where(candidate => candidate.Address.AddressFamily == AddressFamily.InterNetwork)
            .Where(candidate => !IPAddress.IsLoopback(candidate.Address) && LanNetworkPolicy.IsPrivateOrLoopback(candidate.Address))
            // 169.254.0.0/16 is link-local self-assigned (no DHCP); it is not a usable LAN address.
            .Where(candidate => candidate.Address.GetAddressBytes() is not [169, 254, ..])
            .Select(candidate => (candidate.Address, Tier: Tier(candidate)))
            .Where(candidate => candidate.Tier is not null)
            .ToArray();
        var best = usable.Length == 0 ? [] : usable.Where(c => c.Tier == usable.Min(x => x.Tier)).Select(c => c.Address).Distinct().ToArray();
        if (best.Length == 1)
        {
            address = best[0];
            error = null;
            return true;
        }

        address = null;
        error = best.Length == 0
            ? "Không tìm thấy địa chỉ mạng LAN riêng. Hãy kết nối Wi-Fi hoặc LAN rồi mở lại ứng dụng."
            : "Máy có nhiều địa chỉ mạng LAN cùng loại; chưa thể tự chọn an toàn. Chỉ để lại một kết nối mạng rồi mở lại ứng dụng.";
        return false;
    }

    /// <summary>Address-only convenience for callers that cannot identify the interface; all are treated as Wi-Fi.</summary>
    internal static bool TrySelect(IEnumerable<IPAddress> candidates, out IPAddress? address, out string? error) =>
        TrySelect(candidates.Select(candidate => new LanListenCandidate(candidate, "wlan0")), out address, out error);

    /// <summary>Up, non-loopback IPv4 unicast addresses of this device with their interfaces.</summary>
    internal static IEnumerable<LanListenCandidate> CurrentDeviceCandidates() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                          adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses
            .Select(unicast => new LanListenCandidate(unicast.Address, adapter.Name, adapter.NetworkInterfaceType)));
}
