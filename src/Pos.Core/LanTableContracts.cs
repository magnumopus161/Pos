using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pos.Core;

/// <summary>Prototype wire protocol. Bump before shipping incompatible payloads.</summary>
public static class LanProtocol
{
    public const int Version = 2;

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
public sealed record LanMenuSnapshot(IReadOnlyList<LanMenuItem> Items, string? Revision = null,
    IReadOnlyList<MenuOptionGroup>? OptionGroups = null,
    IReadOnlyList<ProductOptionAssignment>? OptionAssignments = null);
/// <summary>Active bill discovery only; never send CartJson, customer data or payment details.</summary>
// Narrow plain-item bill creation: server owns table reservation, prices and order code.
// Not a general cart-save, checkout or payment contract.
public sealed record LanCreateBillLine(string ProductId, int Quantity);

/// <summary>
/// Short-lived ownership intent for a not-yet-saved dine-in cart. ReservationId is client-generated,
/// but ownership is bound by the server to the authenticated actor and open shift.
/// </summary>
public sealed record LanReserveTableCommand(Guid ReservationId, string TableId, string ExpectedTableRevision);
public sealed record LanMoveTableReservationCommand(Guid ReservationId, string SourceTableId,
    string ExpectedSourceRevision, string TargetTableId, string ExpectedTargetRevision);
public sealed record LanReleaseTableReservationCommand(Guid ReservationId, string TableId, string ExpectedTableRevision);
public sealed record LanTableReservationLookup(Guid ReservationId);
public enum LanTableReservationOutcome { Applied, Replayed, Conflict, Missing, Invalid }
public sealed record LanTableReservationResult(LanTableReservationOutcome Outcome, string? TableId = null,
    string? TableRevision = null, DiningTableStatus? TableStatus = null, Guid? ReservationId = null);
public interface ITableReservationClient
{
    Task<LanTableReservationResult> ReserveAsync(LanReserveTableCommand command);
    Task<LanTableReservationResult> MoveAsync(LanMoveTableReservationCommand command);
    Task<LanTableReservationResult> ReleaseAsync(LanReleaseTableReservationCommand command);
    Task<LanTableReservationResult?> FindAsync(Guid reservationId);
}

public interface ILanTableReservationStore
{
    Task<LanTableReservationResult> ReserveAsync(LanReserveTableCommand command, string actorId, string shiftId);
    Task<LanTableReservationResult> MoveAsync(LanMoveTableReservationCommand command, string actorId, string shiftId);
    Task<LanTableReservationResult> ReleaseAsync(LanReleaseTableReservationCommand command, string actorId, string shiftId);
    Task<LanTableReservationResult?> FindAsync(Guid reservationId, string actorId, string shiftId);
    Task<LanTableReservationResult?> FindCurrentAsync(string actorId, string shiftId);
}

public sealed record LanCreatePlainBillCommand(Guid CommandId, string TableId, string ExpectedTableRevision,
    IReadOnlyList<LanCreateBillLine> Lines, Guid? ReservationId = null);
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
/// <summary>Display-only line projection; never expose raw cart JSON or customer data.</summary>
public sealed record LanBillLine(string ProductId, string Name, int Quantity, decimal DisplayUnitPrice,
    string? Note = null, IReadOnlyList<string>? OptionLabels = null, bool CanChangeQuantity = true,
    string? LineFingerprint = null, IReadOnlyList<LanBillOptionSelection>? OptionSelections = null)
{
    public static IReadOnlyList<LanBillLine> FromCart(Cart cart) => cart.Lines.Select(line =>
        new LanBillLine(line.Product.Id, line.Product.Name, line.Quantity, line.UnitPrice,
            line.Note, line.SelectedOptions.Select(option => option.ValueLabel).ToArray(),
            string.IsNullOrEmpty(line.Note) && line.SelectedOptions.Count == 0 && !line.IsCombo &&
            cart.Lines.Count(other => other.Product.Id == line.Product.Id) == 1 &&
            cart.Adjustments.Count == 0 && cart.AppliedPrices.Count == 0 &&
            cart.AppliedServiceCharges.Count == 0 && cart.PriceOverrides.Count == 0 &&
            line.InventoryOverride is null && line.OverrideUnitPrice is null &&
            line.ScheduledUnitPrice is null && line.PreparationStatus == PreparationLineStatus.New,
            Fingerprint(line), line.SelectedOptions.Select(option =>
                new LanBillOptionSelection(option.GroupId, option.ValueId)).ToArray())).ToArray();

    public static string Fingerprint(CartLine line) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        JsonSerializer.Serialize(new
        {
            ProductId = line.Product.Id,
            ProductName = line.Product.Name,
            ProductPrice = line.Product.Price,
            line.Quantity,
            Note = line.Note ?? string.Empty,
            Options = line.SelectedOptions
                .OrderBy(option => option.GroupId, StringComparer.Ordinal)
                .ThenBy(option => option.ValueId, StringComparer.Ordinal)
                .Select(option => new { option.GroupId, option.GroupLabel, option.ValueId, option.ValueLabel, option.PriceAdjustment }),
            line.PreparationStatus,
            line.OverrideUnitPrice,
            line.ScheduledUnitPrice,
            PriceOverride = line.PriceOverride is null ? null : new { line.PriceOverride.BeforeUnitPrice, line.PriceOverride.AfterUnitPrice, line.PriceOverride.Reason },
            InventoryOverride = line.InventoryOverride is null ? null : new { line.InventoryOverride.Id, line.InventoryOverride.ProductId, line.InventoryOverride.Quantity, line.InventoryOverride.Reason, line.InventoryOverride.RequesterId, line.InventoryOverride.ApproverId, line.InventoryOverride.CreatedAt },
            Combo = line.ComboComponents
                .OrderBy(component => component.SlotId, StringComparer.Ordinal)
                .ThenBy(component => component.SlotIndex)
                .ThenBy(component => component.ProductId, StringComparer.Ordinal)
                .Select(component => new
                {
                    component.SlotId,
                    component.SlotLabel,
                    component.ProductId,
                    component.ProductName,
                    component.BasePrice,
                    component.Note,
                    component.SlotIndex,
                    component.PriceAdjustment,
                    Options = component.SelectedOptions
                        .OrderBy(option => option.GroupId, StringComparer.Ordinal)
                        .ThenBy(option => option.ValueId, StringComparer.Ordinal)
                        .Select(option => new { option.GroupId, option.GroupLabel, option.ValueId, option.ValueLabel, option.PriceAdjustment })
                })
        }))));
}
public sealed record LanBillDetail(LanBillSummary Bill, IReadOnlyList<LanBillLine> Lines);
/// <summary>Revision-only change notification; client must refetch authoritative bill state.</summary>
public sealed record LanBillRevision(string BillId, int Revision, OpenBillState State);
/// <summary>Open-bill audit notification only; refetch the authoritative state.</summary>
public sealed record LanBillEvent(long Sequence, string BillId, int Revision, string Kind);
public sealed record LanBillEventPage(string? Epoch, long HighWatermark, bool ResyncRequired,
    IReadOnlyList<LanBillEvent> Events);
