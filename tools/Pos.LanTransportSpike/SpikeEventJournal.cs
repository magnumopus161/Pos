using SQLite;

namespace Pos.LanTransportSpike;

/// <summary>
/// Disposable outbox feasibility check, not a POS migration. Call Append using the SAME
/// SQLiteConnection inside the business write transaction; never emit from an HTTP handler
/// before commit. No payload, customer information or payment acknowledgment is stored here.
/// </summary>
public static class SpikeEventJournal
{
    private const string Table = "spike_change_events";

    public static void Initialize(SQLiteConnection database)
    {
        database.Execute("CREATE TABLE IF NOT EXISTS spike_change_events (" +
            "sequence INTEGER PRIMARY KEY AUTOINCREMENT, entity_id TEXT NOT NULL, revision INTEGER NOT NULL)");
        database.Execute("CREATE TABLE IF NOT EXISTS spike_journal_identity (id INTEGER PRIMARY KEY CHECK (id = 1), epoch TEXT NOT NULL)");
        database.Execute("INSERT OR IGNORE INTO spike_journal_identity (id, epoch) VALUES (1, ?)",
            Guid.NewGuid().ToString("N"));
    }

    public static void Append(SQLiteConnection database, string entityId, long revision)
    {
        // IDs are opaque ASCII tokens, not SSE lines or user-provided display text.
        // Reject CR/LF and control characters at the write boundary, before persistence.
        if (string.IsNullOrEmpty(entityId) || entityId.Length > 128 || revision <= 0 ||
            entityId.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')))
            throw new ArgumentException("A bounded safe entity ID and positive revision are required.");
        // Never silently autocommit an event separately from its business mutation.
        if (!database.IsInTransaction)
            throw new InvalidOperationException("An existing business transaction is required.");
        database.Execute("INSERT INTO spike_change_events (entity_id, revision) VALUES (?, ?)", entityId, revision);
    }

    /// <summary>Explicit experiment-only retention. The caller owns the transaction and
    /// must publish a full snapshot for clients forced to resync after trimming.</summary>
    public static void TrimThrough(SQLiteConnection database, long sequence)
    {
        if (sequence < 0) throw new ArgumentOutOfRangeException(nameof(sequence));
        if (!database.IsInTransaction)
            throw new InvalidOperationException("An existing retention transaction is required.");
        database.Execute("DELETE FROM spike_change_events WHERE sequence <= ?", sequence);
    }

    public static SpikeEventBatch After(SQLiteConnection database, long cursor, string? epoch = null, int limit = 64)
    {
        if (cursor < 0 || limit is < 1 or > 128) throw new ArgumentOutOfRangeException(nameof(cursor));
        // A single read snapshot prevents a concurrent writer/retention trim from changing
        // epoch or high watermark between validation and the page query. Respect a caller's
        // existing business transaction; never commit one that we did not open.
        var ownsTransaction = !database.IsInTransaction;
        if (ownsTransaction) database.BeginTransaction();
        try
        {
            var currentEpoch = database.ExecuteScalar<string>("SELECT epoch FROM spike_journal_identity WHERE id = 1");
            if (string.IsNullOrEmpty(currentEpoch) || (cursor > 0 && epoch != currentEpoch) ||
                (epoch is not null && epoch != currentEpoch))
                throw new InvalidOperationException("Unknown event epoch; full state resync required.");
            // AUTOINCREMENT's durable high watermark survives DELETE (MAX(events) does not).
            // Never accept a cursor through a retention hole, including an empty journal.
            var latest = database.ExecuteScalar<long>(
                "SELECT COALESCE((SELECT seq FROM sqlite_sequence WHERE name = ?), 0)", Table);
            if (cursor > latest) throw new InvalidOperationException("Unknown future event cursor; resync required.");
            var oldest = database.ExecuteScalar<long>(
                "SELECT COALESCE(MIN(sequence), 0) FROM spike_change_events");
            if (cursor < (oldest == 0 ? latest : oldest - 1))
                throw new InvalidOperationException("Event history expired; full state resync required.");
            var events = database.Query<SpikeChangeEvent>(
                "SELECT sequence AS Sequence, entity_id AS EntityId, revision AS Revision " +
                "FROM spike_change_events WHERE sequence > ? ORDER BY sequence LIMIT ?", cursor, limit).ToArray();
            var batch = new SpikeEventBatch(currentEpoch, events, latest);
            if (ownsTransaction) database.Commit();
            return batch;
        }
        catch
        {
            if (ownsTransaction && database.IsInTransaction) database.Rollback();
            throw;
        }
    }
}

public sealed class SpikeChangeEvent
{
    public long Sequence { get; set; }
    public string EntityId { get; set; } = "";
    public long Revision { get; set; }
}

public sealed record SpikeEventBatch(string Epoch, SpikeChangeEvent[] Events, long LatestSequence);
