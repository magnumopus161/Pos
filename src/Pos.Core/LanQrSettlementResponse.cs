namespace Pos.Core;

public enum LanQrSettlementOutcome { Applied, Replayed, Conflict, Missing, Invalid, Unknown }

/// <summary>Committed QR order proof only on Applied/Replayed. Unlike recovery observation,
/// this never represents a merely funded PaymentSession. No provider or staff metadata.</summary>
public sealed record LanQrSettlementResponse(
    [property: System.Text.Json.Serialization.JsonRequired] LanQrSettlementOutcome Outcome,
    string? OrderCode = null, string? BillId = null, int? BillRevision = null,
    string? TableId = null, string? TableRevision = null, decimal? Total = null)
{
    public static LanQrSettlementResponse FromResult(LanCashPaymentResult result) => result.Outcome switch
    {
        LanCashPaymentOutcome.Applied => Committed(LanQrSettlementOutcome.Applied, result),
        LanCashPaymentOutcome.Replayed => Committed(LanQrSettlementOutcome.Replayed, result),
        LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent => new(LanQrSettlementOutcome.Conflict),
        LanCashPaymentOutcome.Missing => new(LanQrSettlementOutcome.Missing),
        LanCashPaymentOutcome.Invalid => new(LanQrSettlementOutcome.Invalid),
        _ => new(LanQrSettlementOutcome.Unknown)
    };

    private static LanQrSettlementResponse Committed(LanQrSettlementOutcome outcome, LanCashPaymentResult result) =>
        new(outcome, result.OrderCode, result.BillId, result.BillRevision,
            result.TableId, result.TableRevision, result.Total);
}
