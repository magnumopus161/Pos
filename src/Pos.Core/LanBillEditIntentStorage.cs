namespace Pos.Core;

public enum LanBillEditIntentLoadStatus { None, Restored, Invalid, ServerMismatch }
public enum LanBillEditIntentKind { Quantity, LineNote, LineOptions, LineRemoval, LineAddition, FinalLineVoid, Transfer, Merge, Split }

public sealed record LanBillEditIntent(
    LanBillEditIntentKind Kind,
    LanChangeBillQuantityCommand? Quantity,
    LanChangeBillLineNoteCommand? LineNote,
    LanChangeBillLineOptionsCommand? LineOptions = null,
    LanRemoveBillLineCommand? LineRemoval = null,
    LanAddBillLineCommand? LineAddition = null,
    LanVoidFinalLineCommand? FinalLineVoid = null,
    LanTransferBillCommand? Transfer = null,
    LanMergeBillCommand? Merge = null,
    LanSplitBillCommand? Split = null)
{
    public static LanBillEditIntent ForQuantity(LanChangeBillQuantityCommand command) =>
        new(LanBillEditIntentKind.Quantity, command, null);

    public static LanBillEditIntent ForLineNote(LanChangeBillLineNoteCommand command) =>
        new(LanBillEditIntentKind.LineNote, null, command);

    public static LanBillEditIntent ForLineOptions(LanChangeBillLineOptionsCommand command) =>
        new(LanBillEditIntentKind.LineOptions, null, null, command);

    public static LanBillEditIntent ForLineRemoval(LanRemoveBillLineCommand command) =>
        new(LanBillEditIntentKind.LineRemoval, null, null, null, command);

    public static LanBillEditIntent ForLineAddition(LanAddBillLineCommand command) =>
        new(LanBillEditIntentKind.LineAddition, null, null, null, null, command);

    public static LanBillEditIntent ForFinalLineVoid(LanVoidFinalLineCommand command) =>
        new(LanBillEditIntentKind.FinalLineVoid, null, null, null, null, null, command);

    public static LanBillEditIntent ForTransfer(LanTransferBillCommand command) =>
        new(LanBillEditIntentKind.Transfer, null, null, null, null, null, null, command);

    public static LanBillEditIntent ForMerge(LanMergeBillCommand command) =>
        new(LanBillEditIntentKind.Merge, null, null, Merge: command);

    public static LanBillEditIntent ForSplit(LanSplitBillCommand command) =>
        new(LanBillEditIntentKind.Split, null, null, Split: command);

    public Guid CommandId => Kind switch
    {
        LanBillEditIntentKind.Quantity when Quantity is not null => Quantity.CommandId,
        LanBillEditIntentKind.LineNote when LineNote is not null => LineNote.CommandId,
        LanBillEditIntentKind.LineOptions when LineOptions is not null => LineOptions.CommandId,
        LanBillEditIntentKind.LineRemoval when LineRemoval is not null => LineRemoval.CommandId,
        LanBillEditIntentKind.LineAddition when LineAddition is not null => LineAddition.CommandId,
        LanBillEditIntentKind.FinalLineVoid when FinalLineVoid is not null => FinalLineVoid.CommandId,
        LanBillEditIntentKind.Transfer when Transfer is not null => Transfer.CommandId,
        LanBillEditIntentKind.Merge when Merge is not null => Merge.CommandId,
        LanBillEditIntentKind.Split when Split is not null => Split.CommandId,
        _ => Guid.Empty
    };

    public string? BillId => Kind switch
    {
        LanBillEditIntentKind.Quantity => Quantity?.BillId,
        LanBillEditIntentKind.LineNote => LineNote?.BillId,
        LanBillEditIntentKind.LineOptions => LineOptions?.BillId,
        LanBillEditIntentKind.LineRemoval => LineRemoval?.BillId,
        LanBillEditIntentKind.LineAddition => LineAddition?.BillId,
        LanBillEditIntentKind.FinalLineVoid => FinalLineVoid?.BillId,
        LanBillEditIntentKind.Transfer => Transfer?.BillId,
        LanBillEditIntentKind.Merge => Merge?.SourceBillId,
        LanBillEditIntentKind.Split => Split?.SourceBillId,
        _ => null
    };
}

public sealed record LanBillEditIntentLoadResult(LanBillEditIntentLoadStatus Status,
    LanBillEditIntent? Intent = null, string? RecoveryMessage = null);

/// <summary>One endpoint/pin-bound unresolved bill edit intent, never local proof of success.</summary>
public interface ILanBillEditIntentStore
{
    Task SavePendingBillEditAsync(LanBillEditIntent intent, CancellationToken cancellationToken = default);
    Task<LanBillEditIntentLoadResult> LoadPendingBillEditAsync(CancellationToken cancellationToken = default);
    Task ClearPendingBillEditAsync(Guid commandId, CancellationToken cancellationToken = default);
}
