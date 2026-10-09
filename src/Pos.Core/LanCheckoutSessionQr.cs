namespace Pos.Core;

/// <summary>
/// Which provider a session payment request is for. The machinery is the same - persist the intent, ask the provider
/// once, record the answer, then settle from the funding it holds - so integrated EDC rides the same path with its own
/// provider, method and settings gate instead of a parallel implementation.
/// </summary>
public enum LanSessionProviderKind { Qr, Edc }

/// <summary>
/// Asks the Server to create the provider QR for the session it already prepared. The Client sends the SPLIT INTENT -
/// how much cash the customer is paying - and never the QR amount or its own total: the Server derives the QR part
/// from its own stored session (qr = remaining - cash), validates it against the Server's payment settings, persists a
/// durable intent before touching the provider, and only then asks the provider for a QR.
/// </summary>
public sealed record LanCreateSessionQrCommand(Guid CommandId, string BillId, int ExpectedBillRevision,
    string SessionId, int ExpectedSessionVersion, decimal CashPart, LanSessionProviderKind Kind = LanSessionProviderKind.Qr)
{
    /// <summary>True when the customer pays part in cash and the rest by the provider (the shared split mode).</summary>
    public bool IsSplit => CashPart > 0m;
}

/// <summary>
/// The session after the QR was requested, the payload the page displays, or a typed refusal. Recorded means the
/// Server persisted the pending provider request; it is NOT evidence that the customer paid, and Unknown must never be
/// treated as either success or failure.
/// </summary>
public sealed record LanSessionQrResult(LanQrRecoveryOutcome Outcome, PaymentSession? Session = null, string? Payload = null);

/// <summary>
/// Settles the prepared session from the provider funding it already holds: identity only, no tender and no amounts.
/// The prepared-settlement path cannot do this - it requires a session with no lines, and a funded QR session has the
/// provider's line - so the Server confirms the funding with the provider itself and commits through the same atomic
/// paid-order path the online/webhook flows use.
/// </summary>
public sealed record LanSettleSessionQrCommand(Guid CommandId, string BillId, int ExpectedBillRevision,
    string SessionId, int ExpectedSessionVersion, decimal CashAmount = 0m, decimal CashTendered = 0m,
    LanSessionProviderKind Kind = LanSessionProviderKind.Qr)
{
    /// <summary>True when the customer pays part in cash and the rest by the funded QR (the shared split mode).</summary>
    public bool IsSplit => CashAmount > 0m;
}

/// <summary>Identity-only observation request. Never creates a provider request or commits an order.</summary>
public sealed record LanSessionQrStatusCommand(Guid CommandId, string BillId, int ExpectedBillRevision,
    string SessionId, int ExpectedSessionVersion, LanSessionProviderKind Kind = LanSessionProviderKind.Qr);

public interface ILanSessionQrStatusStore
{
    Task<LanSessionQrResult> RefreshSessionQrAsync(LanSessionQrStatusCommand command, string actorId,
        string shiftId, IPaymentProvider provider, CancellationToken cancellationToken = default);
    Task<LanSessionQrResult?> FindSessionQrStatusAsync(LanSessionQrStatusCommand command, string actorId,
        string shiftId, CancellationToken cancellationToken = default);
}

public static class LanCreateSessionQrValidation
{
    public static LanSessionQrStatusCommand? Normalize(LanSessionQrStatusCommand? command) =>
        command is not null && Enum.IsDefined(command.Kind) && Normalize(new LanCreateSessionQrCommand(
            command.CommandId, command.BillId, command.ExpectedBillRevision, command.SessionId,
            command.ExpectedSessionVersion, 0m, command.Kind)) is not null ? command : null;

    public const decimal MaximumAmount = 1_000_000_000m;

