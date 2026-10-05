using Pos.Core;

namespace Pos.App.Tests;

/// <summary>
/// Cross-platform pinned-transport probe: a Windows .NET client against a LAN Server this process did
/// not start (typically the Android `LanServer` build reached through `adb forward`). The certificate
/// pin is the real fingerprint shown in the Server's Settings card; nothing here weakens pinning,
/// substitutes a token, or invents success. Requires POS_LAN_EXTERNAL_* and is otherwise skipped.
/// </summary>
public sealed class LanExternalServerProbeTests
{
    private static Uri Endpoint() => new(Environment.GetEnvironmentVariable(ExternalLanServerFactAttribute.EndpointVariable)!);
    private static string Pin() => Environment.GetEnvironmentVariable(ExternalLanServerFactAttribute.PinVariable) ?? "";
    private static string User() => Environment.GetEnvironmentVariable(ExternalLanServerFactAttribute.UserVariable) ?? "";
    private static string Password() => Environment.GetEnvironmentVariable(ExternalLanServerFactAttribute.PasswordVariable) ?? "";

    [ExternalLanServerFact]
    public async Task Pin_from_the_server_settings_card_authenticates_the_real_certificate()
    {
        using var client = new LanPinnedClient(Endpoint(), Pin());

        Assert.True(await client.HealthAsync(), "The real certificate must satisfy the supplied pin.");
    }

    [ExternalLanServerFact]
    public async Task A_wrong_pin_is_rejected_instead_of_falling_back_to_the_system_trust_store()
    {
        // A well-formed but non-matching fingerprint must fail closed; a public CA would otherwise
        // make an unpinned client look like it worked.
        using var client = new LanPinnedClient(Endpoint(), new string('B', 64));

        Assert.False(await client.HealthAsync());
    }

    [ExternalLanServerFact]
    public async Task Anonymous_session_and_license_reads_are_denied_before_login()
    {
        using var client = new LanPinnedClient(Endpoint(), Pin());

        Assert.Null(await client.SessionAsync());
        Assert.Null(await client.LicenseAsync());
    }

    [ExternalLanServerFact]
    public async Task Wrong_credentials_are_denied_and_a_real_login_returns_the_open_shift()
    {
        using var client = new LanPinnedClient(Endpoint(), Pin());

        Assert.False(await client.LoginAsync(User(), Password() + "-wrong"));

        Assert.True(await client.LoginAsync(User(), Password()), "A real login must succeed against the server's own store.");
        var session = await client.SessionAsync();
        Assert.NotNull(session);
        Assert.True(session!.HasOpenShift, "The Server must report the operator's live shift.");
        Assert.False(string.IsNullOrWhiteSpace(session.WorkSessionId));
    }
}
