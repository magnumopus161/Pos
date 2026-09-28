using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

// Probe-only ledger; this type is not registered in the MAUI composition root.
[Table("lan_table_commands")]
internal sealed class LanTableCommandRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string TableId { get; set; } = "";
    public string ExpectedRevision { get; set; } = "";
    public string ResultRevision { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string CommittedAt { get; set; } = "";
}

/// <summary>
/// One narrow command with a transactionally committed replay receipt. Never accepts order
/// codes or arbitrary table states. A retained code is cleared only when the committed
/// paid order's immutable snapshot identifies this table in the same SQLite transaction.
/// </summary>
public sealed class SqliteLanTableCommandStore(string databasePath) : ILanTableCommandStore
{
    private readonly SQLiteAsyncConnection _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    public async Task<LanCleanTableResult> MarkCleanAsync(LanCleanTableCommand command, string actorId, string shiftId)
    {
        if (command is null || command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(command.TableId) ||
            command.TableId.Length > 128 || string.IsNullOrWhiteSpace(command.ExpectedRevision) || command.ExpectedRevision.Length > 64 ||
            string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanCommandOutcome.Invalid);
        await _db.CreateTableAsync<LanTableCommandRow>();
        await _db.CreateTableAsync<DiningTableAuditEventRow>();
        // The table store creates dining_tables during normal bootstrap; never create a second
        // empty authority just to execute a command against an uninitialized database.
        var result = new LanCleanTableResult(LanCommandOutcome.Missing);
        await _db.RunInTransactionAsync(db =>
        {
            var id = command.CommandId.ToString("N");
            var prior = db.Find<LanTableCommandRow>(id);
            if (prior is not null)
            {
                result = prior.ActorId == actorId && prior.ShiftId == shiftId && prior.TableId == command.TableId &&
                    prior.ExpectedRevision == command.ExpectedRevision
                    ? new(LanCommandOutcome.Replayed, prior.ResultRevision)
                    : new(LanCommandOutcome.Invalid);
                return;
            }
            var table = db.Find<DiningTableRow>(command.TableId);
            if (table is null || table.IsArchived) { result = new(LanCommandOutcome.Missing); return; }
            if (table.UpdatedAt != command.ExpectedRevision ||
                (DiningTableStatus)table.Status != DiningTableStatus.NeedsCleaning ||
                !CanClearOrderCode(db, table))
            {
                result = new(LanCommandOutcome.Conflict, table.UpdatedAt);
                return;
            }
            var now = DateTimeOffset.UtcNow;
            if (DateTimeOffset.TryParse(table.UpdatedAt, out var previous) && now <= previous)
                now = previous.ToUniversalTime().AddTicks(1);
            var clearedOrderCode = table.CurrentOrderCode;
            table.Status = (int)DiningTableStatus.Available;
            table.CurrentOrderCode = null;
            table.UpdatedAt = now.ToString("O");
            db.Update(table);
            // Use the command ID as the audit ID: a replay reads the ledger above and
            // cannot create a second status change or a duplicate audit entry.
            db.Insert(new DiningTableAuditEventRow
            {
                Id = id, Action = (int)DiningTableAuditAction.StatusChanged,
                OccurredAt = table.UpdatedAt, ActorId = actorId, WorkSessionId = shiftId,
                SourceTableId = table.Id, SourceOrderCode = clearedOrderCode,
                Details = "LAN mark-clean: NeedsCleaning -> Available"
            });
            db.Insert(new LanTableCommandRow
            {
                Id = id, ActorId = actorId, ShiftId = shiftId, TableId = command.TableId,
                ExpectedRevision = command.ExpectedRevision, ResultRevision = table.UpdatedAt,
                CommittedAt = now.ToString("O")
            });
            result = new(LanCommandOutcome.Applied, table.UpdatedAt);
        });
        return result;
    }

    public async Task<LanCleanTableReceipt?> FindCommittedAsync(Guid commandId, string actorId, string shiftId)
    {
        if (commandId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        // A lookup must not create a ledger on an uninitialized profile or expose another
        // user's/shift's intent. Query the receipt, never infer success from table status.
        if (await _db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='lan_table_commands'") == 0)
            return null;
        var row = await _db.FindAsync<LanTableCommandRow>(commandId.ToString("N"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId
            ? new(new LanCleanTableCommand(commandId, row.TableId, row.ExpectedRevision), row.ResultRevision)
            : null;
    }

    private static bool CanClearOrderCode(SQLiteConnection db, DiningTableRow table)
    {
        if (string.IsNullOrWhiteSpace(table.CurrentOrderCode)) return true;
        // An absent or malformed paid order is not evidence that the table is safe to reuse.
        if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='orders'") == 0)
            return false;
        if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='open_bills'") != 0 &&
            db.Table<OpenBillRow>().Any(bill => bill.OrderCode == table.CurrentOrderCode &&
                (bill.State == (int)OpenBillState.Open || bill.State == (int)OpenBillState.PaymentInProgress)))
            return false;
        if (db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='payment_sessions'") != 0 &&
            db.Table<PaymentSessionRow>().Any(session => session.OrderCode == table.CurrentOrderCode &&
                session.Status != (int)PaymentSessionStatus.Paid))
            return false;
        var order = db.Find<OrderRow>(table.CurrentOrderCode);
        if (order is null || order.Status != (int)OrderStatus.Paid ||
            string.IsNullOrWhiteSpace(order.DiningTableSnapshotJson)) return false;
        try
        {
            return JsonSerializer.Deserialize<DiningTableSnapshot>(order.DiningTableSnapshotJson)?.TableId == table.Id;
        }
        catch (JsonException) { return false; }
    }
}
