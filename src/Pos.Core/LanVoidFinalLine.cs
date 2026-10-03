namespace Pos.Core;

/// <summary>Explicitly void an observed one-line Open bill; never reinterpret a removal intent.</summary>
public sealed record LanVoidFinalLineCommand(Guid CommandId, string BillId, int ExpectedRevision,
    string ExpectedLineFingerprint, string TableId, string ExpectedTableRevision);
public sealed record LanVoidFinalLineReceipt(LanVoidFinalLineCommand Command, int ResultRevision,
    string ResultTableRevision);
public sealed record LanVoidFinalLineResult(LanBillEditOutcome Outcome, int? Revision = null,
    LanBillSummary? CurrentBill = null, LanTableSummary? CurrentTable = null);

public interface ILanVoidFinalLineStore
{
    Task<LanVoidFinalLineResult> VoidFinalLineAsync(LanVoidFinalLineCommand command, string actorId, string shiftId);
    Task<LanVoidFinalLineReceipt?> FindVoidFinalLineReceiptAsync(LanVoidFinalLineCommand command, string actorId, string shiftId);
}
