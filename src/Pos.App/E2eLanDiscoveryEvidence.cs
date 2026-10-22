#if DEBUG && ANDROID
using System.Net;
using System.Net.NetworkInformation;
using Pos.Core;

namespace Pos.App;

/// <summary>Observational, bounded counters for the dedicated Android discovery test package only.</summary>
internal static class E2eLanDiscoveryEvidence
{
    private const string TestPackage = "com.beansandbills.pos.lane2e";
    private const string Tag = "PosLanDiscoveryE2E";
    private const int MaximumSampledInterfaces = 32;

    internal static void BeforeSnapshot()
    {
        try
        {
            if (!IsDedicatedPackage()) return;
            // A separate read-only snapshot, not proof that discovery sent or received a packet.
            var interfaces = NetworkInterface.GetAllNetworkInterfaces().Take(MaximumSampledInterfaces + 1).ToArray();
            var sample = interfaces.Take(MaximumSampledInterfaces).ToArray();
            var up = 0;
            var wireless = 0;
            var ethernet = 0;
            var unknown = 0;
            var other = 0;
            var stableWifi = 0;
            var unknownStableWifi = 0;
            var privateV4 = 0;
            var usableMask = 0;
            foreach (var nic in sample)
            {
                if (nic.OperationalStatus == OperationalStatus.Up) up++;
                switch (nic.NetworkInterfaceType)
                {
                    case NetworkInterfaceType.Wireless80211: wireless++; break;
                    case NetworkInterfaceType.Ethernet: ethernet++; break;
                    case NetworkInterfaceType.Unknown: unknown++; break;
                    default: other++; break;
                }
                var stable = IsStableWifiName(nic.Name);
                if (stable) stableWifi++;
                if (stable && nic.NetworkInterfaceType == NetworkInterfaceType.Unknown) unknownStableWifi++;
                // Bound address sampling as well; no names, addresses or masks are retained in evidence.
                foreach (var address in nic.GetIPProperties().UnicastAddresses.Take(32))
                {
                    if (!LanDiscovery.IsAllowedAddress(address.Address, LanNetworkPolicy.IsPrivateOrLoopback) ||
                        IPAddress.IsLoopback(address.Address)) continue;
                    privateV4++;
                    if (HasUsableMask(address.IPv4Mask)) usableMask++;
                }
            }
            var targets = LanDiscovery.GetBroadcastTargets(LanNetworkPolicy.IsPrivateOrLoopback).Count;
            TryLog($"snapshot=before;nicSample={sample.Length};truncated={interfaces.Length > MaximumSampledInterfaces};up={up};wireless={wireless};ethernet={ethernet};unknown={unknown};other={other};stableWifi={stableWifi};unknownStableWifi={unknownStableWifi};privateV4={privateV4};usableMask={usableMask};targets={targets}");
        }
        catch (Exception error) { TryRecordError("before", error); }
    }

    internal static void AfterResult(LanDiscoveryResult result)
    {
        try
        {
            if (!IsDedicatedPackage()) return;
            TryLog($"snapshot=after;status={(int)result.Status};candidates={Math.Clamp(result.Candidates.Count, 0, LanDiscovery.MaximumCandidates)}");
        }
        catch (Exception error) { TryRecordError("after", error); }
    }

    private static bool IsDedicatedPackage() => string.Equals(
        Microsoft.Maui.ApplicationModel.AppInfo.Current.PackageName, TestPackage, StringComparison.Ordinal);

    private static bool IsStableWifiName(string name)
    {
        var lower = name.ToLowerInvariant();
        foreach (var prefix in new[] { "wlan", "swlan", "wifi", "ap" })
            if (lower.StartsWith(prefix, StringComparison.Ordinal) && lower.Length > prefix.Length &&
                lower.AsSpan(prefix.Length).IndexOfAnyExceptInRange('0', '9') < 0) return true;
        return false;
    }

    private static bool HasUsableMask(IPAddress? mask)
    {
        if (mask is null || mask.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
        var bits = string.Concat(mask.GetAddressBytes().Select(value => Convert.ToString(value, 2).PadLeft(8, '0')));
        var prefix = bits.IndexOf('0');
        return prefix is >= 1 and <= 30 && !bits[prefix..].Contains('1');
    }

    private static void TryRecordError(string stage, Exception error)
    {
        try
        {
            if (!IsDedicatedPackage()) return;
            TryLog($"snapshot={stage};errorType={error.GetType().Name};hresult=0x{error.HResult:X8}");
        }
        catch { /* Evidence must never change discovery behavior. */ }
    }

    private static void TryLog(string counters)
    {
        try { Android.Util.Log.Info(Tag, counters); }
        catch { /* Evidence must never change discovery behavior. */ }
    }
}
#endif
