namespace Pos.Core;

/// <summary>
/// Requested checkout allocation, not proof that a payment committed.
/// Card reference is an operator-confirmed independent EDC reference, never a provider confirmation.
/// </summary>
public sealed record LanCheckoutTender(decimal CashAmount, decimal CashTendered,
    decimal CardAmount, string? CardReference);

/// <summary>Independent EDC/cash checkout request. Contains no authoritative total or actor.</summary>
public sealed record LanCheckoutPaymentCommand(Guid CommandId, string BillId, int ExpectedBillRevision,
    LanCheckoutTender Tender, string? CustomerName = null, string? Note = null,
    bool ConfirmedIndependentEdc = false);

/// <summary>Server-only boundary; caller must authorize checkout and manual EDC confirmation.</summary>
/// <summary>Server-only boundary: the Server owns the balance, the CAS and the ledger effect for a deposit.</summary>
public interface ILanPreparedDepositStore
{
    Task<LanApplyDepositResult> ApplyPreparedDepositAsync(LanApplyDepositCommand command, string actorId, string shiftId);

    /// <summary>Exact read-only receipt lookup. Null is unresolved, not rejected. Never initializes storage.</summary>
    Task<LanApplyDepositResult?> FindPreparedDepositAsync(LanApplyDepositCommand command, string actorId, string shiftId);
}

public interface ILanCheckoutPaymentStore
{
    Task<LanCashPaymentResult> PayCheckoutAsync(LanCheckoutPaymentCommand command,
        string actorId, string actorName, string shiftId);
    Task<LanCashPaymentResult?> FindCheckoutPaymentAsync(LanCheckoutPaymentCommand command,
        string actorId, string shiftId);
}

/// <summary>
/// Applies a booking deposit to the session the Server already prepared. The Server is the only authority for the
/// available balance, the bill/session CAS and the deposit ledger effect; the Client sends intent only.
/// </summary>
public sealed record LanApplyDepositCommand(Guid CommandId, string BillId, int ExpectedBillRevision,
    string SessionId, int ExpectedSessionVersion, string ReservationId, string? Note = null)
{
    public override string ToString() => $"LanApplyDepositCommand [{CommandId:D}]";
}

/// <summary>The session after the deposit was applied, or the typed refusal.</summary>
public sealed record LanApplyDepositResult(LanCashPaymentOutcome Outcome, string? OrderCode, string? SessionJson,
    decimal AppliedAmount, string? Message = null)
{
    public const string IntentPrefix = "prepared-deposit.v1:";
    public override string ToString() => $"LanApplyDepositResult [{Outcome}]";
}

/// <summary>
/// Canonicalizes the deposit intent so the persisted exact-intent key cannot be forged or drift between two
/// requests that mean the same thing.
/// </summary>
public static class LanPreparedDepositValidation
{
    public const int MaximumNoteLength = 500;
    private const string InvalidText = "\u0000invalid";

    /// <summary>Returns the canonical command used for the persisted exact-intent key, or null if invalid.</summary>
    public static LanApplyDepositCommand? Normalize(LanApplyDepositCommand? command)
    {
        if (command is null || command.CommandId == Guid.Empty ||
            !Token(command.BillId, 128) || command.ExpectedBillRevision is < 1 or >= int.MaxValue ||
            command.ExpectedSessionVersion is < 1 or >= int.MaxValue ||
            !Guid.TryParseExact(command.SessionId, "N", out var session) || session == Guid.Empty ||
            command.SessionId != session.ToString("N") ||
            !Token(command.ReservationId, 128))
            return null;
        var note = Optional(command.Note, MaximumNoteLength);
        return note == InvalidText ? null : command with { Note = note };
    }

    public static bool IsIdentity(string? actorId, string? shiftId) =>
        !string.IsNullOrWhiteSpace(actorId) && !string.IsNullOrWhiteSpace(shiftId);

    private static bool Token(string? value, int maximum) =>
        value is not null && value.Length > 0 && value.Length <= maximum && !value.Any(char.IsControl);

    /// <summary>Null for absent/blank; the sentinel for present-but-invalid, so callers can refuse it.</summary>
    private static string? Optional(string? value, int maximum)
    {
        if (value is null) return null;
        var trimmed = value.Trim();
        if (trimmed.Length == 0) return null;
        return trimmed.Length <= maximum && !trimmed.Any(char.IsControl) ? trimmed : InvalidText;
    }
}

public static class LanCheckoutTenderResolver
{    public const int MaximumReferenceLength = 128;

    /// <summary>
    /// Builds an unsaved fully allocated session using server bill total and per-request actor.
    /// Caller must authorize manual EDC confirmation and atomically commit session/order/receipt.
    /// Never use for QR, provider callbacks, deposits or reconciliation of pending attempts.
    /// </summary>
    public static PaymentSession Resolve(LanCheckoutTender tender, decimal authoritativeTotal,
        string orderCode, string actorId, string actorName, string shiftId,
        string snapshotKey, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tender);
        PaymentRules.RequireVnd(authoritativeTotal, nameof(authoritativeTotal), positive: true);
        PaymentRules.RequireVnd(tender.CashAmount, nameof(tender.CashAmount));
        PaymentRules.RequireVnd(tender.CashTendered, nameof(tender.CashTendered));
        PaymentRules.RequireVnd(tender.CardAmount, nameof(tender.CardAmount));
        // Compare by subtraction: hostile decimal operands must not overflow during addition.
        if (tender.CashAmount > authoritativeTotal ||
            tender.CardAmount != authoritativeTotal - tender.CashAmount)
            throw new InvalidOperationException("Phân bổ thanh toán không khớp tổng máy chủ.");
        if (tender.CashAmount == 0 && tender.CashTendered != 0)
            throw new InvalidOperationException("Không có phần tiền mặt để nhận tiền khách đưa.");
        if (tender.CashTendered < tender.CashAmount)
            throw new InvalidOperationException("Tiền khách đưa không đủ cho phần tiền mặt.");
        var reference = tender.CardReference?.Trim() ?? "";
        if (reference.Length > MaximumReferenceLength || reference.Any(char.IsControl) ||
            (tender.CardAmount > 0 ? reference.Length == 0 : reference.Length != 0))
            throw new InvalidOperationException("Mã tham chiếu EDC không hợp lệ.");
        var session = PaymentSession.Create(orderCode, authoritativeTotal, actorId, actorName, shiftId,
            now, snapshotKey);
        if (tender.CashAmount > 0)
            session = session.AddSucceededCash(tender.CashAmount, tender.CashTendered, now);
        if (tender.CardAmount > 0)
            session = session.AddSucceededManual(PaymentMethod.Card, tender.CardAmount, reference, now);
        return session;
    }
}
