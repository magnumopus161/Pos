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

/// <summary>Draft storage only; not wired into checkout until its payment lock is coordinated atomically.</summary>
public sealed class SqliteOpenBillStore(string databasePath) : IOpenBillStore
{
    private readonly SQLiteAsyncConnection _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    private async Task ReadyAsync()
    {
        await _db.CreateTableAsync<OpenBillRow>();
        await _db.CreateTableAsync<OpenBillAuditRow>();
        await _db.CreateTableAsync<PaymentSessionRow>();
        await _db.CreateTableAsync<OrderRow>();
        await _db.CreateTableAsync<DiningTableRow>();
        await _db.CreateTableAsync<DiningAreaRow>();
        await _db.CreateTableAsync<DiningTableAuditEventRow>();
        await _db.CreateTableAsync<KitchenTicketRow>();
        await _db.CreateTableAsync<KitchenBillBaselineRow>();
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
            result = FromRow(row) with { State = OpenBillState.Open, Revision = row.Revision + 1 };
            connection.Update(ToRow(result));
            var table = result.RestoreCart().DiningTable;
            if (table is not null)
            {
                var tableRow = connection.Find<DiningTableRow>(table.TableId) ?? throw Conflict();
                tableRow.Status = (int)DiningTableStatus.Occupied;
                connection.Update(tableRow);
            }
            WriteAudit(connection, result, actorId, workSessionId);
        });
        return result!;
    }

    private static OpenBill Editable(SQLiteConnection connection, BillRevision expected)
    {
        var row = connection.Find<OpenBillRow>(expected.Id) ?? throw Conflict();
        if (row.Revision != expected.Revision || row.State != (int)OpenBillState.Open) throw Conflict();
        GuardFinancial(connection, row.OrderCode);
        return FromRow(row);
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
            if (table.IsArchived || table.Status is (int)DiningTableStatus.Disabled or (int)DiningTableStatus.NeedsCleaning
                || (!string.IsNullOrEmpty(table.CurrentOrderCode) && table.CurrentOrderCode != code))
                throw new InvalidOperationException("Bàn đã có bill khác hoặc không phục vụ.");
            table.Status = (int)DiningTableStatus.Occupied;
            table.CurrentOrderCode = code;
            table.UpdatedAt = DateTimeOffset.UtcNow.ToString("O");
            connection.Update(table);
        }
        if (previous is not null && previous.TableId != next?.TableId)
        {
            var table = connection.Find<DiningTableRow>(previous.TableId);
            if (table is not null && (table.CurrentOrderCode == code || string.IsNullOrEmpty(table.CurrentOrderCode)))
            {
                table.Status = (int)DiningTableStatus.Available;
                table.CurrentOrderCode = null;
                table.UpdatedAt = DateTimeOffset.UtcNow.ToString("O");
                connection.Update(table);
            }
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
    internal static void WriteAudit(SQLiteConnection connection, OpenBill bill, string actor, string? shift) =>
        connection.Insert(new OpenBillAuditRow { Id = Guid.NewGuid().ToString("N"), BillId = bill.Id,
            Revision = bill.Revision, State = (int)bill.State, ActorId = actor.Trim(), WorkSessionId = shift,
            OccurredAt = DateTimeOffset.UtcNow.ToString("O") });
}
