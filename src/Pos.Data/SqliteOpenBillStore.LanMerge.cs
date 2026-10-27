using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_bill_merge_commands")]
internal sealed class LanBillMergeRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public int SourceRevision { get; set; }
    public int TargetRevision { get; set; }
    public string SourceTableRevision { get; set; } = "";
    public string TargetTableRevision { get; set; } = "";
}

public sealed partial class SqliteOpenBillStore : ILanBillMergeStore
{
    private static bool ValidMerge(LanMergeBillCommand? c) => c is not null && c.CommandId != Guid.Empty &&
        c.ExpectedSourceRevision > 0 && c.ExpectedTargetRevision > 0 &&
        BoundedTransferId(c.SourceBillId) && BoundedTransferId(c.TargetBillId) && c.SourceBillId != c.TargetBillId &&
        BoundedTransferId(c.SourceTableId) && BoundedTransferId(c.TargetTableId) && c.SourceTableId != c.TargetTableId &&
        BoundedTransferRevision(c.ExpectedSourceTableRevision) && BoundedTransferRevision(c.ExpectedTargetTableRevision);

    private static bool PortableMerge(OpenBillCartSnapshot s) => s.Reservation is null && s.Adjustments.Count == 0 &&
        (s.AppliedPrices?.Count ?? 0) == 0 && (s.AppliedServiceCharges?.Count ?? 0) == 0;