public sealed record LanBillEventCursor(string? Epoch, long AfterSequence);
/// <summary>One SQLite snapshot of active bill IDs and the event cursor. No cart or financial data.</summary>
public sealed record LanActiveBillCursorSnapshot(string? Epoch, long HighWatermark,
    IReadOnlyList<LanBillSummary> Bills);
public interface ILanBillEventJournal
{
    Task<LanBillEventPage> ReadAsync(string? epoch, long afterSequence, int limit = 64);
    Task<LanActiveBillCursorSnapshot> ActiveBillSnapshotAsync();
}

public sealed record LanWorkspaceCapabilities(
    IReadOnlyList<string> Routes,
    IReadOnlyList<string> Actions,
    IReadOnlyList<string> Flags,
    int MaxPageSize,
    int LongPollSeconds,
    bool CashOnlyPayments,
    IReadOnlyList<string> UnsupportedWorkflows,
    bool CanReadSales,
    bool HasTablesModule,
    bool HasOpenShift);

public sealed record LanWorkspaceBillSummary(
    string Id,
    string OrderCode,
    int Revision,
    OpenBillState State,
    string? TableId,
    string? TableName);

public sealed record LanWorkspaceBillDetail(
    LanWorkspaceBillSummary Bill,
    IReadOnlyList<LanBillLine> Lines,
    decimal Subtotal,
    decimal Tax,
    decimal Total);

public sealed record LanWorkspaceTombstone(
    string BillId,
    string OrderCode,
    int FinalRevision,
    OpenBillState FinalState,
    string? TableId,
    string? TableRevision,
    string? PaymentSessionId);

public sealed record LanWorkspaceSnapshot(
    int ProtocolVersion,
    int SchemaVersion,
    string? ServerEpoch,
    long HighWatermark,
    DateTimeOffset CapturedAt,
    LanWorkspaceCapabilities Capabilities,
    LanMenuSnapshot Menu,
    LanTablesSnapshot Tables,
    IReadOnlyList<LanWorkspaceBillDetail> Bills,
    IReadOnlyList<LanWorkspaceTombstone> Tombstones);

public sealed record LanWorkspaceEvent(long Sequence, string Domain, string EntityId, string Revision,
    string Kind, DateTimeOffset OccurredAt);
public sealed record LanWorkspaceEventCursor(string? Epoch, long AfterSequence, int Limit = 64);
public sealed record LanWorkspaceEventPage(string? Epoch, long HighWatermark, bool ResyncRequired,
    IReadOnlyList<LanWorkspaceEvent> Events);

