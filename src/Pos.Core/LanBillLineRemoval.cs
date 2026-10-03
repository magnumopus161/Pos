namespace Pos.Core;

/// <summary>Remove one observed line, never an entire bill. Prices and actor remain server-owned.</summary>
public sealed record LanRemoveBillLineCommand(Guid CommandId, string BillId, int ExpectedRevision,
    int LineIndex, string ExpectedLineFingerprint);
public sealed record LanRemoveBillLineReceipt(LanRemoveBillLineCommand Command, int ResultRevision);

public interface ILanBillLineRemovalStore
{
    Task<LanBillEditResult> RemoveLineAsync(LanRemoveBillLineCommand command, string actorId, string shiftId);
    Task<LanRemoveBillLineReceipt?> FindRemoveLineReceiptAsync(LanRemoveBillLineCommand command, string actorId, string shiftId);
}
