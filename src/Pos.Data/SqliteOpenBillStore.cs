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
    private static OpenBill FromRow(OpenBillRow row) => new(row.Id, row.OrderCode, row.CartJson, row.Revision, (OpenBillState)row.State);
    private static OpenBillRow ToRow(OpenBill bill) => new() { Id = bill.Id, OrderCode = bill.OrderCode,
        CartJson = bill.CartJson, Revision = bill.Revision, State = (int)bill.State };
    private static void WriteAudit(SQLiteConnection connection, OpenBill bill, string actor, string? shift) =>
        connection.Insert(new OpenBillAuditRow { Id = Guid.NewGuid().ToString("N"), BillId = bill.Id,
            Revision = bill.Revision, State = (int)bill.State, ActorId = actor.Trim(), WorkSessionId = shift,
            OccurredAt = DateTimeOffset.UtcNow.ToString("O") });
}
