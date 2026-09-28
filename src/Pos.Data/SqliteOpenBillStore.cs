using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("open_bills")]
internal sealed class OpenBillRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string OrderCode { get; set; } = "";
    public string CartJson { get; set; } = "";
    public int Revision { get; set; }
    public int State { get; set; }
}

[Table("open_bill_audit")]
internal sealed class OpenBillAuditRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string BillId { get; set; } = "";
    public int Revision { get; set; }
    public int State { get; set; }
    public string ActorId { get; set; } = "";
    public string? WorkSessionId { get; set; }
    public string OccurredAt { get; set; } = "";
}

[Table("lan_bill_quantity_commands")]
internal sealed class LanBillQuantityRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ExpectedRevision { get; set; }
    public string ProductId { get; set; } = "";
    public int Delta { get; set; }
    public int ResultRevision { get; set; }
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
}

[Table("lan_bill_lock_commands")]
internal sealed class LanBillLockRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string BillId { get; set; } = "";
    public int ExpectedRevision { get; set; }
    public int ResultRevision { get; set; }
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
}

[Table("lan_plain_bill_create_commands")]
internal sealed class LanPlainBillCreateRow
{
    [PrimaryKey] public string CommandId { get; set; } = "";
    public string ActorId { get; set; } = "";
    public string ShiftId { get; set; } = "";
    public string TableId { get; set; } = "";
    public string ExpectedTableRevision { get; set; } = "";
    public string LinesJson { get; set; } = "";
    public string BillId { get; set; } = "";
    public string OrderCode { get; set; } = "";
    public int ResultRevision { get; set; }
}

/// <summary>Draft storage only; not wired into checkout until its payment lock is coordinated atomically.</summary>
public sealed class SqliteOpenBillStore(string databasePath) : IOpenBillStore, ILanBillLockStore, ILanBillEditStore, ILanPlainBillCreateStore
{
    private readonly SQLiteAsyncConnection _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    private async Task ReadyAsync()
    {
        await _db.CreateTableAsync<OpenBillRow>();
        await _db.CreateTableAsync<OpenBillAuditRow>();
        await SqliteLanBillEventJournal.PrepareAsync(_db);
        await _db.CreateTableAsync<PaymentSessionRow>();
        await _db.CreateTableAsync<OrderRow>();
        await _db.CreateTableAsync<DiningTableRow>();
        await _db.CreateTableAsync<DiningAreaRow>();
        await _db.CreateTableAsync<DiningTableAuditEventRow>();
        await _db.CreateTableAsync<KitchenTicketRow>();
        await _db.CreateTableAsync<KitchenBillBaselineRow>();
    }

