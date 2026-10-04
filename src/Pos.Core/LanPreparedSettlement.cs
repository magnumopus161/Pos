namespace Pos.Core;

/// <summary>
/// Settles a checkout session that <see cref="ILanCheckoutPreparationStore"/> already prepared.
/// Carries no total, order code, actor or shift: the Server loads the stored session and bill, substitutes the
/// bearer actor/open shift, and applies <see cref="Tender"/> to THAT session. Tender amounts are an allocation
/// request that must exactly equal the stored session total, never a price. Independent EDC is an operator
/// attestation (<see cref="ConfirmedIndependentEdc"/> + non-blank <see cref="LanCheckoutTender.CardReference"/>),
/// not provider verification. The command is a payment intent, not proof that payment committed.
/// </summary>
public sealed record LanSettlePreparedCheckoutCommand(Guid CommandId, string BillId, int ExpectedBillRevision,
    string SessionId, int ExpectedSessionVersion, LanCheckoutTender Tender,
    string? CustomerName = null, string? Note = null, bool ConfirmedIndependentEdc = false);

/// <summary>
/// Server-only boundary; caller authorizes (fresh bearer, open shift, SalesCheckout, and manual-EDC confirmation).
/// Results reuse <see cref="LanCashPaymentResult"/>: Applied/Replayed (immutable exact receipt), Conflict (stale or
/// non-matching stored state, unsupported bill, concurrent winner), Missing, Invalid (malformed/underpaid/disabled
/// method; nothing persisted) and ChangedIntent (same CommandId, different payload/actor/shift).
/// </summary>
public interface ILanPreparedSettlementStore
{
    Task<LanCashPaymentResult> SettlePreparedCheckoutAsync(LanSettlePreparedCheckoutCommand command,
        string actorId, string shiftId);

    /// <summary>Exact read-only receipt lookup. Null is unresolved, not rejected. Never initializes storage.</summary>
    Task<LanCashPaymentResult?> FindPreparedCheckoutSettlementAsync(LanSettlePreparedCheckoutCommand command,
        string actorId, string shiftId);
}

public static class LanPreparedSettlementValidation
{
    public const int MaximumCustomerNameLength = 128;
    public const int MaximumNoteLength = 500;
    public const decimal MaximumAmount = 1_000_000_000m;

    /// <summary>Returns the canonical command used for the persisted exact-intent key, or null if invalid.</summary>
    public static LanSettlePreparedCheckoutCommand? Normalize(LanSettlePreparedCheckoutCommand? command)
    {
        if (command is null || command.Tender is null || command.CommandId == Guid.Empty ||
            !Token(command.BillId, 128) || command.ExpectedBillRevision is < 1 or >= int.MaxValue ||
            command.ExpectedSessionVersion is < 1 or >= int.MaxValue ||
            !Guid.TryParseExact(command.SessionId, "N", out var session) || session == Guid.Empty ||
            command.SessionId != session.ToString("N"))
            return null;
        var tender = command.Tender;
        if (!Money(tender.CashAmount) || !Money(tender.CashTendered) || !Money(tender.CardAmount) ||
            tender.CashAmount + tender.CardAmount <= 0m) return null;
        // Cash part: tendered covers it; no cash part: nothing may be tendered.
        if (tender.CashAmount == 0m ? tender.CashTendered != 0m : tender.CashTendered < tender.CashAmount) return null;
        var reference = Optional(tender.CardReference, LanCheckoutTenderResolver.MaximumReferenceLength);
        if (reference == InvalidText) return null;
        // Manual EDC must be explicitly confirmed with a reference; a confirmation/reference without a card part is malformed.
        if (tender.CardAmount > 0m)
        {
            if (!command.ConfirmedIndependentEdc || reference is null) return null;
        }
        else if (command.ConfirmedIndependentEdc || reference is not null) return null;
        var customer = Optional(command.CustomerName, MaximumCustomerNameLength);
        var note = Optional(command.Note, MaximumNoteLength);
        if (customer == InvalidText || note == InvalidText) return null;
        return command with
        {
            CustomerName = customer, Note = note,
            Tender = new(decimal.Truncate(tender.CashAmount), decimal.Truncate(tender.CashTendered),
                decimal.Truncate(tender.CardAmount), reference)
        };
    }

    public static bool IsIdentity(string? actorId, string? shiftId) =>
        Token(actorId, 128) && Token(shiftId, 128);

    private const string InvalidText = "\u0000INVALID";

    private static bool Money(decimal value) =>
        value >= 0m && value <= MaximumAmount && decimal.Truncate(value) == value;

    private static string? Optional(string? value, int maximum)
    {
        if (value is null) return null;
        var trimmed = value.Trim();
        if (trimmed.Length == 0) return null;
        return trimmed.Length > maximum || trimmed.Any(char.IsControl) ? InvalidText : trimmed;
    }

    private static bool Token(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= maximum && value == value.Trim() && !value.Any(char.IsControl);
}

public static class LanPreparedTenderResolver
{
    /// <summary>
    /// Applies a validated tender to the STORED prepared session (never creates a session, never takes a client total).
    /// Throws InvalidOperationException/ArgumentException when the allocation does not exactly settle the stored total.
    /// Caller must already have proven ownership, status, version and snapshot, and must persist the result atomically.
    /// </summary>
    public static PaymentSession Apply(PaymentSession stored, LanCheckoutTender tender, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(stored);
        ArgumentNullException.ThrowIfNull(tender);
        if (stored.Status != PaymentSessionStatus.AwaitingPayment || stored.Lines.Count != 0)
            throw new InvalidOperationException("Phiên thanh toán đã chuẩn bị không còn ở trạng thái chờ thanh toán.");
        PaymentRules.RequireVnd(stored.Total, nameof(stored.Total), positive: true);
        PaymentRules.RequireVnd(tender.CashAmount, nameof(tender.CashAmount));
        PaymentRules.RequireVnd(tender.CashTendered, nameof(tender.CashTendered));
        PaymentRules.RequireVnd(tender.CardAmount, nameof(tender.CardAmount));
        // Compare by subtraction so hostile decimals cannot overflow, and require an EXACT allocation of the stored total.
        if (tender.CashAmount > stored.Total || tender.CardAmount != stored.Total - tender.CashAmount)
            throw new InvalidOperationException("Phân bổ thanh toán không khớp tổng của phiên đã chuẩn bị.");
        if (tender.CashAmount == 0m ? tender.CashTendered != 0m : tender.CashTendered < tender.CashAmount)
            throw new InvalidOperationException("Tiền khách đưa không hợp lệ cho phần tiền mặt.");
        var reference = tender.CardReference?.Trim() ?? "";
        if (reference.Length > LanCheckoutTenderResolver.MaximumReferenceLength || reference.Any(char.IsControl) ||
            (tender.CardAmount > 0m ? reference.Length == 0 : reference.Length != 0))
            throw new InvalidOperationException("Mã tham chiếu EDC không hợp lệ.");
        var session = stored;
        if (tender.CashAmount > 0m) session = session.AddSucceededCash(tender.CashAmount, tender.CashTendered, now);
        if (tender.CardAmount > 0m)
            session = session.AddSucceededManual(PaymentMethod.Card, tender.CardAmount, reference, now);
        if (session.Status != PaymentSessionStatus.Paid || session.PaidAmount != session.Total ||
            session.Version <= stored.Version)
            throw new InvalidOperationException("Phiên thanh toán chưa được thanh toán đủ.");
        return session;
    }
}
