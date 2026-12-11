using System.Reflection;
using Pos.Core;
using Pos.Uno.Services;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// Regression for a shipped, high-severity defect. <see cref="ILanBusinessClient"/> declares several members with a
/// DEFAULT body that answers <c>null</c> without sending anything, so an unimplemented member is not a compile error:
/// the LAN Client silently falls through to the default. `ConfiguredLanClient` delegated every sibling of the session
/// QR pair except <c>SettleSessionQrAsync</c> and <c>FindSessionQrSettlementAsync</c>, so a dynamic-QR settlement from
/// the shared checkout performed NO HTTP request at all while the cashier was shown the unknown-outcome warning
/// ("Kết quả thanh toán chưa rõ … KHÔNG thu tiền lại") and the order was never committed. Direct pinned-client tests
/// could not catch it because they exercise <c>LanPinnedClient</c>, which does implement the members.
/// </summary>
public sealed class ConfiguredLanClientDelegationContractTests
{
    [Fact]
    public void Every_defaulted_business_client_member_is_delegated_by_the_configured_client()
    {
        var configured = typeof(ConfiguredLanClient);
        var missing = new List<string>();
        foreach (var member in typeof(ILanBusinessClient).GetMethods().Where(method => !method.IsAbstract))
        {
            var parameters = member.GetParameters().Select(parameter => parameter.ParameterType).ToArray();
            var implementation = configured.GetMethod(member.Name,
                BindingFlags.Public | BindingFlags.Instance, binder: null, types: parameters, modifiers: null);
            if (implementation is null || implementation.DeclaringType != configured) missing.Add(member.Name);
        }

        Assert.True(missing.Count == 0,
            "These ILanBusinessClient members are not implemented by ConfiguredLanClient, so the LAN Client silently "
            + "uses the interface's null default (no HTTP request) and reports a false unknown outcome instead of "
            + "performing or failing the operation: " + string.Join(", ", missing.OrderBy(name => name)));
    }

    /// <summary>The two members that were actually missing, named explicitly so the regression cannot be re-broken by a
    /// refactor that keeps the generic contract green for another reason.</summary>
    [Theory]
    [InlineData(nameof(ILanBusinessClient.SettleSessionQrAsync))]
    [InlineData(nameof(ILanBusinessClient.FindSessionQrSettlementAsync))]
    public void Session_qr_settlement_is_delegated_to_the_pinned_transport(string memberName)
    {
        var parameters = typeof(ILanBusinessClient).GetMethod(memberName)!.GetParameters()
            .Select(parameter => parameter.ParameterType).ToArray();
        var implementation = typeof(ConfiguredLanClient).GetMethod(memberName,
            BindingFlags.Public | BindingFlags.Instance, binder: null, types: parameters, modifiers: null);
        Assert.NotNull(implementation);
        Assert.Equal(typeof(ConfiguredLanClient), implementation!.DeclaringType);
    }
}