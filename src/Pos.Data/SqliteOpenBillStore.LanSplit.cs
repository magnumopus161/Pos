using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_bill_split_commands")]
internal sealed class LanBillSplitRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string CommandJson { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string TargetBillId { get; set; } = "";
    public string TargetOrderCode { get; set; } = "";
    public int SourceRevision { get; set; }
    public string SourceTableRevision { get; set; } = "";
    public string TargetTableRevision { get; set; } = "";
}

public sealed partial class SqliteOpenBillStore : ILanBillSplitStore
{
    private static bool ValidSplit(LanSplitBillCommand? c) => c is not null && c.CommandId != Guid.Empty &&
        c.ExpectedSourceRevision > 0 && BoundedTransferId(c.SourceBillId) &&
        BoundedTransferId(c.SourceTableId) && BoundedTransferId(c.TargetTableId) && c.SourceTableId != c.TargetTableId &&
        BoundedTransferRevision(c.ExpectedSourceTableRevision) && BoundedTransferRevision(c.ExpectedTargetTableRevision) &&
        c.Lines is { Count: > 0 and <= 1000 } && c.Lines.All(l => l is not null && l.LineIndex is >= 0 and < 1000 &&
            l.Quantity is > 0 and <= 100 && l.ExpectedLineFingerprint is { Length: 64 } && l.ExpectedLineFingerprint.All(Uri.IsHexDigit)) &&
        c.Lines.Select(l => l.LineIndex).Distinct().Count() == c.Lines.Count;

