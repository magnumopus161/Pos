using System.Net;
using System.Net.Http.Json;
using System.Text;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

// Authoritative bill-lifecycle contracts exercised over real pinned HTTPS against a native Server process
// (a second native Client process is attached to prove the Client binary never owns bill state).
// Every case asserts the Server's SQLite effects (revision, audit, workspace journal, table state) and
// that a retried/replayed/changed command cannot produce a second effect.
public sealed partial class WebViewLanTwoDeviceTests
{
    private static bool Committed(LanBillEditOutcome? outcome) => outcome is LanBillEditOutcome.Applied or LanBillEditOutcome.Replayed;
    private static bool Committed(LanBillEditResult? result) => Committed(result?.Outcome);
    private static bool Committed(LanMergeBillResult? result) => Committed(result?.Outcome);
    private static bool Committed(LanSplitBillResult? result) => Committed(result?.Outcome);

    [Test]
    [Category("LanBillOps")]
    public async Task Windows_quantity_note_and_options_edits_apply_once_journal_events_and_receipts_survive_restart()
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddStaffAsync("staff-b");
        using var apiB = await f.LoginApiAsync("staff-b");
        var client = await f.StartClientAsync();
        var table = await f.TableAsync(f.Api, 1);
        var reservation = await f.Api.ReserveTableAsync(new(Guid.NewGuid(), table.Id, table.Revision!));
        var created = (await f.Api.SaveDraftBillAsync(new(Guid.NewGuid(),
            [new(WaterId, 1, [], ""), new(TeaId, 1, [new(SizeGroupId, LargeId)], "")], table.Id, reservation!.TableRevision, reservation.ReservationId)))!;
        Assert.That(created.Outcome, Is.EqualTo(LanDraftBillOutcome.Applied));
        var billId = created.BillId!;
        var cursor = (await f.Api.WorkspaceSnapshotAsync())!;
        var revision = created.Revision!.Value;
        var audit = f.BillAuditCount(billId);

