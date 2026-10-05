namespace Pos.Core;

/// <summary>IDs and requested quantity only; catalogue prices and actor are server-owned.</summary>
public sealed record LanAddBillLineCommand(Guid CommandId, string BillId, int ExpectedRevision,
    string ProductId, int Quantity, string Note, IReadOnlyList<LanBillOptionSelection> Selections);
public sealed record LanAddBillLineReceipt(LanAddBillLineCommand Command, int ResultRevision);

public interface ILanBillLineAdditionStore
{
    Task<LanBillEditResult> AddLineAsync(LanAddBillLineCommand command, string actorId, string shiftId);
    Task<LanAddBillLineReceipt?> FindAddLineReceiptAsync(LanAddBillLineCommand command, string actorId, string shiftId);
}
