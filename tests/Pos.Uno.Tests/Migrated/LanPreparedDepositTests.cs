using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// The Server-side half of the LAN deposit capability: a booking deposit is applied to the session the Server
/// prepared, with a durable exact-intent receipt and the same bill/session CAS the settlement path uses.
/// </summary>
public sealed class LanPreparedDepositTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>A prepared (locked, session open) bill whose cart carries a table reservation, plus a deposit.</summary>
    private static async Task<(string Path, SqliteOrderStore Orders, SqliteOpenBillStore Bills, LanPrepareCheckoutCommand Prepared,
        LanCheckoutPreparationResult Session, string ReservationId)> Fixture(decimal deposit = 50_000m)
    {
        var path = Path.Combine(Path.GetTempPath(), $"deposit-{Guid.NewGuid():N}.db");
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
        await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
        var bills = new SqliteOpenBillStore(path);
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Area"));
        await tables.SaveTableAsync(new("table", "area", "Table"));
        var table = (await tables.TablesAsync()).Single();
        var reservationId = Guid.NewGuid();
        var reserved = await new SqliteLanTableReservationStore(path).ReserveAsync(
            new(reservationId, table.Id, table.UpdatedAt!.Value.ToString("O")), "actor", "shift");
        var draft = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 2, [], "")],
            TableId: table.Id, ExpectedTableRevision: reserved.TableRevision, ReservationId: reservationId);
        var saved = await bills.SaveDraftBillAsync(draft, "actor", "shift");
        Assert.Equal(LanDraftBillOutcome.Applied, saved.Outcome);
        var revision = (await tables.TablesAsync()).Single().UpdatedAt!.Value.ToString("O");
        var prepare = new LanPrepareCheckoutCommand(Guid.NewGuid(), saved.BillId!, saved.Revision!.Value, "table", revision);
        var orders = new SqliteOrderStore(path);
        var prepared = await bills.PrepareCheckoutAsync(prepare, "actor", "Actor", "shift");
        Assert.Equal(LanCheckoutPreparationOutcome.Applied, prepared.Outcome);
        if (deposit > 0m)
        {
            // A booking (reservations domain) carries the deposit; a LAN table reservation is a different record, so
            // the deposit command names the booking explicitly.
            var bookings = new SqliteReservationStore(path);
            var startsAt = DateTimeOffset.Now.AddHours(1);
            var booking = Reservation.Create(ReservationKind.Booking, startsAt, startsAt.AddHours(2), 2,
                "Khách E2E", "0900000000", ReservationSource.Phone);
            await bookings.SaveAsync(booking, "actor", false, "");
            var recorded = await bookings.RecordDepositAsync(DepositEntryType.Received,
                new(booking.Id, deposit, DepositTenderMethod.Cash, $"seed-{booking.Id}"), "actor", "Actor", "shift");
            Assert.Equal(deposit, recorded.Amount);
            return (path, orders, bills, prepare, prepared, booking.Id);
        }
        return (path, orders, bills, prepare, prepared, reservationId.ToString("N"));
    }

    [Fact]
    public async Task Deposit_is_applied_to_the_prepared_session_without_touching_cash_or_creating_an_order()
    {
        var f = await Fixture();
        try
        {
            var locked = (await f.Bills.FindAsync(f.Prepared.BillId))!;
            var session = f.Session.Session!;
            var command = new LanApplyDepositCommand(Guid.NewGuid(), locked.Id, locked.Revision, session.Id,
                session.Version, f.ReservationId);

            var applied = await f.Orders.ApplyPreparedDepositAsync(command, "actor", "shift");

            Assert.Equal(LanCashPaymentOutcome.Applied, applied.Outcome);
            Assert.Equal(locked.OrderCode, applied.OrderCode);
            // The deposit is capped by what the session still needs: 2 x 20.000 + VAT 8% = 43.200.
            Assert.Equal(43_200m, applied.AppliedAmount);
            var updated = JsonSerializer.Deserialize<PaymentSession>(applied.SessionJson!, Json)!;
            var line = Assert.Single(updated.Lines);
            Assert.Equal(PaymentMethod.DepositCredit, line.Method);
            Assert.Equal(43_200m, line.Amount);
            Assert.Equal(f.ReservationId, line.Reference);
            Assert.Equal(PaymentLineStatus.Succeeded, line.Status);
            // The Server stored the same session, still unpaid, with no order and no drawer effect.
            var stored = await f.Orders.FindPaymentSessionAsync(locked.OrderCode);
            Assert.Equal(updated.Version, stored!.Version);
            Assert.Equal(43_200m, stored.PaidAmount);
            // A deposit that covers the remaining funds the session (Paid), but it is a liability line only: no
            // order exists and the bill is still locked for payment, so nothing was sold yet.
            Assert.Equal(PaymentSessionStatus.Paid, stored.Status);
            Assert.Equal(OpenBillState.PaymentInProgress, (await f.Bills.FindAsync(locked.Id))!.State);
        }
        finally { try { File.Delete(f.Path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Deposit_replays_the_same_receipt_and_refuses_a_changed_intent_or_another_actor()
    {
        var f = await Fixture();
        try
        {
            var locked = (await f.Bills.FindAsync(f.Prepared.BillId))!;
            var session = f.Session.Session!;
            var command = new LanApplyDepositCommand(Guid.NewGuid(), locked.Id, locked.Revision, session.Id,
                session.Version, f.ReservationId);
            var applied = await f.Orders.ApplyPreparedDepositAsync(command, "actor", "shift");
            Assert.Equal(LanCashPaymentOutcome.Applied, applied.Outcome);

            // Exact replay: same receipt, and the session is not debited twice.
            var replay = await f.Orders.ApplyPreparedDepositAsync(command, "actor", "shift");
            Assert.Equal(LanCashPaymentOutcome.Replayed, replay.Outcome);
            Assert.Equal(applied.AppliedAmount, replay.AppliedAmount);
            Assert.Single(JsonSerializer.Deserialize<PaymentSession>(replay.SessionJson!, Json)!.Lines);

            // Same UUID, different intent: refused without applying anything.
            var changed = command with { ReservationId = Guid.NewGuid().ToString("N") };
            Assert.Equal(LanCashPaymentOutcome.ChangedIntent,
                (await f.Orders.ApplyPreparedDepositAsync(changed, "actor", "shift")).Outcome);

            // Another actor/shift cannot read or replay the receipt.
            Assert.Null(await f.Orders.FindPreparedDepositAsync(command, "someone-else", "shift"));
            Assert.Null(await f.Orders.FindPreparedDepositAsync(command, "actor", "other-shift"));
            Assert.NotNull(await f.Orders.FindPreparedDepositAsync(command, "actor", "shift"));
        }
        finally { try { File.Delete(f.Path); } catch (IOException) { } }
    }

    [Fact]
    public async Task Deposit_is_refused_when_the_intent_is_stale_malformed_or_has_no_balance()
    {
        var f = await Fixture(deposit: 0m);
        try
        {
            var locked = (await f.Bills.FindAsync(f.Prepared.BillId))!;
            var session = f.Session.Session!;

            // Malformed intents never reach storage.
            Assert.Equal(LanCashPaymentOutcome.Invalid,
                (await f.Orders.ApplyPreparedDepositAsync(new LanApplyDepositCommand(Guid.Empty, locked.Id,
                    locked.Revision, session.Id, session.Version, f.ReservationId), "actor", "shift")).Outcome);
            Assert.Equal(LanCashPaymentOutcome.Invalid,
                (await f.Orders.ApplyPreparedDepositAsync(new LanApplyDepositCommand(Guid.NewGuid(), locked.Id,
                    locked.Revision, session.Id, session.Version, "  "), "actor", "shift")).Outcome);
            Assert.Equal(LanCashPaymentOutcome.Invalid,
                (await f.Orders.ApplyPreparedDepositAsync(new LanApplyDepositCommand(Guid.NewGuid(), locked.Id,
                    locked.Revision, session.Id, session.Version, f.ReservationId), "", "shift")).Outcome);
            Assert.Null(await f.Orders.FindPreparedDepositAsync(new LanApplyDepositCommand(Guid.NewGuid(), locked.Id,
                locked.Revision, session.Id, session.Version, "  "), "actor", "shift"));

            // Well-formed but stale: the bill revision and the session version are both part of the CAS.
            Assert.Equal(LanCashPaymentOutcome.Conflict,
                (await f.Orders.ApplyPreparedDepositAsync(new LanApplyDepositCommand(Guid.NewGuid(), locked.Id,
                    locked.Revision + 1, session.Id, session.Version, f.ReservationId), "actor", "shift")).Outcome);
            Assert.Equal(LanCashPaymentOutcome.Conflict,
                (await f.Orders.ApplyPreparedDepositAsync(new LanApplyDepositCommand(Guid.NewGuid(), locked.Id,
                    locked.Revision, session.Id, session.Version + 1, f.ReservationId), "actor", "shift")).Outcome);
            Assert.Equal(LanCashPaymentOutcome.Missing,
                (await f.Orders.ApplyPreparedDepositAsync(new LanApplyDepositCommand(Guid.NewGuid(), "no-such-bill",
                    1, session.Id, session.Version, f.ReservationId), "actor", "shift")).Outcome);

            // A booking with no available deposit is a typed refusal, never a zero-value application.
            var empty = await f.Orders.ApplyPreparedDepositAsync(new LanApplyDepositCommand(Guid.NewGuid(), locked.Id,
                locked.Revision, session.Id, session.Version, f.ReservationId), "actor", "shift");
            Assert.Equal(LanCashPaymentOutcome.Invalid, empty.Outcome);
            Assert.Equal(0m, empty.AppliedAmount);
            Assert.Empty((await f.Orders.FindPaymentSessionAsync(locked.OrderCode))!.Lines);
        }
        finally { try { File.Delete(f.Path); } catch (IOException) { } }
    }
}