namespace Pos.Core;

/// <summary>Prototype wire protocol. Bump before shipping incompatible payloads.</summary>
public static class LanProtocol
{
    public const int Version = 1;

    public static bool IsCompatible(LanHealthResponse? response) =>
        response is { Status: "ready", ProtocolVersion: Version };
}

public sealed record LanHealthResponse(string Status, int ProtocolVersion);

/// <summary>Minimal read-only table projection; never serialize an order or storage entity.</summary>
public sealed record LanAreaSummary(string Id, string Name, int SortOrder);
public sealed record LanTableSummary(string Id, string AreaId, string Name, DiningTableStatus Status, int Seats, string? Revision = null);
public sealed record LanTablesSnapshot(IReadOnlyList<LanAreaSummary> Areas, IReadOnlyList<LanTableSummary> Tables);
/// <summary>Display-only catalogue; server must reprice and reauthorize any future bill command.</summary>
public sealed record LanMenuItem(string Id, string Name, decimal DisplayPrice, string Category, string? CategoryId);
public sealed record LanMenuSnapshot(IReadOnlyList<LanMenuItem> Items);
/// <summary>Active bill discovery only; never send CartJson, customer data or payment details.</summary>
// Narrow plain-item bill creation: server owns table reservation, prices and order code.
// Not a general cart-save, checkout or payment contract.
public sealed record LanCreateBillLine(string ProductId, int Quantity);
public sealed record LanCreatePlainBillCommand(Guid CommandId, string TableId, string ExpectedTableRevision,
    IReadOnlyList<LanCreateBillLine> Lines);
public enum LanCreateBillOutcome { Applied, Replayed, Conflict, Invalid }
public sealed record LanCreateBillResult(LanCreateBillOutcome Outcome, string? BillId = null,
    string? OrderCode = null, int? Revision = null);
public interface ILanPlainBillCreateStore
{
    Task<LanCreateBillResult> CreatePlainBillAsync(LanCreatePlainBillCommand command, string actorId, string shiftId);
    Task<LanCreateBillResult?> FindCommittedPlainBillAsync(LanCreatePlainBillCommand command, string actorId, string shiftId);
}

public sealed record LanBillSummary(string Id, string OrderCode, int Revision, OpenBillState State);
public sealed record LanActiveBillsSnapshot(IReadOnlyList<LanBillSummary> Bills);
/// <summary>Display-only snapshot. No notes, customer, options, modifiers or raw cart JSON.</summary>
public sealed record LanBillLine(string ProductId, string Name, int Quantity, decimal DisplayUnitPrice);
public sealed record LanBillDetail(LanBillSummary Bill, IReadOnlyList<LanBillLine> Lines);
/// <summary>Revision-only change notification; client must refetch authoritative bill state.</summary>
public sealed record LanBillRevision(string BillId, int Revision, OpenBillState State);
/// <summary>Open-bill audit notification only; refetch the authoritative state.</summary>
public sealed record LanBillEvent(long Sequence, string BillId, int Revision, string Kind);
public sealed record LanBillEventPage(string? Epoch, long HighWatermark, bool ResyncRequired,
    IReadOnlyList<LanBillEvent> Events);
/// <summary>One SQLite snapshot of active bill IDs and the event cursor. No cart or financial data.</summary>
public sealed record LanActiveBillCursorSnapshot(string? Epoch, long HighWatermark,
    IReadOnlyList<LanBillSummary> Bills);
public interface ILanBillEventJournal
{
    Task<LanBillEventPage> ReadAsync(string? epoch, long afterSequence, int limit = 64);
    Task<LanActiveBillCursorSnapshot> ActiveBillSnapshotAsync();
}

/// <summary>Idempotent bill lock only; this does not charge or record a payment.</summary>
public sealed record LanLockBillCommand(Guid CommandId, string BillId, int ExpectedRevision);
public sealed record LanLockBillReceipt(LanLockBillCommand Command, int ResultRevision);
public enum LanBillLockOutcome { Applied, Replayed, Conflict, Missing, Invalid }
public sealed record LanLockBillResult(LanBillLockOutcome Outcome, int? Revision = null);
public interface ILanBillLockStore
{
    Task<LanLockBillResult> LockAsync(LanLockBillCommand command, string actorId, string shiftId);
    Task<LanLockBillReceipt?> FindCommittedAsync(Guid commandId, string actorId, string shiftId);
}

/// <summary>Prototype quantity adjustment on a plain, unsent bill line; no payment or pricing override.</summary>
public sealed record LanChangeBillQuantityCommand(Guid CommandId, string BillId, int ExpectedRevision,
    string ProductId, int Delta);
public sealed record LanChangeBillQuantityReceipt(LanChangeBillQuantityCommand Command, int ResultRevision);
public enum LanBillEditOutcome { Applied, Replayed, Conflict, Missing, Invalid }
public sealed record LanBillEditResult(LanBillEditOutcome Outcome, int? Revision = null);
public interface ILanBillEditStore
{
    Task<LanBillEditResult> ChangeQuantityAsync(LanChangeBillQuantityCommand command, string actorId, string shiftId);
    Task<LanChangeBillQuantityReceipt?> FindQuantityReceiptAsync(Guid commandId, string actorId, string shiftId);
}

/// <summary>Limited proof-of-concept transition: cleaning -> available, never order/payment state.</summary>
public sealed record LanCleanTableCommand(Guid CommandId, string TableId, string ExpectedRevision);
public enum LanCommandOutcome { Applied, Replayed, Conflict, Missing, Invalid }
public sealed record LanCleanTableResult(LanCommandOutcome Outcome, string? Revision = null);
/// <summary>Committed intent and result together; command ID alone is not proof of this request.</summary>
public sealed record LanCleanTableReceipt(LanCleanTableCommand Command, string ResultRevision);
public interface ILanTableCommandStore
{
    Task<LanCleanTableResult> MarkCleanAsync(LanCleanTableCommand command, string actorId, string shiftId);
    Task<LanCleanTableReceipt?> FindCommittedAsync(Guid commandId, string actorId, string shiftId);
}
