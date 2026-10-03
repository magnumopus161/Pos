using System.Text.Json;
using Pos.Core;

namespace Pos.Core.Tests;

public sealed class LanQrRecoveryResponseTests
{
    [Theory]
    [InlineData(LanQrRecoveryOutcome.Unknown)]
    [InlineData(LanQrRecoveryOutcome.Missing)]
    [InlineData(LanQrRecoveryOutcome.Conflict)]
    public void Non_recorded_observation_never_exposes_payment_details(LanQrRecoveryOutcome outcome)
    {
        var result = LanQrRecoveryResponse.FromResult(new(outcome));
        Assert.Equal(outcome, result.Outcome);
        Assert.Null(result.OrderCode);
        Assert.Null(result.Total);
        Assert.Null(result.Status);
    }

    [Fact]
    public void Wire_contract_excludes_provider_and_staff_fields()
    {
        var properties = typeof(LanQrRecoveryResponse).GetProperties().Select(x => x.Name).Order().ToArray();
        Assert.Equal(new[] { "OrderCode", "Outcome", "Status", "Total" }, properties);
        var json = JsonSerializer.Serialize(new LanQrRecoveryResponse(LanQrRecoveryOutcome.Recorded, "LAN-1", 20000));
        Assert.DoesNotContain("Session", json);
        Assert.DoesNotContain("Reference", json);
        Assert.DoesNotContain("Cashier", json);
    }
}
