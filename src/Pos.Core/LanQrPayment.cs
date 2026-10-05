namespace Pos.Core;

/// <summary>Whole-bill QR request. No client amount, provider reference, actor or payment proof.</summary>
public sealed record LanCreateQrPaymentCommand(Guid CommandId, string BillId, int ExpectedBillRevision);

/// <summary>
/// Unsaved server preparation. Persist command, session and queryable reference atomically
/// before invoking Request. This value is not a receipt or evidence of payment.
/// </summary>
public sealed record LanQrPaymentPreparation(LanCreateQrPaymentCommand Command,
    PaymentSession Session, PaymentProviderRequest Request, string AttemptId, string QueryReference);

public enum LanQrPreparationOutcome { Prepared, Replayed, Conflict, ChangedIntent, Missing, Invalid, Unavailable }

public enum LanQrObservationOutcome { Recorded, Conflict, Missing, Invalid }

/// <summary>Funded session is NOT a committed paid order, bill, ledger or table settlement.</summary>
public sealed record LanQrObservationResult(LanQrObservationOutcome Outcome, PaymentSession? Session = null);

/// <summary>Preparation receipt proves only persisted intent, never provider success.</summary>
public sealed record LanQrPreparationResult(LanQrPreparationOutcome Outcome, string? BillId = null,
    int? BillRevision = null, LanQrPaymentPreparation? Preparation = null);

/// <summary>Server-only transaction boundary. Host authorization required before every call.</summary>
public interface ILanQrPaymentStore
{
    Task<LanQrPreparationResult> PrepareQrAsync(LanCreateQrPaymentCommand command,
        string actorId, string actorName, string shiftId);
    Task<LanQrPreparationResult?> FindQrPreparationAsync(LanCreateQrPaymentCommand command,
        string actorId, string shiftId);
    Task<LanCashPaymentResult> SettleQrAsync(LanCreateQrPaymentCommand command, string actorId, string shiftId);
    /// <summary>Receipt-only exact-intent lookup. Null is not proof that payment failed or may be retried with a new intent.</summary>
    Task<LanCashPaymentResult?> FindQrSettlementAsync(LanCreateQrPaymentCommand command,
        string actorId, string shiftId) => Task.FromResult<LanCashPaymentResult?>(null);
    /// <summary>Server-adapter evidence only; never bind this method to client-supplied proof.</summary>
    Task<LanQrObservationResult> ApplyQrProviderResultAsync(LanCreateQrPaymentCommand command,
        int expectedSessionVersion, PaymentProviderResult result, string actorId, string shiftId);
}
