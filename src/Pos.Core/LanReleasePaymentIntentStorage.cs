namespace Pos.Core;

public enum LanReleasePaymentIntentLoadStatus
{
    None,
    Restored,
    Invalid,
    ServerMismatch
}

public sealed record LanReleasePaymentIntentLoadResult(
    LanReleasePaymentIntentLoadStatus Status,
    LanReleasePaymentCommand? Command = null,
    string? RecoveryMessage = null)
{
    public static LanReleasePaymentIntentLoadResult None() => new(LanReleasePaymentIntentLoadStatus.None);
    public static LanReleasePaymentIntentLoadResult Restored(LanReleasePaymentCommand command) =>
        new(LanReleasePaymentIntentLoadStatus.Restored, command);
    public static LanReleasePaymentIntentLoadResult Invalid(string message) =>
        new(LanReleasePaymentIntentLoadStatus.Invalid, null, message);
    public static LanReleasePaymentIntentLoadResult ServerMismatch(string message) =>
        new(LanReleasePaymentIntentLoadStatus.ServerMismatch, null, message);
}

/// <summary>
/// Device-bound storage for one unresolved LAN release-payment command. Store only endpoint/pin
/// binding and immutable command fields; never bearer, credentials, totals, PII or success state.
/// </summary>
public interface ILanReleasePaymentIntentStore
{
    Task SavePendingReleasePaymentIntentAsync(LanReleasePaymentCommand command, CancellationToken cancellationToken = default);
    Task<LanReleasePaymentIntentLoadResult> LoadPendingReleasePaymentIntentAsync(CancellationToken cancellationToken = default);
    Task ClearPendingReleasePaymentIntentAsync(Guid commandId, CancellationToken cancellationToken = default);
}
