namespace Pos.Core;

public enum LanCheckoutPaymentIntentLoadStatus
{
    None,
    Restored,
    Invalid,
    ServerMismatch
}

public sealed record LanCheckoutPaymentIntentLoadResult(
    LanCheckoutPaymentIntentLoadStatus Status,
    LanCheckoutPaymentCommand? Command = null,
    string? RecoveryMessage = null)
{
    public static LanCheckoutPaymentIntentLoadResult None() => new(LanCheckoutPaymentIntentLoadStatus.None);
    public static LanCheckoutPaymentIntentLoadResult Restored(LanCheckoutPaymentCommand command) =>
        new(LanCheckoutPaymentIntentLoadStatus.Restored, command);
    public static LanCheckoutPaymentIntentLoadResult Invalid(string message) =>
        new(LanCheckoutPaymentIntentLoadStatus.Invalid, null, message);
    public static LanCheckoutPaymentIntentLoadResult ServerMismatch(string message) =>
        new(LanCheckoutPaymentIntentLoadStatus.ServerMismatch, null, message);
}

/// <summary>
/// Device-bound, no-SQLite storage for the one unresolved LAN checkout payment command on a client.
/// Implementations must persist only the immutable command and server binding needed for recovery;
/// never bearer tokens, credentials, PII beyond exact intent fields, totals, or success state.
/// </summary>
public interface ILanCheckoutPaymentIntentStore
{
    Task SavePendingCheckoutIntentAsync(LanCheckoutPaymentCommand command, CancellationToken cancellationToken = default);
    Task<LanCheckoutPaymentIntentLoadResult> LoadPendingCheckoutIntentAsync(CancellationToken cancellationToken = default);
    Task ClearPendingCheckoutIntentAsync(Guid commandId, CancellationToken cancellationToken = default);
}
