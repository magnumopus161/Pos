using System.Net;
using Pos.Core;

namespace Pos.App.Tests;

/// <summary>Permanent source/UI contract: enrollment is discovery + Server Allow/Deny, never a displayed secret.</summary>
public sealed class LanPairingUiContractTests
{
    private static readonly string[] ForbiddenIds =
    [
        "lan-pairing-code", "lan-pairing-submit", "lan-pairing-scan", "lan-pairing-camera",
        "lan-pairing-issue", "lan-pairing-otp"
    ];

    private static readonly string[] ForbiddenPairingCopy =
    [
        "Mã ghép máy (6 số)", "Ghép máy bằng mã", "Tạo mã ghép máy", "Quét QR trên máy chủ",
        "mã 6 số", "mã ghép máy", "6-digit pairing", "pairing code"
    ];

    [Fact]
    public void Components_expose_discovery_selection_and_one_tap_but_no_manual_secret_or_QR_pairing_UI()
    {
        var root = RepositoryPath("src/Pos.App/Components");
        var files = Directory.EnumerateFiles(root, "*.razor", SearchOption.AllDirectories).ToArray();
        var violations = new List<string>();
        foreach (var path in files)
        {
            var source = File.ReadAllText(path);
            violations.AddRange(ForbiddenIds.Where(value => source.Contains(value, StringComparison.Ordinal))
                .Select(value => $"{Path.GetRelativePath(root, path)} still contains forbidden #{value}."));
            violations.AddRange(ForbiddenPairingCopy.Where(value => source.Contains(value, StringComparison.OrdinalIgnoreCase))
                .Select(value => $"{Path.GetRelativePath(root, path)} still exposes manual pairing copy '{value}'."));
        }
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));

        var connect = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Pages/ConnectServer.razor"));
        Assert.Contains("id=\"lan-discover\"", connect);
        Assert.Contains("data-testid=\"lan-server-candidate\"", connect);
        Assert.Contains("id=\"lan-server-endpoint\"", connect);
        // Blazor renders a bool attribute as aria-pressed="" (true) or omits it; assistive tech needs "true"/"false".
        Assert.Contains("aria-pressed=\"@(_endpoint == candidate.Endpoint.AbsoluteUri ? \"true\" : \"false\")\"", connect);
        Assert.Contains("id=\"lan-pairing-one-tap\"", connect);
        Assert.Contains("#lan-pairing-one-tap", File.ReadAllText(RepositoryPath("tests/Pos.E2E.Tests/WebViewLanTwoDeviceTests.Enrollment.cs")));
    }

    /// <summary>Regression for a shipped defect: the library Switch declares no Disabled parameter, so
    /// <c>Disabled="_busy"</c> was splatted through AdditionalAttributes and rendered as the literal attribute
    /// <c>disabled="_busy"</c>, permanently disabling the operator's pairing switch.</summary>
    [Fact]
    public void Pairing_switch_never_passes_a_disabled_attribute_the_library_cannot_bind()
    {
        var card = File.ReadAllText(RepositoryPath("src/Pos.App/Components/LanServerPairingCard.razor"));
        var switchTag = card[card.IndexOf("<Switch ", StringComparison.Ordinal)..];
        switchTag = switchTag[..switchTag.IndexOf('>')];
        Assert.Contains("id=\"lan-pairing-enabled\"", switchTag);
        Assert.DoesNotContain("Disabled", switchTag, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("CheckedChanged=\"ToggleEnabledAsync\"", switchTag);
    }

    /// <summary>Owner requirement: allowing a device must NOT require an administrator, because no admin may be on
    /// site when a new till has to be added. The prompt lives outside every layout (so it appears on any screen,
    /// including sign-in) and its approve/deny actions must never gain a permission or authentication gate.</summary>
    [Fact]
    public void Allowing_a_device_never_requires_an_administrator_or_a_login()
    {
        var prompt = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Layout/LanPairingPrompt.razor"));
        var routes = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Routes.razor"));

        // Mounted outside every layout on purpose, so it also raises on the sign-in page.
        Assert.Contains("<LanPairingPrompt />", routes);

        // Approve/deny must stay free of permission and session checks.
        var approve = prompt[prompt.IndexOf("private async Task ApproveAsync()", StringComparison.Ordinal)..];
        approve = approve[..approve.IndexOf("private async Task DenyAsync()", StringComparison.Ordinal)];
        foreach (var forbidden in new[] { "HasPermission", "PosPermission", "IsAuthenticated", "UnauthorizedAccessException" })
            Assert.DoesNotContain(forbidden, approve, StringComparison.Ordinal);

        var deny = prompt[prompt.IndexOf("private async Task DenyAsync()", StringComparison.Ordinal)..];
        deny = deny[..deny.IndexOf("private async Task CloseAsync()", StringComparison.Ordinal)];
        foreach (var forbidden in new[] { "HasPermission", "PosPermission", "IsAuthenticated", "UnauthorizedAccessException" })
            Assert.DoesNotContain(forbidden, deny, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("http://192.168.1.5:8443/")]
    [InlineData("https://8.8.8.8:8443/")]
    [InlineData("https://192.168.1.5:8443/path")]
    [InlineData("https://user@192.168.1.5:8443/")]
    public void Invalid_discovery_endpoint_cannot_become_a_candidate(string endpoint) =>
        Assert.False(LanDiscovery.TryValidateEndpoint(endpoint, PrivateOrLoopback, out _));

    [Fact]
    public void Discovery_response_from_a_different_source_address_is_rejected()
    {
        var nonce = LanDiscovery.CreateNonce();
        var endpoint = new Uri("https://192.168.10.20:8443/");
        var bytes = LanDiscovery.EncodeResponse(nonce, endpoint, "Server test", Guid.NewGuid(), PrivateOrLoopback);

        Assert.False(LanDiscovery.TryReadResponse(bytes, nonce, IPAddress.Parse("192.168.10.21"), PrivateOrLoopback, out var candidate));
        Assert.Null(candidate);
    }

    private static bool PrivateOrLoopback(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 && (bytes[0] is 10 or 127 || bytes[0] == 192 && bytes[1] == 168 ||
            bytes[0] == 172 && bytes[1] is >= 16 and <= 31);
    }

    private static string RepositoryPath(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(new[] { directory.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate) || Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }
        throw new DirectoryNotFoundException($"Could not locate repository path '{Path.Combine(parts)}'.");
    }
}