public interface ILanWorkspaceSnapshotStore
{
    Task<LanWorkspaceSnapshot> CaptureAsync(LanActor actor, LanWorkspaceCapabilities capabilities,
        CancellationToken cancellationToken = default);
}

public interface ILanWorkspaceEventJournal
{
    Task<LanWorkspaceEventPage> ReadAsync(string? epoch, long afterSequence, int limit = 64,
        CancellationToken cancellationToken = default);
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

public sealed record LanCashPaymentCommand(
    Guid CommandId,
    string BillId,
    int ExpectedBillRevision,
    decimal Tendered,
    string? CustomerName = null,
    string? Note = null);

public enum LanCashPaymentOutcome
{
    Applied,
    Replayed,
    Conflict,
    Missing,
    Invalid,
    ChangedIntent
}

public sealed record LanCashPaymentResult(
    LanCashPaymentOutcome Outcome,
    string? OrderCode = null,
    string? PaymentSessionId = null,
    string? BillId = null,
    int? BillRevision = null,
    string? TableId = null,
    string? TableRevision = null,
    decimal? Total = null,
    decimal? Tendered = null,
    decimal? Change = null,
    DateTimeOffset? PaidAt = null);

public sealed record LanCashPaymentReceipt(
    LanCashPaymentCommand Command,
    string ActorId,
    string ShiftId,
    string OrderCode,
    string PaymentSessionId,
    string BillId,
    int ExpectedBillRevision,
    int ResultBillRevision,
    string? TableId,
    string? ResultTableRevision,
    decimal Total,
    decimal Tendered,
    decimal Change,
    DateTimeOffset PaidAt);

public interface ILanCashPaymentStore
{
    Task<LanCashPaymentResult> PayCashAsync(LanCashPaymentCommand command, string actorId, string actorName, string shiftId);
    Task<LanCashPaymentResult?> FindCashPaymentAsync(LanCashPaymentCommand command, string actorId, string shiftId);
}

public sealed record LanReleasePaymentCommand(
    Guid CommandId,
    string BillId,
    int ExpectedBillRevision,
    string? ExpectedTableId,
    string? ExpectedTableRevision);

public enum LanReleasePaymentOutcome
{
    Applied,
    Replayed,
    Conflict,
    Missing,
    Invalid,
    ChangedIntent
}

public sealed record LanReleasePaymentResult(
    LanReleasePaymentOutcome Outcome,
    string? BillId = null,
    int? BillRevision = null,
    OpenBillState? BillState = null,
    string? TableId = null,
    string? TableRevision = null,
    DiningTableStatus? TableStatus = null);

public sealed record LanReleasePaymentReceipt(
    LanReleasePaymentCommand Command,
    string ActorId,
    string ShiftId,
    string BillId,
    int ExpectedBillRevision,
    int ResultBillRevision,
    string? TableId,
    string? ExpectedTableRevision,
    string? ResultTableRevision,
    DateTimeOffset ReleasedAt);

public interface ILanReleasePaymentStore
{
    Task<LanReleasePaymentResult> ReleasePaymentAsync(LanReleasePaymentCommand command, string actorId, string shiftId);
    Task<LanReleasePaymentReceipt?> FindReleasePaymentReceiptAsync(LanReleasePaymentCommand command, string actorId, string shiftId);
}

/// <summary>Prototype quantity adjustment on a plain, unsent bill line; no payment or pricing override.</summary>
public sealed record LanChangeBillQuantityCommand(Guid CommandId, string BillId, int ExpectedRevision,
    string ProductId, int Delta);
public sealed record LanChangeBillQuantityReceipt(LanChangeBillQuantityCommand Command, int ResultRevision);
public sealed record LanChangeBillLineNoteCommand(Guid CommandId, string BillId, int ExpectedRevision,
    int LineIndex, string ExpectedLineFingerprint, string? Note);
public sealed record LanChangeBillLineNoteReceipt(LanChangeBillLineNoteCommand Command, int ResultRevision);
public enum LanBillEditOutcome { Applied, Replayed, Conflict, Missing, Invalid }
public sealed record LanBillEditResult(LanBillEditOutcome Outcome, int? Revision = null);
public interface ILanBillEditStore
{
    Task<LanBillEditResult> ChangeQuantityAsync(LanChangeBillQuantityCommand command, string actorId, string shiftId);
    Task<LanChangeBillQuantityReceipt?> FindQuantityReceiptAsync(Guid commandId, string actorId, string shiftId);
    Task<LanBillEditResult> ChangeLineNoteAsync(LanChangeBillLineNoteCommand command, string actorId, string shiftId);
    Task<LanChangeBillLineNoteReceipt?> FindLineNoteReceiptAsync(LanChangeBillLineNoteCommand command, string actorId, string shiftId);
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
