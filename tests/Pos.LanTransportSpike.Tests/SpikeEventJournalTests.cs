using Pos.LanTransportSpike;
using SQLite;
using Xunit;

public sealed class SpikeEventJournalTests
{
    [Fact]
    public void Uncommitted_and_rolled_back_changes_are_never_visible_to_reconnecting_reader()
    {
        var path = Path.Combine(Path.GetTempPath(), "orkoi-spike-journal-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            using var writer = new SQLiteConnection(path);
            using var reader = new SQLiteConnection(path);
            SpikeEventJournal.Initialize(writer);
            writer.Execute("CREATE TABLE business (id TEXT PRIMARY KEY, revision INTEGER NOT NULL)");
            writer.RunInTransaction(() =>
            {
                writer.Execute("INSERT INTO business VALUES ('bill-1', 1)");
                SpikeEventJournal.Append(writer, "bill-1", 1);
                Assert.Empty(SpikeEventJournal.After(reader, 0).Events);
            });
            var committed = SpikeEventJournal.After(reader, 0);
            Assert.Equal(1, committed.Events.Single().Sequence);
            Assert.Throws<InvalidOperationException>(() => writer.RunInTransaction(() =>
            {
                writer.Execute("UPDATE business SET revision = 2 WHERE id = 'bill-1'");
                SpikeEventJournal.Append(writer, "bill-1", 2);
                throw new InvalidOperationException("Simulated payment/write failure");
            }));
            Assert.Equal(1, reader.ExecuteScalar<long>("SELECT revision FROM business WHERE id = 'bill-1'"));
            Assert.Empty(SpikeEventJournal.After(reader, 1, committed.Epoch).Events);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Bounded_pages_resume_at_last_delivered_event_without_skipping_a_commit()
    {
        var path = Path.Combine(Path.GetTempPath(), "orkoi-spike-journal-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            using var db = new SQLiteConnection(path);
            SpikeEventJournal.Initialize(db);
            for (var i = 1; i <= 130; i++)
                db.RunInTransaction(() => SpikeEventJournal.Append(db, "simulated-bill", i));
            var first = SpikeEventJournal.After(db, 0);
            Assert.Equal(64, first.Events.Length);
            Assert.Equal(130, first.LatestSequence);
            var second = SpikeEventJournal.After(db, first.Events[^1].Sequence, first.Epoch);
            Assert.Equal(65, second.Events[0].Sequence);
            Assert.Equal(128, second.Events[^1].Sequence);
            var third = SpikeEventJournal.After(db, second.Events[^1].Sequence, second.Epoch);
            Assert.Equal(new long[] { 129, 130 }, third.Events.Select(x => x.Sequence));
            db.RunInTransaction(() => SpikeEventJournal.TrimThrough(db, 64));
            Assert.Throws<InvalidOperationException>(() => SpikeEventJournal.After(db, 63, first.Epoch));
            Assert.Equal(65, SpikeEventJournal.After(db, 64, first.Epoch).Events[0].Sequence);
            Assert.Throws<InvalidOperationException>(() => SpikeEventJournal.After(db, 0));
            db.RunInTransaction(() => SpikeEventJournal.TrimThrough(db, 130));
            Assert.Throws<InvalidOperationException>(() => SpikeEventJournal.After(db, 129, first.Epoch));
            var empty = SpikeEventJournal.After(db, 130, first.Epoch);
            Assert.Equal(130, empty.LatestSequence);
            Assert.Empty(empty.Events);
            db.RunInTransaction(() => SpikeEventJournal.Append(db, "simulated-bill", 131));
            Assert.Equal(131, SpikeEventJournal.After(db, 130, first.Epoch).Events.Single().Sequence);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Cursor_from_replaced_database_is_rejected_even_if_sequences_match()
    {
        var path = Path.Combine(Path.GetTempPath(), "orkoi-spike-journal-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            string oldEpoch;
            using (var old = new SQLiteConnection(path))
            {
                SpikeEventJournal.Initialize(old);
                old.RunInTransaction(() => SpikeEventJournal.Append(old, "bill-old", 1));
                oldEpoch = SpikeEventJournal.After(old, 0).Epoch;
            }
            File.Delete(path);
            using var replacement = new SQLiteConnection(path);
            SpikeEventJournal.Initialize(replacement);
            replacement.RunInTransaction(() => SpikeEventJournal.Append(replacement, "bill-new", 1));
            Assert.Throws<InvalidOperationException>(() => SpikeEventJournal.After(replacement, 1, oldEpoch));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Committed_cursor_survives_restart_and_supports_bounded_replay()
    {
        var path = Path.Combine(Path.GetTempPath(), "orkoi-spike-journal-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            using (var writer = new SQLiteConnection(path))
            {
                SpikeEventJournal.Initialize(writer);
                for (var revision = 1; revision <= 3; revision++)
                    writer.RunInTransaction(() => SpikeEventJournal.Append(writer, "bill-1", revision));
            }
            using var reopened = new SQLiteConnection(path);
            var first = SpikeEventJournal.After(reopened, 0, limit: 2);
            Assert.Equal(new long[] { 1, 2 }, first.Events.Select(x => x.Sequence));
            Assert.Equal(3, first.LatestSequence);
            var second = SpikeEventJournal.After(reopened, first.Events[^1].Sequence, first.Epoch, 2);
            Assert.Equal(3, second.Events.Single().Sequence);
            Assert.Equal(3, second.Events.Single().Revision);
            Assert.Empty(SpikeEventJournal.After(reopened, 3, first.Epoch).Events);
            Assert.Throws<InvalidOperationException>(() => SpikeEventJournal.After(reopened, 4, first.Epoch));
            Assert.Throws<InvalidOperationException>(() => SpikeEventJournal.After(reopened, 2));
            Assert.Throws<InvalidOperationException>(() => SpikeEventJournal.After(reopened, 2, Guid.NewGuid().ToString("N")));
            Assert.Throws<ArgumentOutOfRangeException>(() => SpikeEventJournal.After(reopened, -1));
            Assert.Throws<ArgumentException>(() => SpikeEventJournal.Append(reopened, "", 1));
            Assert.Throws<ArgumentException>(() => SpikeEventJournal.Append(reopened,
                "bill-1\n\nevent: forged\ndata: paid", 4));
            Assert.Throws<ArgumentException>(() => SpikeEventJournal.Append(reopened, "bill 1", 4));
            Assert.Throws<ArgumentException>(() => SpikeEventJournal.Append(reopened, "bill-1", 0));
            Assert.Throws<InvalidOperationException>(() => SpikeEventJournal.Append(reopened, "bill-1", 4));
            Assert.Throws<InvalidOperationException>(() => SpikeEventJournal.TrimThrough(reopened, 1));
            Assert.Empty(SpikeEventJournal.After(reopened, 3, first.Epoch).Events);
        }
        finally { File.Delete(path); }
    }
}
