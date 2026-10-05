namespace Pos.Core;

public enum LanCashPaymentIntentLoadStatus
{
    None,
    Restored,
    Invalid,
    ServerMismatch
}

public sealed record LanCashPaymentIntentLoadResult(
    LanCashPaymentIntentLoadStatus Status,
    LanCashPaymentCommand? Command = null,
    string? RecoveryMessage = null)
{
    public static LanCashPaymentIntentLoadResult None() => new(LanCashPaymentIntentLoadStatus.None);
    public static LanCashPaymentIntentLoadResult Restored(LanCashPaymentCommand command) =>
        new(LanCashPaymentIntentLoadStatus.Restored, command);
    public static LanCashPaymentIntentLoadResult Invalid(string message) =>
        new(LanCashPaymentIntentLoadStatus.Invalid, null, message);
    public static LanCashPaymentIntentLoadResult ServerMismatch(string message) =>
        new(LanCashPaymentIntentLoadStatus.ServerMismatch, null, message);
}

/// <summary>
/// Device-bound, no-SQLite storage for the one unresolved LAN cash payment command on a client.
/// Implementations must persist only the immutable command and server binding needed for recovery;
/// never bearer tokens, credentials, PII beyond exact intent fields, totals, or success state.
/// </summary>
public interface ILanCashPaymentIntentStore
{
    Task SavePendingCashIntentAsync(LanCashPaymentCommand command, CancellationToken cancellationToken = default);
    Task<LanCashPaymentIntentLoadResult> LoadPendingCashIntentAsync(CancellationToken cancellationToken = default);
    Task ClearPendingCashIntentAsync(Guid commandId, CancellationToken cancellationToken = default);
}
