using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_bill_final_line_void_commands")]
internal sealed class LanFinalLineVoidRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public int ResultRevision { get; set; }
    public string ResultTableRevision { get; set; } = "";
}

public sealed partial class SqliteOpenBillStore : ILanVoidFinalLineStore
{
    private static bool ValidFinalLineVoid(LanVoidFinalLineCommand? command) =>
        command is not null && command.CommandId != Guid.Empty && command.ExpectedRevision > 0 &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(command.TableId) && command.TableId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(command.ExpectedTableRevision) && command.ExpectedTableRevision.Length <= 64 &&
        command.ExpectedLineFingerprint is { Length: 64 } && command.ExpectedLineFingerprint.All(Uri.IsHexDigit);

    public async Task<LanVoidFinalLineResult> VoidFinalLineAsync(LanVoidFinalLineCommand command, string actorId, string shiftId)
    {
        if (!ValidFinalLineVoid(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanFinalLineVoidRow>();
        var json = System.Text.Json.JsonSerializer.Serialize(command);
        LanVoidFinalLineResult result = new(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanFinalLineVoidRow>(key);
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
            var location = cart.DiningTable;
            var table = location is null ? null : connection.Find<DiningTableRow>(location.TableId);
            result = new(LanBillEditOutcome.Conflict, row.Revision,
                new(row.Id, row.OrderCode, row.Revision, (OpenBillState)row.State),
                table is null ? null : new(table.Id, table.AreaId, table.Name,
                    (DiningTableStatus)table.Status, table.Seats, table.UpdatedAt));
            if (row.Revision != command.ExpectedRevision || row.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(row.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(payment => payment.OrderCode == row.OrderCode) ||
                connection.Table<KitchenTicketRow>().Any(ticket => ticket.OrderCode == row.OrderCode) ||
                location is null || table is null || location.TableId != command.TableId ||
                table.UpdatedAt != command.ExpectedTableRevision || !TableStillOwned(connection, location, row.OrderCode) ||
                !string.IsNullOrEmpty(table.ReservationId) || !string.IsNullOrEmpty(table.ReservationActorId) ||
                !string.IsNullOrEmpty(table.ReservationShiftId) || cart.Reservation is not null || cart.Lines.Count != 1 ||
                cart.Adjustments.Count != 0 || cart.AppliedPrices.Count != 0 ||
                cart.AppliedServiceCharges.Count != 0 || cart.PriceOverrides.Count != 0) return;
            var line = cart.Lines[0];
            if (!IsLanLineNoteSafe(line) || LanBillLine.Fingerprint(line) != command.ExpectedLineFingerprint) return;
            // Keep the captured line as historical void evidence, never serialize an empty sale.
            var updated = bill with { State = OpenBillState.Voided, Revision = checked(row.Revision + 1) };
            SyncTable(connection, location, null, row.OrderCode);
            connection.Update(ToRow(updated));
            WriteAudit(connection, updated, actorId, shiftId, "final_line_voided");
            SqliteLanWorkspaceStore.Append(connection, "bill", updated.Id,
                updated.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture), "bill.voided");
            var released = connection.Find<DiningTableRow>(table.Id)!;
            connection.Insert(new DiningTableAuditEventRow { Id = Guid.NewGuid().ToString("N"),
                Action = (int)DiningTableAuditAction.StatusChanged, OccurredAt = DateTimeOffset.UtcNow.ToString("O"),
                ActorId = actorId, WorkSessionId = shiftId, SourceTableId = table.Id, SourceOrderCode = row.OrderCode,
                Details = System.Text.Json.JsonSerializer.Serialize(new { CommandId = command.CommandId,
                    Reason = "final_line_voided", Before = DiningTableStatus.Occupied, After = DiningTableStatus.Available }) });
            connection.Insert(new LanFinalLineVoidRow { CommandId = key, CommandJson = json,
                ActorId = actorId, ShiftId = shiftId, ResultRevision = updated.Revision,
                ResultTableRevision = released.UpdatedAt! });
            result = new(LanBillEditOutcome.Applied, updated.Revision,
                new(updated.Id, updated.OrderCode, updated.Revision, updated.State),
                new(released.Id, released.AreaId, released.Name, (DiningTableStatus)released.Status,
                    released.Seats, released.UpdatedAt));
        });
        return result;
    }

    public async Task<LanVoidFinalLineReceipt?> FindVoidFinalLineReceiptAsync(
        LanVoidFinalLineCommand command, string actorId, string shiftId)
    {
        if (!ValidFinalLineVoid(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanFinalLineVoidRow>();
        var receipt = await _db.FindAsync<LanFinalLineVoidRow>(command.CommandId.ToString("D"));
        return receipt is not null && receipt.ActorId == actorId && receipt.ShiftId == shiftId &&
            receipt.CommandJson == System.Text.Json.JsonSerializer.Serialize(command)
            ? new(command, receipt.ResultRevision, receipt.ResultTableRevision) : null;
    }
}