        // Quantity: applies once, replay is idempotent, a changed intent behind the same ID is refused, stale revision conflicts.
        var quantity = new LanChangeBillQuantityCommand(Guid.NewGuid(), billId, revision, WaterId, 1);
        var applied = await f.Api.ChangeBillQuantityAsync(quantity);
        Assert.That(applied?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        Assert.That(applied!.Revision, Is.EqualTo(revision + 1));
        Assert.That(f.BillAuditCount(billId), Is.EqualTo(audit + 1));
        Assert.That((await f.Api.ChangeBillQuantityAsync(quantity))?.Outcome, Is.EqualTo(LanBillEditOutcome.Replayed));
        Assert.That(f.BillAuditCount(billId), Is.EqualTo(audit + 1), "Replay must not add an audit row.");
        Assert.That(Committed(await f.Api.ChangeBillQuantityAsync(quantity with { Delta = 5 })), Is.False, "Same ID, changed intent.");
        var stale = await f.Api.ChangeBillQuantityAsync(new(Guid.NewGuid(), billId, revision, WaterId, 1));
        Assert.That(stale?.Outcome, Is.EqualTo(LanBillEditOutcome.Conflict));
        var detail = await f.DetailAsync(f.Api, billId);
        Assert.That(detail.Lines.Single(line => line.ProductId == WaterId).Quantity, Is.EqualTo(2));
        Assert.That(detail.Bill.Revision, Is.EqualTo(revision + 1));
        revision = detail.Bill.Revision;

        // Note on the tea line (quantity of a noted line is no longer plain-editable), then clear it.
        var teaIndex = detail.Lines.ToList().FindIndex(line => line.ProductId == TeaId);
        var note = new LanChangeBillLineNoteCommand(Guid.NewGuid(), billId, revision, teaIndex, detail.Lines[teaIndex].LineFingerprint!, "ít đá E2E");
        Assert.That((await f.Api.ChangeBillLineNoteAsync(note))?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        detail = await f.DetailAsync(f.Api, billId);
        Assert.That(detail.Lines[teaIndex].Note, Is.EqualTo("ít đá E2E"));
        Assert.That(detail.Bill.Revision, Is.EqualTo(revision + 1));
        var staleFingerprint = await f.Api.ChangeBillLineNoteAsync(new(Guid.NewGuid(), billId, detail.Bill.Revision, teaIndex, note.ExpectedLineFingerprint, "stale"));
        Assert.That(Committed(staleFingerprint), Is.False, "A stale line fingerprint must not overwrite the note.");
        revision = detail.Bill.Revision;
        var clear = new LanChangeBillLineNoteCommand(Guid.NewGuid(), billId, revision, teaIndex, detail.Lines[teaIndex].LineFingerprint!, null);
        Assert.That((await f.Api.ChangeBillLineNoteAsync(clear))?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        detail = await f.DetailAsync(f.Api, billId);
        Assert.That(string.IsNullOrEmpty(detail.Lines[teaIndex].Note), Is.True);
        revision = detail.Bill.Revision;

        // Options: Large -> Small reprices on the Server; an unknown value is refused with no write.
        var totalBefore = (await f.Api.WorkspaceSnapshotAsync())!.Bills.Single(item => item.Bill.Id == billId).Total;
        var fingerprint = detail.Lines[teaIndex].LineFingerprint!;
        var beforeInvalid = f.Counts();
        Assert.That(Committed(await f.Api.ChangeBillLineOptionsAsync(new(Guid.NewGuid(), billId, revision, teaIndex, fingerprint, [new(SizeGroupId, "no-such-value")]))), Is.False);
        Assert.That(f.Counts(), Is.EqualTo(beforeInvalid));
        var options = new LanChangeBillLineOptionsCommand(Guid.NewGuid(), billId, revision, teaIndex, fingerprint, [new(SizeGroupId, SmallId)]);
        Assert.That((await f.Api.ChangeBillLineOptionsAsync(options))?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        Assert.That((await f.Api.ChangeBillLineOptionsAsync(options))?.Outcome, Is.EqualTo(LanBillEditOutcome.Replayed));
        var totalAfter = (await f.Api.WorkspaceSnapshotAsync())!.Bills.Single(item => item.Bill.Id == billId).Total;
        Assert.That(totalAfter, Is.LessThan(totalBefore), "Removing the +5,000 option must lower the server total.");
        Assert.That((await f.DetailAsync(f.Api, billId)).Lines[teaIndex].OptionLabels, Does.Contain("Small"));

        // Every committed mutation is visible to Clients through the workspace journal.
        var page = await f.Api.WorkspaceEventsAsync(cursor.ServerEpoch, cursor.HighWatermark, 64);
        Assert.That(page!.ResyncRequired, Is.False);
        Assert.That(page.Events.Count(item => item.EntityId == billId), Is.GreaterThanOrEqualTo(4));

        // Another actor cannot read this actor's receipts; after a Server restart the owner still can.
        Assert.That(await apiB.FindCommittedBillQuantityAsync(quantity), Is.Null);
        var counts = f.Counts();
        await f.RestartServerAsync();
        Assert.That(Committed(await f.Api.FindCommittedBillQuantityAsync(quantity)), Is.True, "The exact quantity receipt must be found after a Server restart.");
        Assert.That(Committed(await f.Api.FindCommittedBillLineNoteAsync(note)), Is.True);
        Assert.That(Committed(await f.Api.FindCommittedBillLineOptionsAsync(options)), Is.True);
        Assert.That(Committed(await f.Api.FindCommittedBillQuantityAsync(quantity with { Delta = 5 })), Is.False, "A changed intent has no receipt.");
        Assert.That(f.Counts(), Is.EqualTo(counts));
        Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
    }

    [Test]
    [Category("LanBillOps")]
    public async Task Windows_add_remove_and_void_final_line_are_atomic_and_release_the_table()
    {
        await using var f = await PairFixture.CreateAsync();
        var created = await f.CreateBillAsync(f.Api, 1, (WaterId, 1), (CoffeeId, 1));
        var billId = created.BillId!;
        var revision = created.Revision!.Value;

        var add = new LanAddBillLineCommand(Guid.NewGuid(), billId, revision, TeaId, 1, "", [new(SizeGroupId, LargeId)]);
        Assert.That((await f.Api.AddBillLineAsync(add))?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        Assert.That((await f.Api.AddBillLineAsync(add))?.Outcome, Is.EqualTo(LanBillEditOutcome.Replayed));
        var detail = await f.DetailAsync(f.Api, billId);
        Assert.That(detail.Lines, Has.Count.EqualTo(3));
        Assert.That(detail.Bill.Revision, Is.EqualTo(revision + 1));
        Assert.That(Committed(await f.Api.AddBillLineAsync(add with { CommandId = Guid.NewGuid(), ProductId = "no-such-product" })), Is.False);
        Assert.That(Committed(await f.Api.AddBillLineAsync(add with { CommandId = Guid.NewGuid(), Selections = [] })), Is.False,
            "A required option group must be satisfied by the Server, not trusted from the Client.");
        Assert.That((await f.DetailAsync(f.Api, billId)).Bill.Revision, Is.EqualTo(revision + 1));

        revision = detail.Bill.Revision;
        var coffee = detail.Lines.ToList().FindIndex(line => line.ProductId == CoffeeId);
        var remove = new LanRemoveBillLineCommand(Guid.NewGuid(), billId, revision, coffee, detail.Lines[coffee].LineFingerprint!);
        Assert.That((await f.Api.RemoveBillLineAsync(remove))?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        Assert.That((await f.Api.RemoveBillLineAsync(remove))?.Outcome, Is.EqualTo(LanBillEditOutcome.Replayed));
        detail = await f.DetailAsync(f.Api, billId);
        Assert.That(detail.Lines.Select(line => line.ProductId), Is.EquivalentTo(new[] { WaterId, TeaId }));

        // Removing the second-to-last line is allowed; removing the final line through remove-line is not.
        revision = detail.Bill.Revision;
        var tea = detail.Lines.ToList().FindIndex(line => line.ProductId == TeaId);
        Assert.That((await f.Api.RemoveBillLineAsync(new(Guid.NewGuid(), billId, revision, tea, detail.Lines[tea].LineFingerprint!)))?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        detail = await f.DetailAsync(f.Api, billId);
        Assert.That(detail.Lines, Has.Count.EqualTo(1));
        Assert.That(Committed(await f.Api.RemoveBillLineAsync(new(Guid.NewGuid(), billId, detail.Bill.Revision, 0, detail.Lines[0].LineFingerprint!))), Is.False,
            "The final line must use the explicit void-final-line (bill cancel) command.");

        // Void the final line: bill leaves the active set and the table becomes Available again.
        var table = await f.TableAsync(f.Api, 1);
        var @void = new LanVoidFinalLineCommand(Guid.NewGuid(), billId, detail.Bill.Revision, detail.Lines[0].LineFingerprint!, table.Id, table.Revision!);
        var voided = await f.Api.VoidFinalLineAsync(@void);
        Assert.That(voided?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        Assert.That((await f.Api.VoidFinalLineAsync(@void))?.Outcome, Is.EqualTo(LanBillEditOutcome.Replayed));
        Assert.That(await new SqliteOpenBillStore(f.Database).ActiveAsync(), Is.Empty);
        var stored = (await new SqliteDiningTableStore(f.Database).TablesAsync()).Single(item => item.Id == TableId(1));
        Assert.That(stored.Status, Is.EqualTo(DiningTableStatus.Available));
        Assert.That(stored.CurrentOrderCode, Is.Null.Or.Empty);
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM orders"), Is.Zero, "Voiding a draft must not create a sale.");
        Assert.That(f.WorkspaceEventCount(billId), Is.GreaterThanOrEqualTo(1));
        Assert.That(Committed(await f.Api.ChangeBillQuantityAsync(new(Guid.NewGuid(), billId, detail.Bill.Revision, WaterId, 1))), Is.False,
            "A voided bill is no longer editable.");
    }

    [Test]
    [Category("LanBillOps")]
    public async Task Windows_transfer_and_merge_move_bills_between_tables_and_refuse_stale_or_occupied_targets()
    {
        await using var f = await PairFixture.CreateAsync();
        var first = await f.CreateBillAsync(f.Api, 1, (WaterId, 1));
        var second = await f.CreateBillAsync(f.Api, 2, (CoffeeId, 1));
        var t1 = await f.TableAsync(f.Api, 1);
        var t2 = await f.TableAsync(f.Api, 2);
        var t3 = await f.TableAsync(f.Api, 3);

        var occupied = await f.Api.TransferBillAsync(new(Guid.NewGuid(), first.BillId!, first.Revision!.Value, t1.Id, t1.Revision!, t2.Id, t2.Revision!));
        Assert.That(occupied?.Outcome, Is.Not.AnyOf(LanBillEditOutcome.Applied, LanBillEditOutcome.Replayed), "Cannot transfer onto an occupied table.");
        var staleSource = await f.Api.TransferBillAsync(new(Guid.NewGuid(), first.BillId!, first.Revision!.Value, t1.Id, "stale-revision", t3.Id, t3.Revision!));
        Assert.That(staleSource?.Outcome, Is.Not.AnyOf(LanBillEditOutcome.Applied, LanBillEditOutcome.Replayed));
        Assert.That((await f.TableAsync(f.Api, 3)).Status, Is.EqualTo(DiningTableStatus.Available));

        var transfer = new LanTransferBillCommand(Guid.NewGuid(), first.BillId!, first.Revision!.Value, t1.Id, t1.Revision!, t3.Id, t3.Revision!);
        Assert.That((await f.Api.TransferBillAsync(transfer))?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        Assert.That((await f.Api.TransferBillAsync(transfer))?.Outcome, Is.EqualTo(LanBillEditOutcome.Replayed));
        var tables = await new SqliteDiningTableStore(f.Database).TablesAsync();
        Assert.That(tables.Single(item => item.Id == TableId(1)).Status, Is.EqualTo(DiningTableStatus.Available));
        Assert.That(tables.Single(item => item.Id == TableId(3)).Status, Is.EqualTo(DiningTableStatus.Occupied));
        Assert.That(tables.Single(item => item.Id == TableId(3)).CurrentOrderCode, Is.EqualTo(first.OrderCode));

        // Merge the transferred bill (table 3) into the table-2 bill.
        var firstDetail = await f.DetailAsync(f.Api, first.BillId!);
        var secondDetail = await f.DetailAsync(f.Api, second.BillId!);
        var snapshot = (await f.Api.WorkspaceSnapshotAsync())!;
        var expectedTotal = snapshot.Bills.Single(item => item.Bill.Id == first.BillId).Total + snapshot.Bills.Single(item => item.Bill.Id == second.BillId).Total;
        t2 = await f.TableAsync(f.Api, 2); t3 = await f.TableAsync(f.Api, 3);
        var merge = new LanMergeBillCommand(Guid.NewGuid(), first.BillId!, firstDetail.Bill.Revision, second.BillId!, secondDetail.Bill.Revision,
            t3.Id, t3.Revision!, t2.Id, t2.Revision!);
        Assert.That(Committed(await f.Api.MergeBillAsync(merge with { ExpectedTargetRevision = secondDetail.Bill.Revision + 7 })), Is.False);
        Assert.That(await new SqliteOpenBillStore(f.Database).ActiveAsync(), Has.Count.EqualTo(2));
        Assert.That((await f.Api.MergeBillAsync(merge))?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        Assert.That((await f.Api.MergeBillAsync(merge))?.Outcome, Is.EqualTo(LanBillEditOutcome.Replayed));
        var active = await new SqliteOpenBillStore(f.Database).ActiveAsync();
        Assert.That(active, Has.Count.EqualTo(1));
        Assert.That(active.Single().Id, Is.EqualTo(second.BillId));
        var merged = (await f.Api.WorkspaceSnapshotAsync())!.Bills.Single();
        Assert.That(merged.Total, Is.EqualTo(expectedTotal), "Merging must conserve the server-computed total.");
        Assert.That(merged.Lines.Sum(line => line.Quantity), Is.EqualTo(2));
        Assert.That((await new SqliteDiningTableStore(f.Database).TablesAsync()).Single(item => item.Id == TableId(3)).Status, Is.EqualTo(DiningTableStatus.Available));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM orders"), Is.Zero);
    }

    [Test]
    [Category("LanBillOps")]
    public async Task Windows_split_is_server_validated_idempotent_and_recoverable_after_server_restart()
    {
        await using var f = await PairFixture.CreateAsync();
        var created = await f.CreateBillAsync(f.Api, 1, (WaterId, 2));
        var detail = await f.DetailAsync(f.Api, created.BillId!);
        var t1 = await f.TableAsync(f.Api, 1);
        var t2 = await f.TableAsync(f.Api, 2);
        var fingerprint = detail.Lines[0].LineFingerprint!;
        LanSplitBillCommand Split(int quantity, LanTableSummary target, int? index = null) => new(Guid.NewGuid(), created.BillId!, detail.Bill.Revision,
            t1.Id, t1.Revision!, target.Id, target.Revision!, [new(index ?? 0, fingerprint, quantity)]);

        var counts = f.Counts();
        Assert.That(Committed(await f.Api.SplitBillAsync(Split(2, t2))), Is.False, "Moving every unit would leave an empty source bill.");
        Assert.That(Committed(await f.Api.SplitBillAsync(Split(3, t2))), Is.False, "Cannot split more than exists.");
        Assert.That(Committed(await f.Api.SplitBillAsync(Split(0, t2))), Is.False);
        Assert.That(Committed(await f.Api.SplitBillAsync(Split(1, t1))), Is.False, "Target must differ from the source table.");
        Assert.That(f.Counts(), Is.EqualTo(counts));

        var split = Split(1, t2);
        var applied = await f.Api.SplitBillAsync(split);
        Assert.That(applied?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        Assert.That((await f.Api.SplitBillAsync(split))?.Outcome, Is.EqualTo(LanBillEditOutcome.Replayed));
        var snapshot = (await f.Api.WorkspaceSnapshotAsync())!;
        Assert.That(snapshot.Bills, Has.Count.EqualTo(2));
        Assert.That(snapshot.Bills.Sum(item => item.Lines.Sum(line => line.Quantity)), Is.EqualTo(2));
        Assert.That(snapshot.Bills.All(item => item.Bill.TableId is not null), Is.True);

        // A second split onto the now-occupied table is a conflict, not a third bill.
        var occupied = await f.TableAsync(f.Api, 2);
        var current = await f.DetailAsync(f.Api, created.BillId!);
        Assert.That(Committed(await f.Api.SplitBillAsync(new(Guid.NewGuid(), created.BillId!, current.Bill.Revision, t1.Id,
            (await f.TableAsync(f.Api, 1)).Revision!, occupied.Id, occupied.Revision!, [new(0, current.Lines[0].LineFingerprint!, 1)]))), Is.False);
        Assert.That((await new SqliteOpenBillStore(f.Database).ActiveAsync()).Count, Is.EqualTo(2));

        counts = f.Counts();
        await f.RestartServerAsync();
        Assert.That(Committed(await f.Api.FindCommittedBillSplitAsync(split)), Is.True);
        Assert.That(f.Counts(), Is.EqualTo(counts));
    }

    [Test]
    [Category("LanBillOps")]
    public async Task Windows_payment_lock_blocks_edits_release_reopens_underpayment_fails_and_cleaning_needs_dining_permission()
    {
        await using var f = await PairFixture.CreateAsync();
        await f.AddLimitedStaffAsync("staff-sales", PosPermission.SalesAccess);
        using var sales = await f.LoginApiAsync("staff-sales");
        var created = await f.CreateBillAsync(f.Api, 1, (CoffeeId, 1));
        var billId = created.BillId!;

        // SalesAccess alone may not lock: the Server rejects it and the bill stays open and unchanged.
        var denied = await sales.LockBillAsync(new(Guid.NewGuid(), billId, created.Revision!.Value));
        Assert.That(denied?.Outcome, Is.Not.EqualTo(LanBillLockOutcome.Applied));
        Assert.That((await new SqliteOpenBillStore(f.Database).FindAsync(billId))!.State, Is.EqualTo(OpenBillState.Open));

        var @lock = new LanLockBillCommand(Guid.NewGuid(), billId, created.Revision!.Value);
        var locked = await f.Api.LockBillAsync(@lock);
        Assert.That(locked?.Outcome, Is.EqualTo(LanBillLockOutcome.Applied));
        Assert.That((await f.Api.LockBillAsync(@lock))?.Outcome, Is.EqualTo(LanBillLockOutcome.Replayed));
        var revision = locked!.Revision!.Value;
        Assert.That(Committed(await f.Api.ChangeBillQuantityAsync(new(Guid.NewGuid(), billId, revision, CoffeeId, 1))), Is.False, "Locked bills are not editable.");
        Assert.That(Committed(await f.Api.AddBillLineAsync(new(Guid.NewGuid(), billId, revision, WaterId, 1, "", []))), Is.False);

        // Release reopens the bill and bumps the revision; edits work again.
        var table = await f.TableAsync(f.Api, 1);
        var release = new LanReleasePaymentCommand(Guid.NewGuid(), billId, revision, table.Id, table.Revision);
        var released = await f.Api.ReleasePaymentAsync(release);
        Assert.That(released?.Outcome, Is.EqualTo(LanReleasePaymentOutcome.Applied));
        Assert.That(released!.BillState, Is.EqualTo(OpenBillState.Open));
        Assert.That((await f.Api.ReleasePaymentAsync(release))?.Outcome, Is.EqualTo(LanReleasePaymentOutcome.Replayed));
        revision = released.BillRevision!.Value;
        Assert.That((await f.Api.ChangeBillQuantityAsync(new(Guid.NewGuid(), billId, revision, CoffeeId, 1)))?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));

        // Re-lock, then an underpayment is refused with no order, session or cash movement.
        var relock = await f.Api.LockBillAsync(new(Guid.NewGuid(), billId, revision + 1));
        Assert.That(relock?.Outcome, Is.EqualTo(LanBillLockOutcome.Applied));
        var short_ = await f.Api.PayCashAsync(new(Guid.NewGuid(), billId, relock!.Revision!.Value, 1m));
        Assert.That(short_?.Outcome, Is.Not.AnyOf(LanCashPaymentOutcome.Applied, LanCashPaymentOutcome.Replayed));
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM orders"), Is.Zero);
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM payment_sessions WHERE OrderCode=?", created.OrderCode!), Is.Zero);
        var paid = await f.Api.PayCashAsync(new(Guid.NewGuid(), billId, relock.Revision!.Value, 200_000m));
        Assert.That(paid?.Outcome, Is.EqualTo(LanCashPaymentOutcome.Applied));
        Assert.That(paid!.Change, Is.EqualTo(200_000m - paid.Total));

        // A paid bill cannot be released; the table needs cleaning and only DiningManage may reopen it.
        var afterPaid = await f.TableAsync(f.Api, 1);
        Assert.That(afterPaid.Status, Is.EqualTo(DiningTableStatus.NeedsCleaning));
        Assert.That((await f.Api.ReleasePaymentAsync(new(Guid.NewGuid(), billId, paid.BillRevision!.Value, afterPaid.Id, afterPaid.Revision)))?.Outcome,
            Is.Not.AnyOf(LanReleasePaymentOutcome.Applied, LanReleasePaymentOutcome.Replayed));
        var clean = new LanCleanTableCommand(Guid.NewGuid(), afterPaid.Id, afterPaid.Revision!);
        var refused = await sales.MarkCleanAsync(clean);
        Assert.That(refused?.Outcome, Is.Not.AnyOf(LanCommandOutcome.Applied, LanCommandOutcome.Replayed));
        Assert.That((await f.TableAsync(f.Api, 1)).Status, Is.EqualTo(DiningTableStatus.NeedsCleaning));
        Assert.That((await f.Api.MarkCleanAsync(clean))?.Outcome, Is.EqualTo(LanCommandOutcome.Applied));
        Assert.That((await f.Api.MarkCleanAsync(clean))?.Outcome, Is.EqualTo(LanCommandOutcome.Replayed));
        Assert.That((await f.TableAsync(f.Api, 1)).Status, Is.EqualTo(DiningTableStatus.Available));
        var again = await f.Api.MarkCleanAsync(new(Guid.NewGuid(), afterPaid.Id, (await f.TableAsync(f.Api, 1)).Revision!));
        Assert.That(again?.Outcome, Is.Not.AnyOf(LanCommandOutcome.Applied, LanCommandOutcome.Replayed), "An already-clean table has nothing to clean.");
        Assert.That(f.Value<int>("SELECT COUNT(*) FROM orders WHERE Code=?", created.OrderCode!), Is.EqualTo(1));
    }

    [Test]
    [Category("LanBillOps")]
    public async Task Windows_workspace_event_cursor_pages_without_gaps_resyncs_on_epoch_or_future_cursor_and_survives_restart()
    {
        await using var f = await PairFixture.CreateAsync();
        var start = (await f.Api.WorkspaceSnapshotAsync())!;
        Assert.That(start.ProtocolVersion, Is.EqualTo(LanProtocol.Version));
        var created = await f.CreateBillAsync(f.Api, 1, (WaterId, 1));
        var edit = await f.Api.ChangeBillQuantityAsync(new(Guid.NewGuid(), created.BillId!, created.Revision!.Value, WaterId, 1));
        Assert.That(edit?.Outcome, Is.EqualTo(LanBillEditOutcome.Applied));
        var lockResult = await f.Api.LockBillAsync(new(Guid.NewGuid(), created.BillId!, edit!.Revision!.Value));
        Assert.That(lockResult?.Outcome, Is.EqualTo(LanBillLockOutcome.Applied));

        var all = await f.Api.WorkspaceEventsAsync(start.ServerEpoch, start.HighWatermark, 64);
        Assert.That(all!.ResyncRequired, Is.False);
        Assert.That(all.Events.Select(item => item.Sequence), Is.Ordered.Ascending.And.Unique);
        Assert.That(all.Events.All(item => item.Sequence > start.HighWatermark), Is.True);
        Assert.That(all.Events.Count(item => item.EntityId == created.BillId), Is.GreaterThanOrEqualTo(3));

        // Paging one event at a time yields exactly the same sequence (no skipped or duplicated events).
        var paged = new List<long>();
        var cursor = start.HighWatermark;
        for (var guard = 0; guard < 64; guard++)
        {
            var page = (await f.Api.WorkspaceEventsAsync(start.ServerEpoch, cursor, 1))!;
            Assert.That(page.ResyncRequired, Is.False);
            if (page.Events.Count == 0) break;
            paged.Add(page.Events[^1].Sequence);
            cursor = page.Events[^1].Sequence;
        }
        Assert.That(paged, Is.EqualTo(all.Events.Select(item => item.Sequence).ToArray()));

        var wrongEpoch = await f.Api.WorkspaceEventsAsync("not-the-server-epoch", 0, 64);
        Assert.That(wrongEpoch?.ResyncRequired, Is.True, "A Client holding another epoch must reload the full snapshot.");
        var future = await f.Api.WorkspaceEventsAsync(start.ServerEpoch, all.HighWatermark + 1_000, 64);
        Assert.That(future?.ResyncRequired, Is.True, "A cursor from the future can only come from a different history.");

        var snapshot = (await f.Api.WorkspaceSnapshotAsync())!;
        Assert.That(snapshot.HighWatermark, Is.GreaterThanOrEqualTo(all.Events[^1].Sequence));
        Assert.That(snapshot.Bills.Single().Bill.State, Is.EqualTo(OpenBillState.PaymentInProgress));
        Assert.That(snapshot.Bills.Single().Bill.Revision, Is.EqualTo(lockResult!.Revision));

        await f.RestartServerAsync();
        var resumed = await f.Api.WorkspaceEventsAsync(snapshot.ServerEpoch, snapshot.HighWatermark, 64);
        Assert.That(resumed!.ResyncRequired, Is.False, "The journal epoch is durable across a Server restart.");
        Assert.That((await f.Api.WorkspaceSnapshotAsync())!.ServerEpoch, Is.EqualTo(snapshot.ServerEpoch));
    }

    [Test]
    [Category("LanBillOps")]
    public async Task Windows_malformed_oversized_and_wrong_type_command_bodies_are_rejected_without_server_writes()
    {
        await using var f = await PairFixture.CreateAsync();
        var created = await f.CreateBillAsync(f.Api, 1, (WaterId, 1));
        var before = f.Counts();
        // Read-style POSTs accept an empty cursor/body; every command and receipt route must validate its body.
        var mutationRoutes = BusinessPostRoutes.Where(route =>
            route is not ("api/v2/workspace/events" or "api/v1/bills/detail" or "api/v1/bills/events")).ToArray();
        Assert.That(mutationRoutes, Has.Length.GreaterThanOrEqualTo(30));
        var payloads = new Dictionary<string, Func<HttpContent>>
        {
            ["empty-object"] = () => JsonContent.Create(new { }),
            ["not-json"] = () => new StringContent("{ definitely not json", Encoding.UTF8, "application/json"),
            ["wrong-types"] = () => new StringContent("""{"commandId":42,"billId":{},"expectedRevision":"x","lines":"y"}""", Encoding.UTF8, "application/json"),
            ["oversized"] = () => new StringContent("{\"note\":\"" + new string('x', 2_000_000) + "\"}", Encoding.UTF8, "application/json"),
            ["null"] = () => new StringContent("null", Encoding.UTF8, "application/json")
        };
        foreach (var route in mutationRoutes)
            foreach (var (name, content) in payloads)
            {
                using var body = content();
                try
                {
                    using var response = await f.Raw.PostAsync(route, body);
                    Assert.That((int)response.StatusCode, Is.InRange(400, 499), $"{route} with {name} must be a handled client error, not success or a Server fault.");
                }
                catch (HttpRequestException) when (name == "oversized")
                {
                    // Dropping the connection of an oversized upload is a valid refusal; the health check below proves the host survived.
                }
            }
        Assert.That(f.Counts(), Is.EqualTo(before));
        Assert.That((await f.DetailAsync(f.Api, created.BillId!)).Bill.Revision, Is.EqualTo(created.Revision));
        // The Server remains healthy after the abuse.
        using var health = await f.NewRaw().GetAsync("api/v1/health");
        Assert.That(health.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }
}
