namespace Pos.Core;

/// <summary>Move an existing unpaid bill between two observed tables; no client prices or actor.</summary>
public sealed record LanTransferBillCommand(Guid CommandId, string BillId, int ExpectedRevision,
    string SourceTableId, string ExpectedSourceTableRevision, string TargetTableId, string ExpectedTargetTableRevision);

public sealed record LanTransferBillResult(LanBillEditOutcome Outcome, int? Revision = null,
    LanBillSummary? CurrentBill = null, LanTableSummary? SourceTable = null, LanTableSummary? TargetTable = null);

public sealed record LanTransferBillReceipt(LanTransferBillCommand Command, int ResultRevision,
    string ResultSourceTableRevision, string ResultTargetTableRevision);

public interface ILanBillTransferStore
{
    Task<LanTransferBillResult> TransferBillAsync(LanTransferBillCommand command, string actorId, string shiftId);
    Task<LanTransferBillReceipt?> FindTransferBillReceiptAsync(LanTransferBillCommand command, string actorId, string shiftId);
}
