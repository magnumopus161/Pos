using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_table_reservations")]
internal sealed class LanTableReservationRow
{
    [PrimaryKey] public string ReservationId { get; set; } = "";
    [Indexed] public string ActorId { get; set; } = "";
    [Indexed] public string ShiftId { get; set; } = "";
    public string InitialTableId { get; set; } = "";
    public string InitialExpectedRevision { get; set; } = "";
    public string CurrentTableId { get; set; } = "";
    public string ResultRevision { get; set; } = "";
    public int State { get; set; } // 0 active, 1 released, 2 consumed by bill
}

/// <summary>
/// Server-owned reservation ledger for carts that do not yet have an OpenBill. Reservation ownership
/// is persisted on the table row and every mutation is CAS + actor/shift scoped in one transaction.
/// </summary>
public sealed class SqliteLanTableReservationStore : ILanTableReservationStore
{
    private readonly SQLiteAsyncConnection _db;
    private bool _ready;

    public SqliteLanTableReservationStore(string databasePath)
    {
        _db = new SQLiteAsyncConnection(databasePath,
            SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<DiningAreaRow>();
        await _db.CreateTableAsync<DiningTableRow>();
        await SqliteDiningTableStore.PrepareReservationColumnsAsync(_db);
        await _db.CreateTableAsync<LanTableReservationRow>();
        await SqliteLanWorkspaceStore.PrepareAsync(_db);
        _ready = true;
    }

    public async Task<LanTableReservationResult> ReserveAsync(
        LanReserveTableCommand command, string actorId, string shiftId)
    {
        await ReadyAsync();
        if (!Valid(command.ReservationId, command.TableId, command.ExpectedTableRevision, actorId, shiftId))
            return new(LanTableReservationOutcome.Invalid);

        LanTableReservationResult result = new(LanTableReservationOutcome.Missing);
        await _db.RunInTransactionAsync(db =>
        {
            var key = command.ReservationId.ToString("D");
            var ledger = db.Find<LanTableReservationRow>(key);
            if (ledger is not null)
            {
                if (ledger.ActorId != actorId || ledger.ShiftId != shiftId ||
                    ledger.InitialTableId != command.TableId || ledger.InitialExpectedRevision != command.ExpectedTableRevision)
                { result = new(LanTableReservationOutcome.Invalid); return; }
                var replayTable = db.Find<DiningTableRow>(ledger.CurrentTableId);
                result = replayTable is not null && ledger.State == 0 && Owns(replayTable, command.ReservationId, actorId, shiftId)
                    ? Current(replayTable, LanTableReservationOutcome.Replayed)
                    : new(LanTableReservationOutcome.Conflict, ledger.CurrentTableId, ledger.ResultRevision,
                        ledger.State == 1 ? DiningTableStatus.Available : DiningTableStatus.Occupied,
                        command.ReservationId);
                return;
            }
            var existingActive = db.Table<LanTableReservationRow>()
                .FirstOrDefault(row => row.ActorId == actorId && row.ShiftId == shiftId && row.State == 0);
            if (existingActive is not null)
            {
                var existingTable = db.Find<DiningTableRow>(existingActive.CurrentTableId);
                result = existingTable is null
                    ? new(LanTableReservationOutcome.Conflict)
                    : Current(existingTable, LanTableReservationOutcome.Conflict);
                return;
            }
            var table = db.Find<DiningTableRow>(command.TableId);
            if (table is null || table.IsArchived) return;
            if (table.UpdatedAt != command.ExpectedTableRevision ||
                table.Status != (int)DiningTableStatus.Available ||
                !string.IsNullOrWhiteSpace(table.CurrentOrderCode) ||
                !string.IsNullOrWhiteSpace(table.ReservationId) ||
                db.Find<DiningAreaRow>(table.AreaId) is not { IsArchived: false })
            {
                result = Current(table, LanTableReservationOutcome.Conflict);
                return;
            }
            Bind(table, command.ReservationId, actorId, shiftId, DiningTableStatus.Occupied);
            db.Update(table);
            db.Insert(new LanTableReservationRow
            {
                ReservationId = key, ActorId = actorId, ShiftId = shiftId,
                InitialTableId = command.TableId, InitialExpectedRevision = command.ExpectedTableRevision,
                CurrentTableId = table.Id, ResultRevision = table.UpdatedAt, State = 0
            });
            SqliteLanWorkspaceStore.Append(db, "table", table.Id, table.UpdatedAt, "table.reserved");
            result = Current(table, LanTableReservationOutcome.Applied);
        });
        return result;
    }

    public async Task<LanTableReservationResult> MoveAsync(
        LanMoveTableReservationCommand command, string actorId, string shiftId)
    {
        await ReadyAsync();
        if (!Valid(command.ReservationId, command.SourceTableId, command.ExpectedSourceRevision, actorId, shiftId) ||
            string.IsNullOrWhiteSpace(command.TargetTableId) || command.TargetTableId.Length > 128 ||
            string.IsNullOrWhiteSpace(command.ExpectedTargetRevision) || command.ExpectedTargetRevision.Length > 64 ||
            command.SourceTableId == command.TargetTableId)
            return new(LanTableReservationOutcome.Invalid);

        LanTableReservationResult result = new(LanTableReservationOutcome.Missing);
        await _db.RunInTransactionAsync(db =>
        {
            var source = db.Find<DiningTableRow>(command.SourceTableId);
            var target = db.Find<DiningTableRow>(command.TargetTableId);
            var ledger = db.Find<LanTableReservationRow>(command.ReservationId.ToString("D"));
            if (source is null || target is null || source.IsArchived || target.IsArchived || ledger is null) return;
            if (ledger.ActorId != actorId || ledger.ShiftId != shiftId || ledger.State != 0)
            { result = new(LanTableReservationOutcome.Conflict); return; }
            if (Owns(target, command.ReservationId, actorId, shiftId))
            {
                // Exact retry after response loss: source was already released and target owns intent.
                result = Current(target, LanTableReservationOutcome.Replayed);
                return;
            }
            if (!Owns(source, command.ReservationId, actorId, shiftId) ||
                source.UpdatedAt != command.ExpectedSourceRevision ||
                source.Status != (int)DiningTableStatus.Occupied ||
                !string.IsNullOrWhiteSpace(source.CurrentOrderCode) ||
                target.UpdatedAt != command.ExpectedTargetRevision ||
                target.Status != (int)DiningTableStatus.Available ||
                !string.IsNullOrWhiteSpace(target.CurrentOrderCode) ||
                !string.IsNullOrWhiteSpace(target.ReservationId) ||
                db.Find<DiningAreaRow>(target.AreaId) is not { IsArchived: false })
            {
                result = Current(source, LanTableReservationOutcome.Conflict);
                return;
            }
            Clear(source, DiningTableStatus.Available);
            Bind(target, command.ReservationId, actorId, shiftId, DiningTableStatus.Occupied);
            db.Update(source);
            db.Update(target);
            ledger.CurrentTableId = target.Id;
            ledger.ResultRevision = target.UpdatedAt;
            db.Update(ledger);
            SqliteLanWorkspaceStore.Append(db, "table", source.Id, source.UpdatedAt, "table.reservation_released");
            SqliteLanWorkspaceStore.Append(db, "table", target.Id, target.UpdatedAt, "table.reserved");
            result = Current(target, LanTableReservationOutcome.Applied);
        });
        return result;
    }

    public async Task<LanTableReservationResult> ReleaseAsync(
        LanReleaseTableReservationCommand command, string actorId, string shiftId)
    {
        await ReadyAsync();
        if (!Valid(command.ReservationId, command.TableId, command.ExpectedTableRevision, actorId, shiftId))
            return new(LanTableReservationOutcome.Invalid);

        LanTableReservationResult result = new(LanTableReservationOutcome.Missing);
        await _db.RunInTransactionAsync(db =>
        {
            var table = db.Find<DiningTableRow>(command.TableId);
            var ledger = db.Find<LanTableReservationRow>(command.ReservationId.ToString("D"));
            if (table is null || table.IsArchived || ledger is null) return;
            if (ledger.ActorId != actorId || ledger.ShiftId != shiftId || ledger.CurrentTableId != command.TableId)
            { result = Current(table, LanTableReservationOutcome.Conflict); return; }
            if (ledger.State == 1)
            {
                result = new(LanTableReservationOutcome.Replayed, ledger.CurrentTableId, ledger.ResultRevision,
                    DiningTableStatus.Available, command.ReservationId);
                return;
            }
            if (ledger.State != 0)
            { result = Current(table, LanTableReservationOutcome.Conflict); return; }
            if (!Owns(table, command.ReservationId, actorId, shiftId) ||
                table.UpdatedAt != command.ExpectedTableRevision ||
                table.Status != (int)DiningTableStatus.Occupied ||
                !string.IsNullOrWhiteSpace(table.CurrentOrderCode))
            {
                result = Current(table, LanTableReservationOutcome.Conflict);
                return;
            }
            Clear(table, DiningTableStatus.Available);
            db.Update(table);
            ledger.State = 1;
            ledger.ResultRevision = table.UpdatedAt;
            db.Update(ledger);
            SqliteLanWorkspaceStore.Append(db, "table", table.Id, table.UpdatedAt, "table.reservation_released");
            result = Current(table, LanTableReservationOutcome.Applied);
        });
        return result;
    }

    public async Task<LanTableReservationResult?> FindAsync(Guid reservationId, string actorId, string shiftId)
    {
        await ReadyAsync();
        if (reservationId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        var id = reservationId.ToString("D");
        var ledger = await _db.FindAsync<LanTableReservationRow>(id);
        if (ledger is null || ledger.ActorId != actorId || ledger.ShiftId != shiftId || ledger.State == 2) return null;
        if (ledger.State == 1)
            return new(LanTableReservationOutcome.Replayed, ledger.CurrentTableId, ledger.ResultRevision,
                DiningTableStatus.Available, reservationId);
        var table = await _db.FindAsync<DiningTableRow>(ledger.CurrentTableId);
        return table is not null && Owns(table, reservationId, actorId, shiftId)
            ? Current(table, LanTableReservationOutcome.Replayed) : null;
    }

    public async Task<LanTableReservationResult?> FindCurrentAsync(string actorId, string shiftId)
    {
        await ReadyAsync();
        if (string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        var ledgers = await _db.Table<LanTableReservationRow>()
            .Where(row => row.ActorId == actorId && row.ShiftId == shiftId && row.State == 0).ToListAsync();
        var ledger = ledgers.SingleOrDefault();
        if (ledger is null) return null;
        var table = await _db.FindAsync<DiningTableRow>(ledger.CurrentTableId);
        return table is not null && table.ReservationId == ledger.ReservationId &&
            table.ReservationActorId == actorId && table.ReservationShiftId == shiftId
            ? Current(table, LanTableReservationOutcome.Replayed) : null;
    }

    private static bool Valid(Guid reservationId, string tableId, string revision, string actorId, string shiftId) =>
        reservationId != Guid.Empty && !string.IsNullOrWhiteSpace(tableId) && tableId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(revision) && revision.Length <= 64 &&
        !string.IsNullOrWhiteSpace(actorId) && !string.IsNullOrWhiteSpace(shiftId);

    private static bool Owns(DiningTableRow row, Guid id, string actor, string shift) =>
        row.ReservationId == id.ToString("D") && row.ReservationActorId == actor && row.ReservationShiftId == shift;

    private static void Bind(DiningTableRow row, Guid id, string actor, string shift, DiningTableStatus status)
    {
        row.Status = (int)status;
        row.ReservationId = id.ToString("D");
        row.ReservationActorId = actor;
        row.ReservationShiftId = shift;
        row.UpdatedAt = SqliteDiningTableStore.NextRevision(row.UpdatedAt).ToString("O");
    }

    private static void Clear(DiningTableRow row, DiningTableStatus status)
    {
        row.Status = (int)status;
        row.ReservationId = null;
        row.ReservationActorId = null;
        row.ReservationShiftId = null;
        row.UpdatedAt = SqliteDiningTableStore.NextRevision(row.UpdatedAt).ToString("O");
    }

    private static LanTableReservationResult Current(DiningTableRow row, LanTableReservationOutcome outcome) =>
        new(outcome, row.Id, row.UpdatedAt, (DiningTableStatus)row.Status,
            Guid.TryParse(row.ReservationId, out var reservationId) ? reservationId : null);
}
