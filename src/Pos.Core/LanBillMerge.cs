namespace Pos.Core;

/// <summary>Merge one observed table-bound unpaid source into one observed unpaid target.</summary>
public sealed record LanMergeBillCommand(Guid CommandId, string SourceBillId, int ExpectedSourceRevision,
    string TargetBillId, int ExpectedTargetRevision, string SourceTableId, string ExpectedSourceTableRevision,
    string TargetTableId, string ExpectedTargetTableRevision);

public sealed record LanMergeBillResult(LanBillEditOutcome Outcome, int? Revision = null,
    LanBillSummary? SourceBill = null, LanBillSummary? TargetBill = null,
    LanTableSummary? SourceTable = null, LanTableSummary? TargetTable = null);

public sealed record LanMergeBillReceipt(LanMergeBillCommand Command, int ResultSourceRevision,
    int ResultTargetRevision, string ResultSourceTableRevision, string ResultTargetTableRevision);

public interface ILanBillMergeStore
{
    Task<LanMergeBillResult> MergeBillAsync(LanMergeBillCommand command, string actorId, string shiftId);
    Task<LanMergeBillReceipt?> FindMergeBillReceiptAsync(LanMergeBillCommand command, string actorId, string shiftId);
}
