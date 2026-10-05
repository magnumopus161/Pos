using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("lan_bill_event_epoch")]
internal sealed class LanBillEventEpochRow
{
    [PrimaryKey] public int Id { get; set; }
    public string Epoch { get; set; } = "";
}

[Table("lan_bill_events")]
internal sealed class LanBillEventRow
{
    [PrimaryKey, AutoIncrement] public long Sequence { get; set; }
    [Indexed] public string BillId { get; set; } = "";
    public int Revision { get; set; }
    public string Kind { get; set; } = "";
}

/// <summary>
/// Durable notification journal for open-bill audit mutations, including local and waiter
/// writes and payment-state transitions. An event is a refetch hint, not bill data or
/// evidence of payment. Other domain writes are not covered. Do not prune or expose to clients
/// without a consistent full-state snapshot and resynchronization protocol.
/// </summary>
public sealed class SqliteLanBillEventJournal(string databasePath) : ILanBillEventJournal
{
    private readonly SQLiteAsyncConnection _db = new(databasePath,
        SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);

    internal static async Task PrepareAsync(SQLiteAsyncConnection db)
    {
        await db.CreateTableAsync<LanBillEventEpochRow>();
        await db.CreateTableAsync<LanBillEventRow>();
        await db.CreateTableAsync<LanWorkspaceEventEpochRow>();
        await db.CreateTableAsync<LanWorkspaceEventRow>();
    }

    // Must be called inside the same SQLite transaction as the bill, audit and command receipt.
    internal static void Append(SQLiteConnection db, string billId, int revision, string kind)
    {
        if (db.Find<LanBillEventEpochRow>(1) is null)
            db.Insert(new LanBillEventEpochRow { Id = 1, Epoch = Guid.NewGuid().ToString("N") });
        db.Insert(new LanBillEventRow { BillId = billId, Revision = revision, Kind = kind });
        SqliteLanWorkspaceStore.Append(db, "bill", billId, revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            kind switch
            {
                "created" => "bill.created",
                "quantity" or "quantity_changed" => "bill.quantity_changed",
                "note" or "note_changed" => "bill.note_changed",
                "lock" or "locked" => "bill.locked",
                "unlock" or "unlocked" => "bill.unlocked",
                "transferred" => "bill.transferred",
                "split" => "bill.split",
                "merged" => "bill.merged",
                "voided" => "bill.voided",
                "paid" => "bill.paid",
                _ => "bill." + kind.Replace('_', '-')
            });
    }

    /// <summary>
    /// Atomic active-bill discovery and cursor for reconnect. Clients must still refetch
    /// each bill through authenticated routes and must not infer table/catalogue state.
    /// </summary>
    public async Task<LanActiveBillCursorSnapshot> ActiveBillSnapshotAsync()
    {
        await PrepareAsync(_db);
        await _db.CreateTableAsync<OpenBillRow>();
        LanActiveBillCursorSnapshot result = new(null, 0, []);
        await _db.RunInTransactionAsync(connection =>
        {
            var epoch = connection.Find<LanBillEventEpochRow>(1)?.Epoch;
            var high = connection.ExecuteScalar<long>("SELECT COALESCE(MAX(Sequence), 0) FROM lan_bill_events");
            var bills = connection.Table<OpenBillRow>()
                .Where(row => row.State == (int)OpenBillState.Open ||
                    row.State == (int)OpenBillState.PaymentInProgress)
                .OrderBy(row => row.OrderCode).ToList()
                .Select(row => new LanBillSummary(row.Id, row.OrderCode, row.Revision, (OpenBillState)row.State))
                .ToArray();
            result = new(epoch, high, bills);
        });
        return result;
    }

    public async Task<LanBillEventPage> ReadAsync(string? epoch, long afterSequence, int limit = 64)
    {
        if (afterSequence < 0 || limit is < 1 or > 64 || epoch is { Length: > 64 })
            throw new ArgumentOutOfRangeException(nameof(afterSequence), "Invalid replay cursor or page size.");
        await PrepareAsync(_db);
        // Identity, high watermark and page must come from one SQLite read snapshot.
        // A concurrent writer must never yield rows beyond the advertised watermark.
        LanBillEventPage result = new(null, 0, false, []);
        await _db.RunInTransactionAsync(connection =>
        {
            var identity = connection.Find<LanBillEventEpochRow>(1);
            if (identity is null)
            {
                result = new(null, 0, epoch is not null || afterSequence != 0, []);
                return;
            }
            var high = connection.ExecuteScalar<long>("SELECT COALESCE(MAX(Sequence), 0) FROM lan_bill_events");
            if (epoch is not null && !string.Equals(epoch, identity.Epoch, StringComparison.Ordinal) ||
                afterSequence > high || epoch is null && afterSequence != 0)
            {
                result = new(identity.Epoch, high, true, []);
                return;
            }
            var rows = connection.Table<LanBillEventRow>().Where(row => row.Sequence > afterSequence)
                .OrderBy(row => row.Sequence).Take(limit).ToList();
            result = new(identity.Epoch, high, false,
                rows.Select(row => new LanBillEvent(row.Sequence, row.BillId, row.Revision, row.Kind)).ToArray());
        });
        return result;
    }
}
