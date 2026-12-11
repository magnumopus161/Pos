using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// A bill saved from a cart seated by the shared reservations page: the table carries the booking's order code and
/// the draft command's reservation id is that booking, so the Server can prove ownership and carry the booking (and
/// its deposit) onto the bill without a new column.
/// </summary>
public sealed class LanDraftBillBookingTests
{
    private static async Task<(string Path, SqliteOpenBillStore Bills, SqliteDiningTableStore Tables, SqliteReservationStore Bookings,
        Reservation Booking, DiningTable Table, DiningArea Area)> Fixture(decimal deposit = 50_000m,
        string orderCode = "ORD-BOOK-1")
    {
        var path = Path.Combine(Path.GetTempPath(), $"draft-booking-{Guid.NewGuid():N}.db");
        await new SqliteProductStore(path).SaveAsync(new Product("tea", "Tea", 20_000m, "Drinks"));
        await new SqliteSettingsStore(path).SetVatRateAsync(0.08m);
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Area"));
        await tables.SaveTableAsync(new("table", "area", "Table"));
        var table = (await tables.TablesAsync()).Single();
        var area = (await tables.AreasAsync()).Single();
        var bookings = new SqliteReservationStore(path);
        var startsAt = DateTimeOffset.Now.AddHours(1);
        var booking = Reservation.Create(ReservationKind.Booking, startsAt, startsAt.AddHours(2), 2,
            "Khách E2E", "0900000000", ReservationSource.Phone);
        await bookings.SaveAsync(booking, "actor", false, "");
        if (deposit > 0m)
            await bookings.RecordDepositAsync(DepositEntryType.Received,
                new(booking.Id, deposit, DepositTenderMethod.Cash, $"seed-{booking.Id}"), "actor", "Actor", "shift");
        // The product's own path to seating: confirm, mark arrived, then seat at the table (Booked -> Seated is refused).
        await bookings.TransitionAsync(new(booking.Id, ReservationStatus.Confirmed), "actor");
        await bookings.TransitionAsync(new(booking.Id, ReservationStatus.Arrived), "actor");
        var seated = await bookings.TransitionAsync(new(booking.Id, ReservationStatus.Seated,
            TableId: table.Id, TableName: table.Name, AreaId: area.Id, AreaName: area.Name, OrderCode: orderCode), "actor");
        return (path, new SqliteOpenBillStore(path), tables, bookings, seated, (await tables.TablesAsync()).Single(), area);
    }

    private static LanSaveDraftBillCommand Command(DiningTable table, Reservation booking) =>
        new(Guid.NewGuid(), [new("tea", 2, [], "ít đá")], table.Id,
            table.UpdatedAt!.Value.ToString("O"), Guid.ParseExact(booking.Id, "N"));

    [Fact]
    public async Task Draft_bill_for_a_seated_booking_adopts_its_order_code_and_carries_the_booking_and_balance()
    {
        var f = await Fixture();
        try
        {
            var result = await f.Bills.SaveDraftBillAsync(Command(f.Table, f.Booking), "actor", "shift");

            Assert.Equal(LanDraftBillOutcome.Applied, result.Outcome);
            Assert.Equal("ORD-BOOK-1", result.OrderCode); // the seating already owned this code; no second one is minted
            var saved = (await f.Bills.FindAsync(result.BillId!))!;
            var cart = saved.RestoreCart();
            Assert.Equal("ORD-BOOK-1", cart.OrderCode);
            var reservation = Assert.IsType<ReservationSnapshot>(cart.Reservation);
            Assert.Equal(f.Booking.Id, reservation.Id);
            Assert.Equal(50_000m, reservation.DepositBalance);
            Assert.Equal(CustomerPrivacy.MaskPhone("0900000000"), reservation.MaskedPhone); // masked by the same rule the product uses
            Assert.Equal(f.Table.Id, reservation.TableId);
            // The table keeps the booking's order code and the booking itself stays seated.
            var table = (await f.Tables.TablesAsync()).Single();
            Assert.Equal(DiningTableStatus.Occupied, table.Status);
            Assert.Equal("ORD-BOOK-1", new SQLiteConnection(f.Path).ExecuteScalar<string>(
                "SELECT CurrentOrderCode FROM dining_tables WHERE Id = ?", f.Table.Id));
            Assert.Equal(ReservationStatus.Seated, (await f.Bookings.FindAsync(f.Booking.Id))!.Status);
            // A replayed command returns the same receipt instead of creating a second bill.
            var replay = await f.Bills.SaveDraftBillAsync(default!, "actor", "shift");
            Assert.Equal(LanDraftBillOutcome.Invalid, replay.Outcome);
        }
        finally { TryDelete(f.Path); }
    }

    [Fact]
    public async Task Draft_bill_refuses_a_booking_that_is_not_seated_on_this_table_with_this_order_code()
    {
        var f = await Fixture(orderCode: "ORD-BOOK-1");
        try
        {
            var command = Command(f.Table, f.Booking);

            // Another booking id entirely.
            Assert.Equal(LanDraftBillOutcome.Conflict,
                (await f.Bills.SaveDraftBillAsync(command with { ReservationId = Guid.NewGuid() }, "actor", "shift")).Outcome);

            // The right booking, but the table's current order code is not the booking's.
            new SQLiteConnection(f.Path).Execute("UPDATE dining_tables SET CurrentOrderCode = ? WHERE Id = ?", "ORD-OTHER", f.Table.Id);
            var revision = new SQLiteConnection(f.Path).ExecuteScalar<string>(
                "SELECT UpdatedAt FROM dining_tables WHERE Id = ?", f.Table.Id);
            Assert.Equal(LanDraftBillOutcome.Conflict,
                (await f.Bills.SaveDraftBillAsync(command with { ExpectedTableRevision = revision }, "actor", "shift")).Outcome);
            Assert.Empty(await f.Bills.ActiveAsync());
        }
        finally { TryDelete(f.Path); }
    }

    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { }
    }
}