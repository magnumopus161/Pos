using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Pos.Core;

namespace Pos.Uno.Services;

/// <summary>
/// Read-only description of the running LAN Server that an operator needs in order to enrol a
/// Client: the HTTPS origin and the SHA-256 pin of the server certificate. The pin is a public
/// fingerprint, never the private key or the key password.
/// </summary>
public interface ILanServerInfo
{
    bool IsRunning { get; }
    string? Endpoint { get; }
    string? CertificateSha256 { get; }
    string? StartupError => null;
    bool RotationOffered => false;

    /// <summary>The device currently waiting on this Server for enrolment approval, if any.</summary>
    LanJoinRequestView? PendingJoin() => null;

    /// <summary>True when this build is the shop Server (only it can approve joining devices).</summary>
    bool CanApproveJoins => false;

    bool PairingEnabled => false;

    bool ApproveJoin(Guid requestId) => false;

    bool DenyJoin(Guid requestId) => false;

    bool SetPairingEnabled(bool enabled) => false;
}

/// <summary>Local and LAN-Client builds have no server to approve devices; every pairing action is inert.</summary>
internal sealed class NoLanServerInfo : ILanServerInfo
{
    public bool IsRunning => false;
    public string? Endpoint => null;
    public string? CertificateSha256 => null;
}

internal interface ILanServerBootstrap : ILanServerInfo
{
    bool IdentityRequiresRotation { get; }
    Task StartAsync(CancellationToken cancellationToken = default);
    Task RotateIdentityAsync(CancellationToken cancellationToken = default);
}

internal sealed record LanListenCandidate(
    IPAddress Address,
    string InterfaceName,
    NetworkInterfaceType InterfaceType = NetworkInterfaceType.Unknown);

internal static class LanServerListenSelector
{
    private static readonly string[] WifiPrefixes = ["wlan", "swlan", "wifi", "ap"];
    private static readonly string[] EthernetPrefixes = ["eth", "en"];

    internal static int? Tier(LanListenCandidate candidate)
    {
        var name = candidate.InterfaceName.ToLowerInvariant();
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
            .Where(candidate => !IPAddress.IsLoopback(candidate.Address) && UnoLanNetworkPolicy.IsPrivateOrLoopback(candidate.Address))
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

    internal static bool TrySelect(IEnumerable<IPAddress> candidates, out IPAddress? address, out string? error) =>
        TrySelect(candidates.Select(candidate => new LanListenCandidate(candidate, "wlan0")), out address, out error);

    internal static IEnumerable<LanListenCandidate> CurrentDeviceCandidates() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up &&
                          adapter.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses
            .Select(unicast => new LanListenCandidate(unicast.Address, adapter.Name, adapter.NetworkInterfaceType)));
}
