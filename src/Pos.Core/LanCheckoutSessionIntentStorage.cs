namespace Pos.Core;

public enum LanCheckoutSessionIntentLoadStatus
{
    None,
    Restored,
    /// <summary>Unreadable, oversized, malformed or unsupported payload. Support-blocked; never overwritten.</summary>
    Invalid,
    /// <summary>Bound to another endpoint/certificate pin. Support-blocked; never overwritten.</summary>
    ServerMismatch,
    /// <summary>Bound to another actor or shift (or none supplied). Support-blocked; never overwritten.</summary>
    ActorMismatch
}

public sealed record LanCheckoutSessionIntentLoadResult<TCommand>(
    LanCheckoutSessionIntentLoadStatus Status,
    TCommand? Command = null,
    string? RecoveryMessage = null) where TCommand : class
{
    public static LanCheckoutSessionIntentLoadResult<TCommand> None() => new(LanCheckoutSessionIntentLoadStatus.None);
    public static LanCheckoutSessionIntentLoadResult<TCommand> Restored(TCommand command) =>
        new(LanCheckoutSessionIntentLoadStatus.Restored, command);
    public static LanCheckoutSessionIntentLoadResult<TCommand> Invalid(string message) =>
        new(LanCheckoutSessionIntentLoadStatus.Invalid, null, message);
    public static LanCheckoutSessionIntentLoadResult<TCommand> ServerMismatch(string message) =>
        new(LanCheckoutSessionIntentLoadStatus.ServerMismatch, null, message);
    public static LanCheckoutSessionIntentLoadResult<TCommand> ActorMismatch(string message) =>
        new(LanCheckoutSessionIntentLoadStatus.ActorMismatch, null, message);

    /// <summary>True when storage state forbids any new command until support reconciles it.</summary>
    public bool IsSupportBlocked => Status is LanCheckoutSessionIntentLoadStatus.Invalid
        or LanCheckoutSessionIntentLoadStatus.ServerMismatch or LanCheckoutSessionIntentLoadStatus.ActorMismatch;
}

/// <summary>
/// Device-bound, no-SQLite storage for the one unresolved <see cref="LanPrepareCheckoutCommand"/>. The payload is the
/// immutable command plus endpoint/pin and actor/shift binding only; never a bearer, session, total or success state.
/// Save must complete before the POST is sent. An exact repeat is idempotent; a different pending command or a
/// support-blocked state refuses to overwrite.
/// </summary>
public interface ILanCheckoutPreparationIntentStore
{
    Task SavePendingCheckoutPreparationAsync(LanPrepareCheckoutCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
    Task<LanCheckoutSessionIntentLoadResult<LanPrepareCheckoutCommand>> LoadPendingCheckoutPreparationAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default);
    Task ClearPendingCheckoutPreparationAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
}

/// <summary>Same contract for the one unresolved <see cref="LanSettlePreparedCheckoutCommand"/> (a payment intent).</summary>
public interface ILanPreparedSettlementIntentStore
{
    Task SavePendingPreparedSettlementAsync(LanSettlePreparedCheckoutCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
    Task<LanCheckoutSessionIntentLoadResult<LanSettlePreparedCheckoutCommand>> LoadPendingPreparedSettlementAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default);
    Task ClearPendingPreparedSettlementAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// And for the one unresolved <see cref="LanApplyDepositCommand"/>: applying a deposit changes a stored session, so
/// a lost reply must be reconcilable against the Server's exact receipt rather than retried blindly.
/// </summary>
public interface ILanPreparedDepositIntentStore
{
    Task SavePendingPreparedDepositAsync(LanApplyDepositCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
    Task<LanCheckoutSessionIntentLoadResult<LanApplyDepositCommand>> LoadPendingPreparedDepositAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default);
    Task ClearPendingPreparedDepositAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// And for the one unresolved <see cref="LanCreateSessionQrCommand"/>: a QR request is a payment intent, so a lost
/// reply must be reconciled against the Server's exact receipt - never re-requested, which could issue a second QR.
/// </summary>
public interface ILanSessionQrIntentStore
{
    Task SavePendingSessionQrAsync(LanCreateSessionQrCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
    Task<LanCheckoutSessionIntentLoadResult<LanCreateSessionQrCommand>> LoadPendingSessionQrAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default);
    Task ClearPendingSessionQrAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// And for the one unresolved <see cref="LanSettleSessionQrCommand"/>: a settlement is a payment intent too, so a lost
/// reply must be answered from the Server's exact receipt rather than retried into a second commit.
/// </summary>
public interface ILanSessionQrSettlementIntentStore
{
    Task SavePendingSessionQrSettlementAsync(LanSettleSessionQrCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
    Task<LanCheckoutSessionIntentLoadResult<LanSettleSessionQrCommand>> LoadPendingSessionQrSettlementAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default);
    Task ClearPendingSessionQrSettlementAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default);
}