    /// <summary>
    /// The settlement intent for a provider-funded session: identity only. The Client claims nothing about the money -
    /// not the amount, not the funding, not the provider status - because the Server asks the provider itself and
    /// commits only what the provider confirms.
    /// </summary>
    public static LanSettleSessionQrCommand? Normalize(LanSettleSessionQrCommand? command)
    {
        if (command is null || command.CommandId == Guid.Empty ||
            !Token(command.BillId, 128) ||
            command.ExpectedBillRevision is < 1 or >= int.MaxValue ||
            command.ExpectedSessionVersion is < 1 or >= int.MaxValue ||
            !Guid.TryParseExact(command.SessionId, "N", out var session) || session == Guid.Empty ||
            command.SessionId != session.ToString("N") || !Enum.IsDefined(command.Kind))
            return null;
        // A cash part is an INTENT too: a whole non-negative VND figure, tendered covering it (and nothing tendered
        // when there is no cash part). Whether it fits the session is the Server's decision, not the Client's.
        if (command.CashAmount < 0m || command.CashAmount > MaximumAmount ||
            command.CashTendered < 0m || command.CashTendered > MaximumAmount ||
            command.CashAmount != decimal.Round(command.CashAmount, 0) ||
            command.CashTendered != decimal.Round(command.CashTendered, 0))
            return null;
        if (command.CashAmount == 0m ? command.CashTendered != 0m : command.CashTendered < command.CashAmount)
            return null;
        return command;
    }

    /// <summary>Canonicalizes the intent for the persisted exact-intent key, or null when it is malformed.</summary>
    public static LanCreateSessionQrCommand? Normalize(LanCreateSessionQrCommand? command)
    {
        if (command is null || command.CommandId == Guid.Empty ||
            !Token(command.BillId, 128) ||
            command.ExpectedBillRevision is < 1 or >= int.MaxValue ||
            command.ExpectedSessionVersion is < 1 or >= int.MaxValue ||
            !Guid.TryParseExact(command.SessionId, "N", out var session) || session == Guid.Empty ||
            command.SessionId != session.ToString("N") ||
            command.CashPart < 0m || command.CashPart > MaximumAmount ||
            command.CashPart != decimal.Round(command.CashPart, 0))
            return null;
        return command;
    }

    public static bool IsIdentity(string? actorId, string? shiftId) =>
        !string.IsNullOrWhiteSpace(actorId) && !string.IsNullOrWhiteSpace(shiftId);

    private static bool Token(string? value, int maximum) =>
        value is not null && value.Length is > 0 and <= 128 && value == value.Trim() && !value.Any(char.IsControl);
}

/// <summary>Server-only transaction boundary for the session QR settlement. Host authorization required before every call.</summary>
public interface ILanSessionQrSettlementStore
{
    Task<LanSessionQrResult> SettleSessionQrAsync(LanSettleSessionQrCommand command, string actorId, string actorName,
        string shiftId, IPaymentProvider provider, CancellationToken cancellationToken = default);

    /// <summary>Exact read-only receipt lookup of the settlement; null is unresolved, never a failure.</summary>
    Task<LanSessionQrResult?> FindSessionQrSettlementAsync(LanSettleSessionQrCommand command, string actorId,
        string shiftId, CancellationToken cancellationToken = default);
}

