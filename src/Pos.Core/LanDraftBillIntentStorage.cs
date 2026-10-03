namespace Pos.Core;

public enum LanDraftBillIntentLoadStatus { None, Restored, Invalid, ServerMismatch, ActorMismatch }

public sealed record LanDraftBillIntentLoadResult(LanDraftBillIntentLoadStatus Status,
    LanSaveDraftBillCommand? Command = null, string? RecoveryMessage = null)
{
    public static LanDraftBillIntentLoadResult None() => new(LanDraftBillIntentLoadStatus.None);
    public static LanDraftBillIntentLoadResult Restored(LanSaveDraftBillCommand command) => new(LanDraftBillIntentLoadStatus.Restored, command);
    public static LanDraftBillIntentLoadResult Invalid(string message) => new(LanDraftBillIntentLoadStatus.Invalid, null, message);
    public static LanDraftBillIntentLoadResult ServerMismatch(string message) => new(LanDraftBillIntentLoadStatus.ServerMismatch, null, message);
    public static LanDraftBillIntentLoadResult ActorMismatch(string message) => new(LanDraftBillIntentLoadStatus.ActorMismatch, null, message);
}

/// <summary>Device secure storage, never business SQLite or proof of commitment. Save and await before POST.
/// Missing receipts/network failures must not clear or replace the original actor/shift/server-bound intent.</summary>
public interface ILanDraftBillIntentStore
{
    Task SavePendingDraftBillAsync(LanSaveDraftBillCommand command, string actorId, string shiftId, CancellationToken cancellationToken = default);
    Task<LanDraftBillIntentLoadResult> LoadPendingDraftBillAsync(string actorId, string shiftId, CancellationToken cancellationToken = default);
    Task ClearPendingDraftBillAsync(Guid commandId, string actorId, string shiftId, CancellationToken cancellationToken = default);
}