    public async Task<LanMergeBillResult> MergeBillAsync(LanMergeBillCommand command, string actorId, string shiftId)
    {
        if (!ValidMerge(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillMergeRow>();
        var json = JsonSerializer.Serialize(command);
        LanMergeBillResult result = new(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(db =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = db.Find<LanBillMergeRow>(key);
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == json
                    ? new(LanBillEditOutcome.Replayed, receipt.TargetRevision) : new(LanBillEditOutcome.Invalid);
                return;
            }
            var sourceRow = db.Find<OpenBillRow>(command.SourceBillId);
            var targetRow = db.Find<OpenBillRow>(command.TargetBillId);
            var sourceTable = db.Find<DiningTableRow>(command.SourceTableId);
            var targetTable = db.Find<DiningTableRow>(command.TargetTableId);
            result = new(LanBillEditOutcome.Conflict, targetRow?.Revision,
                sourceRow is null ? null : new(sourceRow.Id, sourceRow.OrderCode, sourceRow.Revision, (OpenBillState)sourceRow.State),
                targetRow is null ? null : new(targetRow.Id, targetRow.OrderCode, targetRow.Revision, (OpenBillState)targetRow.State),
                TransferTableSummary(sourceTable), TransferTableSummary(targetTable));
            if (sourceRow is null || targetRow is null) { result = result with { Outcome = LanBillEditOutcome.Missing }; return; }
            if (sourceRow.Revision != command.ExpectedSourceRevision || targetRow.Revision != command.ExpectedTargetRevision ||
                sourceRow.State != (int)OpenBillState.Open || targetRow.State != (int)OpenBillState.Open ||
                sourceRow.OrderCode == targetRow.OrderCode || sourceTable is null || targetTable is null ||
                sourceTable.UpdatedAt != command.ExpectedSourceTableRevision || targetTable.UpdatedAt != command.ExpectedTargetTableRevision ||
                !NoTransferReservation(sourceTable) || !NoTransferReservation(targetTable) ||
                db.Find<OrderRow>(sourceRow.OrderCode) is not null || db.Find<OrderRow>(targetRow.OrderCode) is not null ||
                db.Table<PaymentSessionRow>().Any(p => p.OrderCode == sourceRow.OrderCode || p.OrderCode == targetRow.OrderCode)) return;
            var source = FromRow(sourceRow);
            var target = FromRow(targetRow);
            var sourceSnapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(source.CartJson)!;
            var targetSnapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(target.CartJson)!;
            if (sourceSnapshot.Table?.TableId != command.SourceTableId || targetSnapshot.Table?.TableId != command.TargetTableId ||
                !TableStillOwned(db, sourceSnapshot.Table, source.OrderCode) || !TableStillOwned(db, targetSnapshot.Table, target.OrderCode) ||
                !PortableMerge(sourceSnapshot) || !PortableMerge(targetSnapshot) ||
                sourceSnapshot.Lines.Count == 0 || targetSnapshot.Lines.Count == 0 ||
                (long)sourceSnapshot.Lines.Count + targetSnapshot.Lines.Count > 1000 || sourceSnapshot.VatRate != targetSnapshot.VatRate || sourceSnapshot.VatMode != targetSnapshot.VatMode ||
                sourceSnapshot.Source != targetSnapshot.Source || sourceSnapshot.SalesChannel != targetSnapshot.SalesChannel ||
                sourceSnapshot.BranchId != targetSnapshot.BranchId ||
                JsonSerializer.Serialize(sourceSnapshot.Customer) != JsonSerializer.Serialize(targetSnapshot.Customer)) return;
            // Append exact lines, including pricing/options/notes/preparation provenance. Never use
            // BillOperations.Merge's lossy line copier or reprice from client/catalogue values.
            var mergedSnapshot = targetSnapshot with { Lines = targetSnapshot.Lines.Concat(sourceSnapshot.Lines).ToArray() };
            var updated = target with { Revision = checked(target.Revision + 1), CartJson = JsonSerializer.Serialize(mergedSnapshot) };
            // Refuse any rounding/clamping drift instead of silently changing combined money.
            if (updated.RestoreCart().Total != target.RestoreCart().Total + source.RestoreCart().Total) return;
            var closed = source with { State = OpenBillState.Merged, Revision = checked(source.Revision + 1) };
            KitchenBillRouting.Merge(db, updated, [source], actorId, shiftId);
            SyncTable(db, sourceSnapshot.Table, null, source.OrderCode);
            // Target retains ownership but advances revision so every observed table writer conflicts.
            targetTable.UpdatedAt = SqliteDiningTableStore.NextRevision(targetTable.UpdatedAt).ToString("O");
            db.Update(targetTable);
            SqliteLanWorkspaceStore.Append(db, "table", targetTable.Id, targetTable.UpdatedAt, "table.status_changed");
            db.Update(ToRow(closed));
            db.Update(ToRow(updated));
            WriteAudit(db, closed, actorId, shiftId, "merged");
            WriteAudit(db, updated, actorId, shiftId, "merged");
            WriteOperation(db, DiningTableAuditAction.Merged, source, updated, actorId, shiftId);
            sourceTable = db.Find<DiningTableRow>(sourceTable.Id)!;
            db.Insert(new LanBillMergeRow { CommandId = key, CommandJson = json, ActorId = actorId, ShiftId = shiftId,
                SourceRevision = closed.Revision, TargetRevision = updated.Revision,
                SourceTableRevision = sourceTable.UpdatedAt!, TargetTableRevision = targetTable.UpdatedAt! });
            result = new(LanBillEditOutcome.Applied, updated.Revision,
                new(closed.Id, closed.OrderCode, closed.Revision, closed.State),
                new(updated.Id, updated.OrderCode, updated.Revision, updated.State),
                TransferTableSummary(sourceTable), TransferTableSummary(targetTable));
        });
        return result;
    }

    public async Task<LanMergeBillReceipt?> FindMergeBillReceiptAsync(LanMergeBillCommand command, string actorId, string shiftId)
    {
        if (!ValidMerge(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillMergeRow>();
        var row = await _db.FindAsync<LanBillMergeRow>(command.CommandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId && row.CommandJson == JsonSerializer.Serialize(command)
            ? new(command, row.SourceRevision, row.TargetRevision, row.SourceTableRevision, row.TargetTableRevision) : null;
    }
}