/// <summary>
/// Server-only orchestration for settling a QR session: the provider is asked by the store (it owns the transaction and
/// the receipt), and this type only fixes the adapter the Server will accept.
/// </summary>
public sealed class LanSessionQrSettlement(ILanSessionQrSettlementStore store, IPaymentProvider? provider,
    IPaymentProvider? edcProvider = null)
{
    /// <summary>The adapter for this kind; an absent one refuses the settlement rather than borrowing the other.</summary>
    private IPaymentProvider? Provider(LanSessionProviderKind kind) =>
        kind == LanSessionProviderKind.Edc ? edcProvider : provider;

    public Task<LanSessionQrResult> SettleAsync(LanSettleSessionQrCommand command, string actorId, string actorName,
        string shiftId, CancellationToken cancellationToken = default)
    {
            var adapter = Provider(command.Kind);
            if (adapter is null) return Task.FromResult(new LanSessionQrResult(LanQrRecoveryOutcome.Unknown));
            var acceptable = command.Kind == LanSessionProviderKind.Qr
                ? string.Equals(adapter.Key, "PayOS", StringComparison.OrdinalIgnoreCase)
                : !string.IsNullOrWhiteSpace(adapter.Key);
            return acceptable
                ? store.SettleSessionQrAsync(command, actorId, actorName, shiftId, adapter, cancellationToken)
                : Task.FromResult(new LanSessionQrResult(LanQrRecoveryOutcome.Unknown));
        }

    /// <summary>Read-only receipt lookup: never queries the provider and never commits anything.</summary>
    public Task<LanSessionQrResult?> FindAsync(LanSettleSessionQrCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        store.FindSessionQrSettlementAsync(command, actorId, shiftId, cancellationToken);
}

/// <summary>Outcome of persisting the QR intent on a prepared session. A receipt proves persisted intent only.</summary>
public enum LanSessionQrOutcome { Prepared, Replayed, Conflict, ChangedIntent, Missing, Invalid, Unavailable }

/// <summary>The persisted intent plus what the provider call needs; never evidence that the customer paid.</summary>
public sealed record LanSessionQrPreparation(LanSessionQrOutcome Outcome, PaymentSession? Session = null,
    PaymentProviderRequest? Request = null, string? IdempotencyKey = null, string? QueryReference = null);

/// <summary>Server-only transaction boundary for the session QR. Host authorization required before every call.</summary>
public interface ILanSessionQrStore
{
    /// <summary>Persists the intent (amount derived from the stored session) before any provider request.</summary>
    Task<LanSessionQrPreparation> PrepareSessionQrAsync(LanCreateSessionQrCommand command, string actorId,
        string actorName, string shiftId, string providerKey, CancellationToken cancellationToken = default);

    /// <summary>Records what the provider answered on the pending attempt, guarded by the session version CAS.</summary>
    Task<LanQrObservationResult> ApplySessionQrProviderResultAsync(LanCreateSessionQrCommand command,
        int expectedSessionVersion, PaymentProviderResult observation, string actorId, string shiftId,
        CancellationToken cancellationToken = default);

    /// <summary>Exact read-only receipt lookup of the original request; null is unresolved, never a failure.</summary>
    Task<LanSessionQrResult?> FindSessionQrAsync(LanCreateSessionQrCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Server-only orchestration for the session QR, mirroring <see cref="LanQrPaymentCreation"/>: persist the intent,
/// call the provider exactly once, record the answer. An incompatible adapter is refused before any durable lock, a
/// transported reply is never invented, and every ambiguous failure stays Unknown - neither success nor failure.
/// </summary>
public sealed class LanSessionQrCreation(ILanSessionQrStore store, IPaymentProvider? provider,
    IPaymentProvider? edcProvider = null)
{
    /// <summary>
    /// The adapter for this kind. An absent one (no integrated terminal configured) refuses the request rather than
    /// borrowing the QR adapter: a terminal request must never travel to the transfer provider.
    /// </summary>
    private IPaymentProvider? Provider(LanSessionProviderKind kind) =>
        kind == LanSessionProviderKind.Edc ? edcProvider : provider;

    /// <summary>True when the Server mounted a transfer adapter: the honest answer the Client needs before offering QR.</summary>
    public bool CanCreateQr => provider is not null;

    /// <summary>True when the Server mounted an integrated terminal adapter.</summary>
    public bool CanAdvanceEdc => edcProvider is not null;

    /// <summary>
    /// Exact read-only receipt lookup of the original request. Null is unresolved - never a failure and never proof
    /// that the QR exists - so a Client recovering from a lost reply cannot mistake "not found" for "not created".
    /// </summary>
    public Task<LanSessionQrResult?> FindAsync(LanCreateSessionQrCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        store.FindSessionQrAsync(command, actorId, shiftId, cancellationToken);

    /// <summary>Live provider observation only; exact receipt lookup remains strictly read-only.</summary>
    public Task<LanSessionQrResult> RefreshAsync(LanSessionQrStatusCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default)
    {
        var adapter = Provider(command.Kind);
        if (adapter is null || store is not ILanSessionQrStatusStore status ||
            (command.Kind == LanSessionProviderKind.Qr
                ? !string.Equals(adapter.Key, "PayOS", StringComparison.OrdinalIgnoreCase)
                : string.IsNullOrWhiteSpace(adapter.Key)))
            return Task.FromResult(new LanSessionQrResult(LanQrRecoveryOutcome.Unknown));
        return status.RefreshSessionQrAsync(command, actorId, shiftId, adapter, cancellationToken);
    }

    public Task<LanSessionQrResult?> FindStatusAsync(LanSessionQrStatusCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default) => store is ILanSessionQrStatusStore status
        ? status.FindSessionQrStatusAsync(command, actorId, shiftId, cancellationToken)
        : Task.FromResult<LanSessionQrResult?>(null);

    public async Task<LanSessionQrResult> CreateAsync(LanCreateSessionQrCommand command, string actorId,
        string actorName, string shiftId, CancellationToken cancellationToken = default)
    {
        // A QR transfer must be a PayOS adapter; an integrated terminal is whatever adapter the Server configured for it
        // (resolved from its own registry), so any non-empty key is accepted there. An absent adapter for this kind - a
        // shop without an integrated terminal - is refused here, before any durable lock.
        var adapter = Provider(command.Kind);
        if (adapter is null) return new(LanQrRecoveryOutcome.Unknown);
        if (command.Kind == LanSessionProviderKind.Qr
            ? !string.Equals(adapter.Key, "PayOS", StringComparison.OrdinalIgnoreCase)
            : string.IsNullOrWhiteSpace(adapter.Key))
            return new(LanQrRecoveryOutcome.Unknown);
        cancellationToken.ThrowIfCancellationRequested();
        var prepared = await store.PrepareSessionQrAsync(command, actorId, actorName, shiftId, adapter.Key, cancellationToken)
            .ConfigureAwait(false);
        switch (prepared.Outcome)
        {
            case LanSessionQrOutcome.Replayed:
                // The original intent already exists: answer from the receipt, never ask the provider again.
                return await store.FindSessionQrAsync(command, actorId, shiftId, cancellationToken).ConfigureAwait(false)
                    ?? new(LanQrRecoveryOutcome.Unknown);
            case LanSessionQrOutcome.Prepared:
                break;
            case LanSessionQrOutcome.Missing:
                return new(LanQrRecoveryOutcome.Missing);
            case LanSessionQrOutcome.Unavailable:
                return new(LanQrRecoveryOutcome.Unknown);
            default:
                return new(LanQrRecoveryOutcome.Conflict);
        }
        if (prepared.Request is null || prepared.Session is null) return new(LanQrRecoveryOutcome.Unknown);
        PaymentProviderResult observation;
        try { observation = await adapter.CreateAsync(prepared.Request, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return new(LanQrRecoveryOutcome.Unknown); }
        catch (Exception exception) when (exception is HttpRequestException or IOException or System.Text.Json.JsonException
            or UnauthorizedAccessException or InvalidOperationException)
        {
            // The intent stays persisted: retry queries the same reference, never issues another QR.
            return new(LanQrRecoveryOutcome.Unknown);
        }
        var recorded = await store.ApplySessionQrProviderResultAsync(command, prepared.Session.Version, observation,
            actorId, shiftId, cancellationToken).ConfigureAwait(false);
        return recorded.Outcome switch
        {
            LanQrObservationOutcome.Recorded => new(LanQrRecoveryOutcome.Recorded, recorded.Session, observation.QrPayload),
            LanQrObservationOutcome.Conflict => new(LanQrRecoveryOutcome.Conflict, recorded.Session),
            LanQrObservationOutcome.Missing => new(LanQrRecoveryOutcome.Missing),
            _ => new(LanQrRecoveryOutcome.Unknown)
        };
    }
}
