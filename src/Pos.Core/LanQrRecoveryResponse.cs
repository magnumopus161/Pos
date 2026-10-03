namespace Pos.Core;

/// <summary>Safe LAN recovery projection. Provider metadata, references and staff identity stay server-side.
/// Funded is provider/session observation only, never proof of order settlement.</summary>
public sealed record LanQrRecoveryResponse([property: System.Text.Json.Serialization.JsonRequired] LanQrRecoveryOutcome Outcome,
    string? OrderCode = null, decimal? Total = null, PaymentSessionStatus? Status = null)
{
    public static LanQrRecoveryResponse FromResult(LanQrRecoveryResult result)
        => result.Outcome == LanQrRecoveryOutcome.Recorded && result.Session is { } session
            ? new(result.Outcome, session.OrderCode, session.Total, session.Status)
            : new(result.Outcome);
}