    public async Task<LanBillEditResult> ChangeQuantityAsync(LanChangeBillQuantityCommand command, string actorId, string shiftId)
    {
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(command.BillId) ||
            command.BillId.Length > 128 || string.IsNullOrWhiteSpace(command.ProductId) ||
            command.ProductId.Length > 128 || command.ExpectedRevision < 1 ||
            command.Delta is < -100 or > 100 or 0 ||
            string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillEditOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillQuantityRow>();
        await _db.CreateTableAsync<ProductOptionAssignmentRow>();
        var result = new LanBillEditResult(LanBillEditOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanBillQuantityRow>(key);
            if (receipt is not null)
            {
                result = receipt.BillId == command.BillId && receipt.ExpectedRevision == command.ExpectedRevision &&
                    receipt.ProductId == command.ProductId && receipt.Delta == command.Delta &&
                    receipt.ActorId == actorId && receipt.ShiftId == shiftId
                    ? new(LanBillEditOutcome.Replayed, receipt.ResultRevision) : new(LanBillEditOutcome.Invalid);
                return;
            }
            var row = connection.Find<OpenBillRow>(command.BillId);
            if (row is null) { result = new(LanBillEditOutcome.Missing); return; }
            if (row.Revision != command.ExpectedRevision || row.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(row.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(payment => payment.OrderCode == row.OrderCode)) return;
            var bill = FromRow(row);
            var cart = bill.RestoreCart();
            if (!TableStillOwned(connection, cart.DiningTable, row.OrderCode)) return;
            // No remote manipulation of promotions, customer discounts, kitchen work, inventory overrides
            // or configured options until those workflows have authoritative server-side handlers.
            if (cart.Adjustments.Count != 0 || cart.AppliedPrices.Count != 0 ||
                cart.AppliedServiceCharges.Count != 0 || cart.PriceOverrides.Count != 0) return;
            var matching = cart.Lines.Where(line => line.Product.Id == command.ProductId).ToArray();
            if (matching.Length != 1) return;
            var line = matching[0];
            if (line.SelectedOptions.Count != 0 || line.IsCombo || line.InventoryOverride is not null ||
                line.OverrideUnitPrice is not null || line.ScheduledUnitPrice is not null ||
                line.PreparationStatus != PreparationLineStatus.New ||
                !string.IsNullOrEmpty(line.Note) || command.Delta > 0 &&
                (line.Quantity > 100 - command.Delta ||
                 connection.Find<ProductRow>(command.ProductId) is not { IsAvailable: true, IsArchived: false } product ||
                 product.Price != line.Product.Price ||
                 connection.Table<ProductOptionAssignmentRow>().Any(option => option.ProductId == command.ProductId))) return;
            // Capture rejects an empty cart. Treat removing its last unit as a
            // conflict rather than throwing after the remote command was accepted.
            if (line.Quantity + command.Delta < 0 ||
                line.Quantity + command.Delta == 0 && cart.Lines.Count == 1) return;
            cart.Change(line, command.Delta);
            var updated = OpenBill.Capture(row.Id, cart, row.Revision + 1);
            // Cart mutation must not detach the bill's table, identity or change financial context.
            if (updated.OrderCode != row.OrderCode || updated.State != OpenBillState.Open) return;
            connection.Update(ToRow(updated));
            WriteAudit(connection, updated, actorId, shiftId, "quantity");
            connection.Insert(new LanBillQuantityRow { CommandId = key, BillId = command.BillId,
                ExpectedRevision = command.ExpectedRevision, ProductId = command.ProductId,
                Delta = command.Delta, ResultRevision = updated.Revision, ActorId = actorId, ShiftId = shiftId });
            result = new(LanBillEditOutcome.Applied, updated.Revision);
        });
        return result;
    }

    public async Task<LanChangeBillQuantityReceipt?> FindQuantityReceiptAsync(Guid commandId, string actorId, string shiftId)
    {
        if (commandId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillQuantityRow>();
        var row = await _db.FindAsync<LanBillQuantityRow>(commandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId
            ? new(new(commandId, row.BillId, row.ExpectedRevision, row.ProductId, row.Delta), row.ResultRevision) : null;
    }

    public async Task<LanLockBillResult> LockAsync(LanLockBillCommand command, string actorId, string shiftId)
    {
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(command.BillId) ||
            command.BillId.Length > 128 || command.ExpectedRevision < 1 ||
            string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId))
            return new(LanBillLockOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLockRow>();
        var result = new LanLockBillResult(LanBillLockOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var key = command.CommandId.ToString("D");
            var receipt = connection.Find<LanBillLockRow>(key);
            if (receipt is not null)
            {
                result = receipt.BillId == command.BillId && receipt.ExpectedRevision == command.ExpectedRevision &&
                    receipt.ActorId == actorId && receipt.ShiftId == shiftId
                    ? new(LanBillLockOutcome.Replayed, receipt.ResultRevision)
                    : new(LanBillLockOutcome.Invalid);
                return;
            }
            var bill = connection.Find<OpenBillRow>(command.BillId);
            if (bill is null) { result = new(LanBillLockOutcome.Missing); return; }
            if (bill.Revision != command.ExpectedRevision || bill.State != (int)OpenBillState.Open ||
                connection.Find<OrderRow>(bill.OrderCode) is not null ||
                connection.Table<PaymentSessionRow>().Any(row => row.OrderCode == bill.OrderCode) ||
                !TableStillOwned(connection, FromRow(bill).RestoreCart().DiningTable, bill.OrderCode)) return;
            bill.State = (int)OpenBillState.PaymentInProgress;
            bill.Revision = checked(bill.Revision + 1);
            connection.Update(bill);
            WriteAudit(connection, FromRow(bill), actorId, shiftId, "lock");
            connection.Insert(new LanBillLockRow { CommandId = key, BillId = command.BillId,
                ExpectedRevision = command.ExpectedRevision, ResultRevision = bill.Revision,
                ActorId = actorId, ShiftId = shiftId });
            result = new(LanBillLockOutcome.Applied, bill.Revision);
        });
        return result;
    }

