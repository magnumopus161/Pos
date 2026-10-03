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
public interface ILanCheckoutPaymentStore
{
    Task<LanCashPaymentResult> PayCheckoutAsync(LanCheckoutPaymentCommand command,
        string actorId, string actorName, string shiftId);
    Task<LanCashPaymentResult?> FindCheckoutPaymentAsync(LanCheckoutPaymentCommand command,
        string actorId, string shiftId);
}

public static class LanCheckoutTenderResolver
{
    public const int MaximumReferenceLength = 128;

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
