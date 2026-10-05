namespace Pos.Core;

/// <summary>Split observed line quantities into a new bill on an observed available table.
/// Prices, names, totals and actor identity are resolved exclusively by the server.</summary>
public sealed record LanBillSplitLine(int LineIndex, string ExpectedLineFingerprint, int Quantity);

public sealed record LanSplitBillCommand(Guid CommandId, string SourceBillId, int ExpectedSourceRevision,
    string SourceTableId, string ExpectedSourceTableRevision, string TargetTableId,
    string ExpectedTargetTableRevision, IReadOnlyList<LanBillSplitLine> Lines);

public sealed record LanSplitBillResult(LanBillEditOutcome Outcome, int? Revision = null,
    LanBillSummary? SourceBill = null, LanBillSummary? TargetBill = null,
    LanTableSummary? SourceTable = null, LanTableSummary? TargetTable = null);

public sealed record LanSplitBillReceipt(LanSplitBillCommand Command, string TargetBillId,
    string TargetOrderCode, int ResultSourceRevision, int ResultTargetRevision,
    string ResultSourceTableRevision, string ResultTargetTableRevision);

public interface ILanBillSplitStore
{
    Task<LanSplitBillResult> SplitBillAsync(LanSplitBillCommand command, string actorId, string shiftId);
    Task<LanSplitBillReceipt?> FindSplitBillReceiptAsync(LanSplitBillCommand command, string actorId, string shiftId);
}