    public async Task<LanSplitBillResult> SplitBillAsync(LanSplitBillCommand command, string actorId, string shiftId)
    {
        if (!ValidSplit(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillSplitRow>();
        var json = JsonSerializer.Serialize(command);
        LanSplitBillResult result = new(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(db =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = db.Find<LanBillSplitRow>(key);
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId && receipt.CommandJson == json
                    ? new(LanBillEditOutcome.Replayed, receipt.SourceRevision,
                        TargetBill: new(receipt.TargetBillId, receipt.TargetOrderCode, 1, OpenBillState.Open))
                    : new(LanBillEditOutcome.Invalid);
                return;
            }
            var row = db.Find<OpenBillRow>(command.SourceBillId);
            var sourceTable = db.Find<DiningTableRow>(command.SourceTableId);
            var targetTable = db.Find<DiningTableRow>(command.TargetTableId);
            result = new(LanBillEditOutcome.Conflict, row?.Revision,
                row is null ? null : new(row.Id, row.OrderCode, row.Revision, (OpenBillState)row.State),
                SourceTable: TransferTableSummary(sourceTable), TargetTable: TransferTableSummary(targetTable));
            if (row is null) { result = result with { Outcome = LanBillEditOutcome.Missing }; return; }
            if (row.State != (int)OpenBillState.Open || row.Revision != command.ExpectedSourceRevision ||
                sourceTable is null || targetTable is null || sourceTable.UpdatedAt != command.ExpectedSourceTableRevision ||
                targetTable.UpdatedAt != command.ExpectedTargetTableRevision || !NoTransferReservation(sourceTable) ||
                !NoTransferReservation(targetTable) || targetTable.IsArchived || targetTable.Status != (int)DiningTableStatus.Available ||
                !string.IsNullOrWhiteSpace(targetTable.CurrentOrderCode) || db.Find<OrderRow>(row.OrderCode) is not null ||
                db.Table<PaymentSessionRow>().Any(p => p.OrderCode == row.OrderCode)) return;
            var area = db.Find<DiningAreaRow>(targetTable.AreaId);
            if (area is null || area.IsArchived) return;
            var original = FromRow(row);
            var snapshot = JsonSerializer.Deserialize<OpenBillCartSnapshot>(original.CartJson)!;
            if (!PortableMerge(snapshot) || snapshot.Table?.TableId != command.SourceTableId ||
                !TableStillOwned(db, snapshot.Table, row.OrderCode) || snapshot.Lines.Count > 1000) return;
            var quantities = command.Lines.ToDictionary(l => l.LineIndex);
            foreach (var selection in command.Lines)
                if (selection.LineIndex >= snapshot.Lines.Count || selection.Quantity > snapshot.Lines[selection.LineIndex].Quantity ||
                    selection.ExpectedLineFingerprint != LanBillLine.Fingerprint(snapshot.Lines[selection.LineIndex])) return;
            // Clone serialized lines rather than the legacy split copier, preserving every price/provenance field.
            static CartLine Clone(CartLine line, int quantity)
            {
                var copy = JsonSerializer.Deserialize<CartLine>(JsonSerializer.Serialize(line))!;
                copy.Quantity = quantity;
                return copy;
            }
            var remaining = new List<CartLine>(); var moved = new List<CartLine>();
            for (var i = 0; i < snapshot.Lines.Count; i++)
            {
                var line = snapshot.Lines[i];
                var quantity = quantities.TryGetValue(i, out var selected) ? selected.Quantity : 0;
                if (quantity > 0) moved.Add(Clone(line, quantity));
                if (line.Quantity > quantity) remaining.Add(Clone(line, line.Quantity - quantity));
            }
            if (remaining.Count == 0 || moved.Count == 0) return;
            var targetId = "LAN-SPLIT-" + command.CommandId.ToString("N");
            var targetCode = targetId.ToUpperInvariant();
            if (db.Find<OpenBillRow>(targetId) is not null || db.Find<OrderRow>(targetCode) is not null ||
                db.Table<PaymentSessionRow>().Any(p => p.OrderCode == targetCode)) return;
            var source = original with { Revision = checked(row.Revision + 1),
                CartJson = JsonSerializer.Serialize(snapshot with { Lines = remaining }) };
            var target = new OpenBill(targetId, targetCode, JsonSerializer.Serialize(snapshot with { Lines = moved,
                Table = new(targetTable.Id, targetTable.Name, area.Id, area.Name) }), 1);
            if (source.RestoreCart().Total + target.RestoreCart().Total != original.RestoreCart().Total) return;
            KitchenBillRouting.Split(db, original, target, actorId, shiftId);
            SyncTable(db, null, target.RestoreCart().DiningTable, target.OrderCode);
            sourceTable.UpdatedAt = SqliteDiningTableStore.NextRevision(sourceTable.UpdatedAt).ToString("O");
            db.Update(sourceTable);
            SqliteLanWorkspaceStore.Append(db, "table", sourceTable.Id, sourceTable.UpdatedAt, "table.status_changed");
            db.Update(ToRow(source)); db.Insert(ToRow(target));
            WriteAudit(db, source, actorId, shiftId, "split"); WriteAudit(db, target, actorId, shiftId, "split");
            WriteOperation(db, DiningTableAuditAction.Split, original, target, actorId, shiftId);
            targetTable = db.Find<DiningTableRow>(targetTable.Id)!;
            db.Insert(new LanBillSplitRow { CommandId = key, CommandJson = json, ActorId = actorId, ShiftId = shiftId,
                TargetBillId = targetId, TargetOrderCode = targetCode, SourceRevision = source.Revision,
                SourceTableRevision = sourceTable.UpdatedAt!, TargetTableRevision = targetTable.UpdatedAt! });
            result = new(LanBillEditOutcome.Applied, source.Revision,
                new(source.Id, source.OrderCode, source.Revision, source.State), new(target.Id, target.OrderCode, target.Revision, target.State),
                TransferTableSummary(sourceTable), TransferTableSummary(targetTable));
        });
        return result;
    }

    public async Task<LanSplitBillReceipt?> FindSplitBillReceiptAsync(LanSplitBillCommand command, string actorId, string shiftId)
    {
        if (!ValidSplit(command) || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync(); await _db.CreateTableAsync<LanBillSplitRow>();
        var row = await _db.FindAsync<LanBillSplitRow>(command.CommandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId && row.CommandJson == JsonSerializer.Serialize(command)
            ? new(command, row.TargetBillId, row.TargetOrderCode, row.SourceRevision, 1, row.SourceTableRevision, row.TargetTableRevision) : null;
    }
}
