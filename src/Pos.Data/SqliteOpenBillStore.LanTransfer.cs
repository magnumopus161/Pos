using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_bill_transfer_commands")]
internal sealed class LanBillTransferRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public int ResultRevision { get; set; }
    public string ResultSourceTableRevision { get; set; } = "";
    public string ResultTargetTableRevision { get; set; } = "";
}

public sealed partial class SqliteOpenBillStore : ILanBillTransferStore
{
    private static bool ValidTransfer(LanTransferBillCommand? command) => command is not null &&
        command.CommandId != Guid.Empty && command.ExpectedRevision > 0 &&
        BoundedTransferId(command.BillId) && BoundedTransferId(command.SourceTableId) &&
        BoundedTransferId(command.TargetTableId) && command.SourceTableId != command.TargetTableId &&
        BoundedTransferRevision(command.ExpectedSourceTableRevision) && BoundedTransferRevision(command.ExpectedTargetTableRevision);
    private static bool BoundedTransferId(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 128;
    private static bool BoundedTransferRevision(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 64;
    private static bool NoTransferReservation(DiningTableRow row) => string.IsNullOrEmpty(row.ReservationId) &&
        string.IsNullOrEmpty(row.ReservationActorId) && string.IsNullOrEmpty(row.ReservationShiftId);
    private static LanTableSummary? TransferTableSummary(DiningTableRow? row) => row is null ? null :
        new(row.Id, row.AreaId, row.Name, (DiningTableStatus)row.Status, row.Seats, row.UpdatedAt);

    public async Task<LanTransferBillResult> TransferBillAsync(LanTransferBillCommand command, string actorId, string shiftId)
    {
        if (!ValidTransfer(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillTransferRow>();
        var json = JsonSerializer.Serialize(command);
        LanTransferBillResult result = new(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanBillTransferRow>(key);
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == json
                    ? new(LanBillEditOutcome.Replayed, receipt.ResultRevision) : new(LanBillEditOutcome.Invalid);
                return;
            }
            var row = connection.Find<OpenBillRow>(command.BillId);
            if (row is null) { result = new(LanBillEditOutcome.Missing); return; }
            var bill = FromRow(row);
            var cart = bill.RestoreCart();
            var previous = cart.DiningTable;
            var source = connection.Find<DiningTableRow>(command.SourceTableId);
            var target = connection.Find<DiningTableRow>(command.TargetTableId);
            result = new(LanBillEditOutcome.Conflict, row.Revision,
                new(row.Id, row.OrderCode, row.Revision, (OpenBillState)row.State),
                TransferTableSummary(source), TransferTableSummary(target));
            if (row.Revision != command.ExpectedRevision || row.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(row.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(payment => payment.OrderCode == row.OrderCode) ||
                previous is null || previous.TableId != command.SourceTableId || source is null || target is null ||
                source.UpdatedAt != command.ExpectedSourceTableRevision || target.UpdatedAt != command.ExpectedTargetTableRevision ||
                !TableStillOwned(connection, previous, row.OrderCode) || !NoTransferReservation(source) ||
                cart.Reservation is not null || target.IsArchived || !NoTransferReservation(target) ||
                target.Status != (int)DiningTableStatus.Available || !string.IsNullOrWhiteSpace(target.CurrentOrderCode)) return;
            var area = connection.Find<DiningAreaRow>(target.AreaId);
            if (area is null || area.IsArchived) return;
            // Preserve captured money, options, notes and preparation snapshots; never reprice a move.
            cart.AttachDiningTable(new(target.Id, target.Name, area.Id, area.Name));
            var updated = OpenBill.Capture(bill.Id, cart, checked(row.Revision + 1));
            SyncTable(connection, previous, cart.DiningTable, bill.OrderCode);
            connection.Update(ToRow(updated));
            WriteAudit(connection, updated, actorId, shiftId, "transferred");
            WriteOperation(connection, DiningTableAuditAction.Transferred, bill, updated, actorId, shiftId);
            KitchenBillRouting.Notice(connection, bill, updated, actorId, shiftId, "CHUYỂN BÀN · không làm lại món");
            SqliteLanWorkspaceStore.Append(connection, "bill", updated.Id,
                updated.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture), "bill.transferred");
            source = connection.Find<DiningTableRow>(source.Id)!;
            target = connection.Find<DiningTableRow>(target.Id)!;
            connection.Insert(new LanBillTransferRow { CommandId = key, CommandJson = json,
                ActorId = actorId, ShiftId = shiftId, ResultRevision = updated.Revision,
                ResultSourceTableRevision = source.UpdatedAt!, ResultTargetTableRevision = target.UpdatedAt! });
            result = new(LanBillEditOutcome.Applied, updated.Revision,
                new(updated.Id, updated.OrderCode, updated.Revision, updated.State),
                TransferTableSummary(source), TransferTableSummary(target));
        });
        return result;
    }

    public async Task<LanTransferBillReceipt?> FindTransferBillReceiptAsync(
        LanTransferBillCommand command, string actorId, string shiftId)
    {
        if (!ValidTransfer(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillTransferRow>();
        var receipt = await _db.FindAsync<LanBillTransferRow>(command.CommandId.ToString("D"));
        return receipt is not null && receipt.ActorId == actorId && receipt.ShiftId == shiftId &&
            receipt.CommandJson == JsonSerializer.Serialize(command)
            ? new(command, receipt.ResultRevision, receipt.ResultSourceTableRevision, receipt.ResultTargetTableRevision) : null;
    }
}
