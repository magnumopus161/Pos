using System.Net;
using Pos.Uno.Services;

namespace Pos.Uno.Tests.Migrated;

public sealed class LanServerListenSelectorTests
{
    private static IPAddress Ip(string value) => IPAddress.Parse(value);

    [Theory]
    [InlineData("192.168.1.20")]
    [InlineData("10.0.2.15")]
    [InlineData("172.16.5.9")]
    public void Single_private_ipv4_is_selected(string address)
    {
        var ok = LanServerListenSelector.TrySelect([Ip("127.0.0.1"), Ip(address), Ip("::1")], out var selected, out var error);

        Assert.True(ok);
        Assert.Equal(Ip(address), selected);
        Assert.Null(error);
    }

    [Fact]
    public void Public_loopback_link_local_and_ipv6_candidates_fail_closed()
    {
        var ok = LanServerListenSelector.TrySelect(
            [Ip("8.8.8.8"), Ip("127.0.0.1"), Ip("169.254.10.2"), Ip("fe80::1"), Ip("fd00::2"), IPAddress.Any], out var selected, out var error);

        Assert.False(ok);
        Assert.Null(selected);
        Assert.Contains("Không tìm thấy địa chỉ mạng LAN riêng", error);
    }

    [Fact]
    public void Ambiguous_private_candidates_are_never_guessed()
    {
        var ok = LanServerListenSelector.TrySelect([Ip("192.168.1.20"), Ip("10.1.1.5")], out var selected, out var error);

        Assert.False(ok);
        Assert.Null(selected);
        Assert.Contains("nhiều địa chỉ", error);
    }

    [Fact]
    public void Duplicate_reports_of_the_same_address_are_one_candidate()
    {
        var ok = LanServerListenSelector.TrySelect([Ip("192.168.1.20"), Ip("192.168.1.20")], out var selected, out _);

        Assert.True(ok);
        Assert.Equal(Ip("192.168.1.20"), selected);
    }

    private static LanListenCandidate On(string name, string address) => new(Ip(address), name);

    [Fact]
    public void Wifi_wins_over_ethernet_on_the_android_emulator_layout()
    {
        var ok = LanServerListenSelector.TrySelect([On("eth0", "10.0.2.15"), On("wlan0", "10.0.2.16")], out var selected, out _);

        Assert.True(ok);
        Assert.Equal(Ip("10.0.2.16"), selected);
    }

    [Fact]
    public void Mobile_data_private_address_never_competes_with_wifi()
    {
        var ok = LanServerListenSelector.TrySelect(
            [On("rmnet_data0", "10.99.1.2"), On("wlan0", "192.168.1.5"), On("tun0", "10.8.0.2")], out var selected, out _);

        Assert.True(ok);
        Assert.Equal(Ip("192.168.1.5"), selected);
    }

    [Fact]
    public void Mobile_data_alone_is_not_a_shop_network()
    {
        Assert.False(LanServerListenSelector.TrySelect([On("rmnet_data0", "10.99.1.2"), On("ccmni1", "10.5.5.5")], out var selected, out var error));
        Assert.Null(selected);
        Assert.Contains("Không tìm thấy", error);
    }

    [Fact]
    public void Ethernet_only_device_uses_ethernet()
    {
        Assert.True(LanServerListenSelector.TrySelect([On("eth0", "192.168.0.50")], out var selected, out _));
        Assert.Equal(Ip("192.168.0.50"), selected);
    }

    [Fact]
    public void Two_wifi_addresses_on_one_device_fail_closed()
    {
        Assert.False(LanServerListenSelector.TrySelect([On("wlan0", "192.168.1.5"), On("wlan1", "10.1.1.9")], out var selected, out var error));
        Assert.Null(selected);
        Assert.Contains("cùng loại", error);
    }

    [Theory]
    [InlineData("enterprise-vpn")]
    [InlineData("apple-tunnel")]
    [InlineData("wlan0vpn")]
    [InlineData("eth-tunnel")]
    public void Unknown_interfaces_require_an_exact_numbered_lan_name(string name)
    {
        Assert.False(LanServerListenSelector.TrySelect([On(name, "10.0.0.5")], out var selected, out _));
        Assert.Null(selected);
    }

    [Fact]
    public void Tunnel_type_cannot_be_overridden_by_a_wifi_like_name()
    {
        var tunnel = new LanListenCandidate(Ip("10.0.0.5"), "wlan0", System.Net.NetworkInformation.NetworkInterfaceType.Tunnel);
        Assert.False(LanServerListenSelector.TrySelect([tunnel], out var selected, out _));
        Assert.Null(selected);
    }

    [Fact]
    public void Empty_candidate_list_fails_closed()
    {
        Assert.False(LanServerListenSelector.TrySelect(Array.Empty<IPAddress>(), out var selected, out var error));
        Assert.Null(selected);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}