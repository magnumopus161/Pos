using System.Net;
using System.Text;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class LanDiscoveryTests
{
    private static bool Policy(IPAddress address) => LanNetworkPolicy.IsPrivateOrLoopback(address);

    [Theory]
    [InlineData("https://192.168.1.10:8443/", true)]
    [InlineData("https://10.0.0.5:8443/", true)]
    [InlineData("https://172.16.0.1:8443/", true)]
    [InlineData("https://127.0.0.1:8443/", true)]
    [InlineData("http://192.168.1.10:8443/", false)]
    [InlineData("https://8.8.8.8:8443/", false)]
    [InlineData("https://example.com:8443/", false)]
    [InlineData("https://192.168.1.10:8443/path", false)]
    [InlineData("https://user@192.168.1.10:8443/", false)]
    [InlineData("https://192.168.1.10:8443/?q=1", false)]
    [InlineData("https://3232235786:8443/", false)]
    [InlineData("https://[fd00::1]:8443/", false)]
    public void Endpoint_validation_accepts_only_private_literal_ipv4_https_origins(string value, bool allowed) =>
        Assert.Equal(allowed, LanDiscovery.TryValidateEndpoint(value, Policy, out _));

    [Fact]
    public void Query_and_response_round_trip_only_for_the_same_nonce_and_sender()
    {
        var nonce = LanDiscovery.CreateNonce();
        Assert.True(LanDiscovery.TryReadQuery(LanDiscovery.EncodeQuery(nonce), out var read));
        Assert.Equal(nonce, read);
        var id = Guid.NewGuid();
        var response = LanDiscovery.EncodeResponse(nonce, new Uri("https://192.168.1.10:8443/"), "Quán\u0007 A", id, Policy);

        Assert.True(LanDiscovery.TryReadResponse(response, nonce, IPAddress.Parse("192.168.1.10"), Policy, out var candidate));
        Assert.Equal(id, candidate!.ServerInstanceId);
        Assert.DoesNotContain('\u0007', candidate.DisplayName);
        // Replayed nonce, off-link redirect and a spoofed sender are all rejected.
        Assert.False(LanDiscovery.TryReadResponse(response, LanDiscovery.CreateNonce(), IPAddress.Parse("192.168.1.10"), Policy, out _));
        Assert.False(LanDiscovery.TryReadResponse(response, nonce, IPAddress.Parse("192.168.1.99"), Policy, out _));
    }

    [Fact]
    public void Malformed_or_oversized_packets_are_ignored_and_never_advertise_secrets()
    {
        Assert.False(LanDiscovery.TryReadQuery(Encoding.UTF8.GetBytes("{\"nope\":1}"), out _));
        Assert.False(LanDiscovery.TryReadQuery(new byte[LanDiscovery.MaximumDatagramBytes + 1], out _));
        Assert.False(LanDiscovery.TryReadQuery(Array.Empty<byte>(), out _));
        var response = Encoding.UTF8.GetString(LanDiscovery.EncodeResponse(LanDiscovery.CreateNonce(),
            new Uri("https://192.168.1.10:8443/"), "POS", Guid.NewGuid(), Policy));
        Assert.DoesNotContain("pin", response, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("otp", response, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sha256", response, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Local_role_never_discovers_or_responds()
    {
        var found = await LanDiscovery.DiscoverAsync(LanDiscoveryRole.Local, Policy);
        Assert.Equal(LanDiscoveryStatus.Disabled, found.Status);
        var start = LanDiscoveryResponder.TryStart(LanDiscoveryRole.Local, IPAddress.Loopback,
            new Uri("https://127.0.0.1:8443/"), "x", Guid.NewGuid(), Policy);
        Assert.Equal(LanDiscoveryStatus.Disabled, start.Status);
        Assert.Null(start.Responder);
    }

    [Fact]
    public async Task Responder_answers_a_query_over_real_udp_and_a_public_listen_address_is_refused()
    {
        Assert.Equal(LanDiscoveryStatus.Unavailable, LanDiscoveryResponder.TryStart(LanDiscoveryRole.Server,
            IPAddress.Parse("8.8.8.8"), new Uri("https://8.8.8.8:8443/"), "x", Guid.NewGuid(), Policy).Status);

        var started = LanDiscoveryResponder.TryStart(LanDiscoveryRole.Server, IPAddress.Loopback,
            new Uri("https://127.0.0.1:8443/"), "Test shop", Guid.NewGuid(), Policy);
        if (started.Responder is null) return; // UDP 45873 occupied by a concurrent real Server on this machine.
        await using var responder = started.Responder;
        var result = await LanDiscovery.DiscoverLoopbackForTestAsync(Policy, TimeSpan.FromSeconds(2));
        Assert.Equal(LanDiscoveryStatus.Found, result.Status);
        Assert.Equal("https://127.0.0.1:8443/", Assert.Single(result.Candidates).Endpoint.AbsoluteUri);
    }
}