    public async Task<LanLockBillReceipt?> FindCommittedAsync(Guid commandId, string actorId, string shiftId)
    {
        if (commandId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanBillLockRow>();
        var row = await _db.FindAsync<LanBillLockRow>(commandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId
            ? new(new(commandId, row.BillId, row.ExpectedRevision), row.ResultRevision) : null;
    }

    public async Task<OpenBill?> FindAsync(string id)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<OpenBillRow>(id);
        return row is null ? null : FromRow(row);
    }

    public async Task<IReadOnlyList<OpenBill>> ActiveAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<OpenBillRow>().Where(row => row.State == (int)OpenBillState.Open
            || row.State == (int)OpenBillState.PaymentInProgress).OrderBy(row => row.OrderCode).ToListAsync();
        return rows.Select(FromRow).ToArray();
    }

    // Atomic, intentionally restricted first bill: do not expose arbitrary CartJson over LAN.
    // Host must authenticate actor, open shift, Sales/Tables entitlement on *every* request,
    // including replay, before calling this store. This method is not mounted by MAUI.
    public async Task<LanCreateBillResult> CreatePlainBillAsync(
        LanCreatePlainBillCommand command, string actorId, string shiftId)
    {
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) ||
            string.IsNullOrWhiteSpace(shiftId) || string.IsNullOrWhiteSpace(command.TableId) ||
            command.TableId.Length > 128 || string.IsNullOrWhiteSpace(command.ExpectedTableRevision) ||
            command.ExpectedTableRevision.Length > 64 || command.Lines is null or { Count: < 1 or > 32 } ||
            command.Lines.Any(line => line is null || string.IsNullOrWhiteSpace(line.ProductId) ||
                line.ProductId.Length > 128 || line.Quantity is < 1 or > 100) ||
            command.Lines.Select(line => line.ProductId).Distinct(StringComparer.Ordinal).Count() != command.Lines.Count)
            return new(LanCreateBillOutcome.Invalid);
        await ReadyAsync();
        await _db.CreateTableAsync<ProductRow>();
        await _db.CreateTableAsync<CategoryRow>();
        await _db.CreateTableAsync<ProductOptionAssignmentRow>();
        await _db.CreateTableAsync<LanPlainBillCreateRow>();
        var linesJson = System.Text.Json.JsonSerializer.Serialize(command.Lines);
        var result = new LanCreateBillResult(LanCreateBillOutcome.Conflict);
        await _db.RunInTransactionAsync(connection =>
        {
            var receipt = connection.Find<LanPlainBillCreateRow>(command.CommandId.ToString("D"));
            if (receipt is not null)
            {
                result = receipt.ActorId == actorId && receipt.ShiftId == shiftId &&
                    receipt.TableId == command.TableId &&
                    receipt.ExpectedTableRevision == command.ExpectedTableRevision && receipt.LinesJson == linesJson
                    ? new(LanCreateBillOutcome.Replayed, receipt.BillId, receipt.OrderCode, receipt.ResultRevision)
                    : new(LanCreateBillOutcome.Invalid);
                return;
            }
            var table = connection.Find<DiningTableRow>(command.TableId);
            if (table is null || table.IsArchived || table.Status != (int)DiningTableStatus.Available ||
                !string.IsNullOrEmpty(table.CurrentOrderCode) ||
                table.UpdatedAt != command.ExpectedTableRevision) return;
            var area = connection.Find<DiningAreaRow>(table.AreaId);
            if (area is null || area.IsArchived) return;
            var cart = new Cart();
            var orderCode = "LAN-" + Guid.NewGuid().ToString("N").ToUpperInvariant();
            cart.AssignOrderCode(orderCode);
            cart.AttachDiningTable(new(table.Id, table.Name, area.Id, area.Name));
            foreach (var line in command.Lines)
            {
                var product = connection.Find<ProductRow>(line.ProductId);
                if (product is null || product.IsArchived || !product.IsAvailable || product.Price < 0 ||
                    // Plain commands cannot supply configured options or determine whether
                    // a disabled/archived category is sellable. Fail closed rather than
                    // silently skipping required modifiers or selling a hidden product.
                    connection.Table<ProductOptionAssignmentRow>().Any(option => option.ProductId == line.ProductId) ||
                    product.CategoryId is { Length: > 0 } categoryId &&
                    connection.Find<CategoryRow>(categoryId) is not { IsActive: true, IsArchived: false })
                    return;
                cart.AddConfigured(new Product(product.Id, product.Name, product.Price, product.Category),
                    [], quantity: line.Quantity);
            }
            var billId = Guid.NewGuid().ToString("N");
            var bill = OpenBill.Capture(billId, cart, 1);
            // The table and bill become visible together; no unowned Occupied/no-code gap.
            table.Status = (int)DiningTableStatus.Occupied;
            table.CurrentOrderCode = orderCode;
            table.UpdatedAt = SqliteDiningTableStore.NextRevision(table.UpdatedAt).ToString("O");
            connection.Update(table);
            connection.Insert(ToRow(bill));
            WriteAudit(connection, bill, actorId, shiftId, "created");
            connection.Insert(new LanPlainBillCreateRow {
                CommandId = command.CommandId.ToString("D"), ActorId = actorId, ShiftId = shiftId,
                TableId = command.TableId, ExpectedTableRevision = command.ExpectedTableRevision,
                LinesJson = linesJson, BillId = billId, OrderCode = orderCode, ResultRevision = bill.Revision
            });
            result = new(LanCreateBillOutcome.Applied, billId, orderCode, bill.Revision);
        });
        return result;
    }

    // A missing receipt means "unknown" after a lost response, not permission to
    // create a different intent. The host must reauthorize before even this lookup.
    public async Task<LanCreateBillResult?> FindCommittedPlainBillAsync(
        LanCreatePlainBillCommand command, string actorId, string shiftId)
    {
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(actorId) ||
            string.IsNullOrWhiteSpace(shiftId) || command.Lines is null) return null;
        await ReadyAsync();
        await _db.CreateTableAsync<LanPlainBillCreateRow>();
        var row = await _db.FindAsync<LanPlainBillCreateRow>(command.CommandId.ToString("D"));
        return row is not null && row.ActorId == actorId && row.ShiftId == shiftId &&
            row.TableId == command.TableId && row.ExpectedTableRevision == command.ExpectedTableRevision &&
            row.LinesJson == System.Text.Json.JsonSerializer.Serialize(command.Lines)
            ? new(LanCreateBillOutcome.Replayed, row.BillId, row.OrderCode, row.ResultRevision) : null;
    }

    public async Task<OpenBill> SaveAsync(OpenBill bill, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        if (string.IsNullOrWhiteSpace(bill.Id) || string.IsNullOrWhiteSpace(bill.OrderCode) || bill.State != OpenBillState.Open)
            throw new InvalidOperationException("Chỉ lưu bill đang mở có mã hợp lệ.");
        _ = bill.RestoreCart();
        await ReadyAsync();
        var saved = bill with { Revision = checked(bill.Revision + 1) };
        await _db.RunInTransactionAsync(connection =>
        {
            GuardFinancial(connection, bill.OrderCode);
            var existing = connection.Find<OpenBillRow>(bill.Id);
            if (existing is null)
            {
                if (bill.Revision != 0) throw Conflict();
                connection.Insert(ToRow(saved));
            }
            else
            {
                if (existing.Revision != bill.Revision || existing.State != (int)OpenBillState.Open
                    || existing.OrderCode != bill.OrderCode) throw Conflict();
                var priorTable = FromRow(existing).RestoreCart().DiningTable;
                if (!TableStillOwned(connection, priorTable, existing.OrderCode)) throw Conflict();
                connection.Update(ToRow(saved));
            }
            SyncTable(connection, existing is null ? null : FromRow(existing).RestoreCart().DiningTable,
                saved.RestoreCart().DiningTable, saved.OrderCode);
            WriteAudit(connection, saved, actorId, workSessionId);
        });
        return saved;
    }

    public async Task<OpenBill> TransitionAsync(string id, int expectedRevision, OpenBillState state, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        OpenBill? saved = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<OpenBillRow>(id) ?? throw Conflict();
            var current = (OpenBillState)row.State;
            if (row.Revision != expectedRevision || !Allowed(current, state)) throw Conflict();
            saved = FromRow(row) with { State = state, Revision = checked(row.Revision + 1) };
            connection.Update(ToRow(saved));
            WriteAudit(connection, saved, actorId, workSessionId);
        });
        return saved!;
    }

    public async Task<IReadOnlyList<OpenBillAudit>> AuditAsync(string id)
    {
        await ReadyAsync();
        var rows = await _db.Table<OpenBillAuditRow>().Where(row => row.BillId == id).OrderBy(row => row.Revision).ToListAsync();
        return rows.Select(row => new OpenBillAudit(row.Id, row.BillId, row.Revision, (OpenBillState)row.State,
            row.ActorId, row.WorkSessionId, DateTimeOffset.Parse(row.OccurredAt))).ToArray();
    }

    public async Task<OpenBill> MergeAsync(BillRevision target, IReadOnlyList<BillRevision> sources, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        OpenBill? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var destination = Editable(connection, target);
            var originals = sources.Select(source => Editable(connection, source)).ToArray();
            result = BillOperations.Merge(destination, originals) with { Revision = destination.Revision + 1 };
            KitchenBillRouting.Merge(connection, result, originals, actorId, workSessionId);
            foreach (var original in originals)
            {
                var closed = original with { State = OpenBillState.Merged, Revision = original.Revision + 1 };
                connection.Update(ToRow(closed));
                SyncTable(connection, original.RestoreCart().DiningTable, null, original.OrderCode);
                WriteAudit(connection, closed, actorId, workSessionId);
                WriteOperation(connection, DiningTableAuditAction.Merged, original, result, actorId, workSessionId);
            }
            connection.Update(ToRow(result));
            WriteAudit(connection, result, actorId, workSessionId);
        });
        return result!;
    }

    public async Task<BillSplitResult> SplitAsync(BillRevision source, IReadOnlyDictionary<int, int> quantities, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        BillSplitResult? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var original = Editable(connection, source);
            var split = BillOperations.Split(original, quantities, "BILL-" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant());
            result = new(split.Source with { Revision = original.Revision + 1 }, split.Target with { Revision = 1 });
            KitchenBillRouting.Split(connection, original, result.Target, actorId, workSessionId);
            connection.Update(ToRow(result.Source));
            connection.Insert(ToRow(result.Target));
            WriteAudit(connection, result.Source, actorId, workSessionId);
            WriteAudit(connection, result.Target, actorId, workSessionId);
            WriteOperation(connection, DiningTableAuditAction.Split, original, result.Target, actorId, workSessionId);
        });
        return result!;
    }

    public async Task<OpenBill> TransferAsync(BillRevision source, string targetTableId, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        OpenBill? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var original = Editable(connection, source);
            var cart = original.RestoreCart();
            var previous = cart.DiningTable;
            if (previous?.TableId == targetTableId) throw new InvalidOperationException("Bàn nguồn và đích phải khác nhau.");
            var table = connection.Find<DiningTableRow>(targetTableId) ?? throw new InvalidOperationException("Không tìm thấy bàn.");
            var area = connection.Find<DiningAreaRow>(table.AreaId) ?? throw new InvalidOperationException("Không tìm thấy khu vực.");
            if (table.IsArchived || area.IsArchived || table.Status != (int)DiningTableStatus.Available)
                throw new InvalidOperationException("Bàn đích phải trống; chọn Gộp bill để chuyển sang bàn đang phục vụ.");
            cart.AttachDiningTable(new(table.Id, table.Name, area.Id, area.Name));
            result = OpenBill.Capture(original.Id, cart, original.Revision + 1);
            SyncTable(connection, previous, cart.DiningTable, original.OrderCode);
            connection.Update(ToRow(result));
            WriteAudit(connection, result, actorId, workSessionId);
            WriteOperation(connection, DiningTableAuditAction.Transferred, original, result, actorId, workSessionId);
            KitchenBillRouting.Notice(connection, original, result, actorId, workSessionId, "CHUYỂN BÀN · không làm lại món");
        });
        return result!;
    }

    public async Task<OpenBill> ReleasePaymentAsync(BillRevision bill, string actorId, string? workSessionId = null)
    {
        RequireActor(actorId);
        await ReadyAsync();
        OpenBill? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<OpenBillRow>(bill.Id) ?? throw Conflict();
            if (row.Revision != bill.Revision || row.State != (int)OpenBillState.PaymentInProgress
                || connection.Find<OrderRow>(row.OrderCode) is not null) throw Conflict();
            var payment = connection.Table<PaymentSessionRow>().FirstOrDefault(item => item.OrderCode == row.OrderCode);
            if (payment is not null)
            {
                var session = System.Text.Json.JsonSerializer.Deserialize<PaymentSession>(payment.SessionJson) ?? throw Conflict();
                if (session.Lines.Count != 0) throw new InvalidOperationException("Phiên có payment attempt. Phải đối soát trước khi sửa bill.");
                connection.Delete(payment);
            }
            result = FromRow(row) with { State = OpenBillState.Open, Revision = checked(row.Revision + 1) };
            var table = result.RestoreCart().DiningTable;
            if (table is not null)
            {
                var tableRow = connection.Find<DiningTableRow>(table.TableId) ?? throw Conflict();
                // The bill's revision is not the table's revision. Re-check table ownership
                // within this transaction before unlocking, and roll back session deletion
                // if another writer moved/disabled/settled the table meanwhile.
                var area = connection.Find<DiningAreaRow>(tableRow.AreaId);
                if (tableRow.IsArchived || area is null || area.IsArchived ||
                    tableRow.CurrentOrderCode != row.OrderCode ||
                    tableRow.Status is not ((int)DiningTableStatus.Occupied or (int)DiningTableStatus.AwaitingPayment))
                    throw Conflict();
                tableRow.Status = (int)DiningTableStatus.Occupied;
                tableRow.UpdatedAt = SqliteDiningTableStore.NextRevision(tableRow.UpdatedAt).ToString("O");
                connection.Update(tableRow);
            }
            connection.Update(ToRow(result));
            WriteAudit(connection, result, actorId, workSessionId);
        });
        return result!;
    }

    internal static bool TableStillOwned(SQLiteConnection connection, DiningTableSnapshot? table, string code)
    {
        if (table is null) return true;
        var row = connection.Find<DiningTableRow>(table.TableId);
        if (row is null || row.IsArchived || row.Status != (int)DiningTableStatus.Occupied ||
            row.CurrentOrderCode != code) return false;
        var area = connection.Find<DiningAreaRow>(row.AreaId);
        return area is not null && !area.IsArchived && area.Id == table.AreaId;
    }

    private static OpenBill Editable(SQLiteConnection connection, BillRevision expected)
    {
        var row = connection.Find<OpenBillRow>(expected.Id) ?? throw Conflict();
        if (row.Revision != expected.Revision || row.State != (int)OpenBillState.Open) throw Conflict();
        GuardFinancial(connection, row.OrderCode);
        var bill = FromRow(row);
        if (!TableStillOwned(connection, bill.RestoreCart().DiningTable, row.OrderCode)) throw Conflict();
        return bill;
    }

    internal static void GuardFinancial(SQLiteConnection connection, string code)
    {
        if (connection.Find<OrderRow>(code) is not null
            || connection.Table<PaymentSessionRow>().Any(row => row.OrderCode == code)) throw Conflict();
    }

    internal static void SyncTable(SQLiteConnection connection, DiningTableSnapshot? previous, DiningTableSnapshot? next, string code)
    {
        if (next is not null)
        {
            var table = connection.Find<DiningTableRow>(next.TableId) ?? throw new InvalidOperationException("Không tìm thấy bàn.");
            var area = connection.Find<DiningAreaRow>(table.AreaId);
            if (table.IsArchived || area is null || area.IsArchived ||
                table.Status is (int)DiningTableStatus.Disabled or (int)DiningTableStatus.NeedsCleaning or (int)DiningTableStatus.AwaitingPayment
                || (!string.IsNullOrEmpty(table.CurrentOrderCode) && table.CurrentOrderCode != code))
                throw new InvalidOperationException("Bàn đã có bill khác hoặc không phục vụ.");
            table.Status = (int)DiningTableStatus.Occupied;
            table.CurrentOrderCode = code;
            table.UpdatedAt = SqliteDiningTableStore.NextRevision(table.UpdatedAt).ToString("O");
            connection.Update(table);
        }
        if (previous is not null && previous.TableId != next?.TableId)
        {
            var table = connection.Find<DiningTableRow>(previous.TableId) ?? throw Conflict();
            // Never silently leave a bill attached to a different order's table (or
            // release a disabled/settled table) while committing the new bill location.
            if (table.IsArchived || table.CurrentOrderCode != code ||
                table.Status != (int)DiningTableStatus.Occupied)
                throw Conflict();
            table.Status = (int)DiningTableStatus.Available;
            table.CurrentOrderCode = null;
            table.UpdatedAt = SqliteDiningTableStore.NextRevision(table.UpdatedAt).ToString("O");
            connection.Update(table);
        }
    }

    private static void WriteOperation(SQLiteConnection connection, DiningTableAuditAction action, OpenBill source, OpenBill target, string actor, string? shift)
    {
        var before = source.RestoreCart();
        var after = target.RestoreCart();
        connection.Insert(new DiningTableAuditEventRow { Id = Guid.NewGuid().ToString("N"), Action = (int)action,
            OccurredAt = DateTimeOffset.UtcNow.ToString("O"), ActorId = actor, WorkSessionId = shift,
            SourceTableId = before.DiningTable?.TableId, SourceOrderCode = source.OrderCode,
            TargetTableId = after.DiningTable?.TableId, TargetOrderCode = target.OrderCode,
            Details = System.Text.Json.JsonSerializer.Serialize(new { Source = source.CartJson, Target = target.CartJson }) });
    }

    private static bool Allowed(OpenBillState from, OpenBillState to) => (from, to) switch
    {
        (OpenBillState.Open, OpenBillState.PaymentInProgress or OpenBillState.Voided) => true,
        (OpenBillState.PaymentInProgress, OpenBillState.Open or OpenBillState.Paid) => true,
        _ => false
    };
    private static InvalidOperationException Conflict() => new("Bill đã thay đổi hoặc bị khóa thanh toán. Hãy tải lại.");
    private static void RequireActor(string actor)
    {
        if (string.IsNullOrWhiteSpace(actor)) throw new UnauthorizedAccessException("Thiếu người thực hiện.");
    }
    internal static OpenBill FromRow(OpenBillRow row) => new(row.Id, row.OrderCode, row.CartJson, row.Revision, (OpenBillState)row.State);
    internal static OpenBillRow ToRow(OpenBill bill) => new() { Id = bill.Id, OrderCode = bill.OrderCode,
        CartJson = bill.CartJson, Revision = bill.Revision, State = (int)bill.State };
    internal static void WriteAudit(SQLiteConnection connection, OpenBill bill, string actor, string? shift,
        string? eventKind = null)
    {
        connection.Insert(new OpenBillAuditRow { Id = Guid.NewGuid().ToString("N"), BillId = bill.Id,
            Revision = bill.Revision, State = (int)bill.State, ActorId = actor.Trim(), WorkSessionId = shift,
            OccurredAt = DateTimeOffset.UtcNow.ToString("O") });
        // All open-bill writers (including waiter and payment settlement) use this audit
        // boundary. A failed journal append must roll the business write and audit back.
        SqliteLanBillEventJournal.Append(connection, bill.Id, bill.Revision,
            eventKind ?? bill.State.ToString().ToLowerInvariant());
    }
}
