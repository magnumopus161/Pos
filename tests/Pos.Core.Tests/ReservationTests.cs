using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class ReservationTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pos-reservation-{Guid.NewGuid():N}.db3");
    private readonly DateTimeOffset _start = new(2026, 9, 8, 18, 0, 0, TimeSpan.FromHours(7));

    [Fact]
    public async Task Booking_conflicts_require_override_reason_and_audit_while_search_masks_phone_after_restart()
    {
        var store = new SqliteReservationStore(_path);
        var first = Reservation.Create(ReservationKind.Booking, _start, _start.AddHours(2), 4, "Nguyễn An", "0901234567",
            ReservationSource.Phone, tableId: "table-1", tableName: "Bàn 1");
        await store.SaveAsync(first, "manager", false, "");
        await store.SaveAsync(first with { Status = ReservationStatus.Completed, CreatedAt = _start.AddYears(-1) }, "manager", false, "");
        var preserved = await store.FindAsync(first.Id);
        Assert.Equal(ReservationStatus.Booked, preserved!.Status);
        Assert.NotEqual(_start.AddYears(-1), preserved.CreatedAt);
        var second = Reservation.Create(ReservationKind.Booking, _start.AddMinutes(30), _start.AddHours(3), 2, "Trần Bình", "0911222333",
            ReservationSource.Social, tableId: "table-1", tableName: "Bàn 1");

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(second, "cashier", false, ""));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(second, "manager", true, ""));
        await store.SaveAsync(second, "manager", true, "Khách VIP chấp nhận ghép bàn");

        var restarted = new SqliteReservationStore(_path);
        var rows = await restarted.TimelineAsync(DateOnly.FromDateTime(_start.DateTime), "223");
        var row = Assert.Single(rows);
        Assert.Equal("Trần Bình", row.CustomerName);
        Assert.DoesNotContain("0911222333", row.MaskedPhone);
        Assert.EndsWith("333", row.MaskedPhone);
        var audit = await restarted.AuditAsync(second.Id);
        Assert.Contains(audit, x => x.Action == ReservationAuditAction.ConflictOverridden && x.Reason == "Khách VIP chấp nhận ghép bàn");
    }

    [Fact]
    public async Task Lifecycle_enforces_legal_transitions_and_seating_atomically_occupies_available_table()
    {
        var dining = new SqliteDiningTableStore(_path);
        var area = DiningArea.Create("Tầng trệt");
        await dining.SaveAreaAsync(area);
        var table = DiningTable.Create(area.Id, "Bàn 2", 4);
        await dining.SaveTableAsync(table);
        var store = new SqliteReservationStore(_path);
        var booking = Reservation.Create(ReservationKind.Booking, _start, _start.AddHours(2), 3, "Lê Chi", "0987654321", ReservationSource.Phone);
        await store.SaveAsync(booking, "manager", false, "");

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.TransitionAsync(new(booking.Id, ReservationStatus.Completed), "manager"));
        await store.TransitionAsync(new(booking.Id, ReservationStatus.Confirmed), "manager");
        await store.TransitionAsync(new(booking.Id, ReservationStatus.Arrived), "manager");
        var reservedCode = $"ORD-{DateTime.Today:yyMMdd}-001";
        var seated = await store.TransitionAsync(new(booking.Id, ReservationStatus.Seated, TableId: table.Id,
            TableName: table.Name, AreaId: area.Id, AreaName: area.Name, OrderCode: reservedCode), "manager");

        Assert.Equal(ReservationStatus.Seated, seated.Status);
        var persistedTable = Assert.Single(await dining.TablesAsync());
        Assert.Equal(DiningTableStatus.Occupied, persistedTable.Status);
        Assert.Equal(reservedCode, persistedTable.CurrentOrderCode);
        Assert.Equal($"ORD-{DateTime.Today:yyMMdd}-002", await new SqliteOrderStore(_path).NextCodeAsync());
    }

    [Fact]
    public async Task Deposit_ledger_is_idempotent_reconciles_cash_and_never_becomes_sales_revenue()
    {
        var store = new SqliteReservationStore(_path);
        var booking = Reservation.Create(ReservationKind.Booking, _start, _start.AddHours(2), 2, "Phạm Dung", "0909000111", ReservationSource.Phone);
        await store.SaveAsync(booking, "manager", false, "");
        var receive = new DepositCommand(booking.Id, 100_000m, DepositTenderMethod.Cash, "deposit-receive-1", Reason: "Giữ bàn");

        var first = await store.RecordDepositAsync(DepositEntryType.Received, receive, "manager", "Quản lý", "shift-1");
        var replay = await store.RecordDepositAsync(DepositEntryType.Received, receive, "manager", "Quản lý", "shift-1");
        await store.RecordDepositAsync(DepositEntryType.Refunded,
            new(booking.Id, 20_000m, DepositTenderMethod.Cash, "deposit-refund-1", Reason: "Giảm số khách"), "manager", "Quản lý", "shift-1");
        await store.RecordDepositAsync(DepositEntryType.Forfeited,
            new(booking.Id, 10_000m, DepositTenderMethod.Cash, "deposit-forfeit-1", Reason: "No-show một phần"), "manager", "Quản lý", "shift-1");

        Assert.Equal(first.Id, replay.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.RecordDepositAsync(DepositEntryType.Received,
            receive with { Amount = 99_000m }, "manager", "Quản lý", "shift-1"));
        Assert.Equal(70_000m, await store.DepositBalanceAsync(booking.Id));
        Assert.Equal(3, (await store.DepositsAsync(booking.Id)).Count);
        var cash = await new SqliteCashLedgerStore(_path).BySessionAsync("shift-1");
        Assert.Equal(80_000m, cash.Sum(x => x.ExpectedCashDelta));
        Assert.DoesNotContain(cash, x => x.Type == CashMovementType.CashSale);
    }

    [Fact]
    public async Task Reservation_service_requires_reference_for_electronic_deposit()
    {
        var users = new SqliteUserStore(_path);
        var auth = new AuthSession(users, new SqliteWorkSessionStore(_path), new Pbkdf2PasswordHasher());
        Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "StrongPass!1")).Success);
        Assert.True((await auth.LoginAsync("admin", "StrongPass!1")).Success);
        Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 0)).Success);
        var service = new ReservationService(new SqliteReservationStore(_path), auth);
        var booking = Reservation.Create(ReservationKind.Booking, _start, _start.AddHours(2), 2, "Khách", "0901234567", ReservationSource.Phone);
        await service.SaveAsync(new ReservationSaveCommand(booking));

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.ReceiveDepositAsync(
            new(booking.Id, 10_000m, DepositTenderMethod.BankTransfer, "electronic-no-reference")));
        Assert.Equal(0m, await service.DepositBalanceAsync(booking.Id));
    }

    [Fact]
    public async Task Reservation_service_denies_unauthenticated_reads_and_writes()
    {
        var auth = new AuthSession(new SqliteUserStore(_path), new SqliteWorkSessionStore(_path), new Pbkdf2PasswordHasher());
        var service = new ReservationService(new SqliteReservationStore(_path), auth);
        var booking = Reservation.Create(ReservationKind.Booking, _start, _start.AddHours(2), 2, "Khách", "0901234567", ReservationSource.Phone);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.TimelineAsync(DateOnly.FromDateTime(_start.DateTime)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SaveAsync(new ReservationSaveCommand(booking)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ReceiveDepositAsync(new(booking.Id, 10_000m, DepositTenderMethod.Cash, "unauthorized")));
        Assert.Empty(await new SqliteReservationStore(_path).TimelineAsync(DateOnly.FromDateTime(_start.DateTime)));
    }

    [Fact]
    public async Task Paid_checkout_atomically_applies_deposit_credit_and_rejects_over_application()
    {
        var reservations = new SqliteReservationStore(_path);
        var booking = Reservation.Create(ReservationKind.Booking, _start, _start.AddHours(2), 2, "Võ Em", "0908111222", ReservationSource.Phone);
        await reservations.SaveAsync(booking, "manager", false, "");
        await reservations.RecordDepositAsync(DepositEntryType.Received,
            new(booking.Id, 30_000m, DepositTenderMethod.BankTransfer, "receive-30", "BANK-1"), "manager", "Quản lý", "shift-1");

        var orders = new SqliteOrderStore(_path);
        var cart = CartFor(booking, 100_000m);
        var session = PaymentSession.Create("ORD-DEPOSIT-1", cart.Total, "cashier", "Thu ngân", "shift-1", _start, cart.PaymentSnapshotKey())
            .AddSucceededDeposit(booking.Id, 30_000m, _start)
            .AddSucceededCash(cart.Total - 30_000m, cart.Total - 30_000m, _start);
        var order = Order.FromPaymentSession(cart, "ORD-DEPOSIT-1", _start, session);
        var faultingOrders = new SqliteOrderStore(_path, new WithinTransactionFault());
        await Assert.ThrowsAsync<InvalidOperationException>(() => faultingOrders.SavePaidAsync(order, session));
        Assert.Equal(30_000m, await reservations.DepositBalanceAsync(booking.Id));
        Assert.Empty(await orders.ByDateAsync(DateOnly.FromDateTime(_start.DateTime)));

        await orders.SavePaidAsync(order, session);
        Assert.Equal(0m, await reservations.DepositBalanceAsync(booking.Id));
        var persistedOrder = (await orders.ByDateAsync(DateOnly.FromDateTime(_start.DateTime))).Single();
        Assert.Equal(booking.CustomerName, persistedOrder.Customer);
        Assert.Equal(booking.Id, persistedOrder.ReservationSnapshot?.Id);
        Assert.Equal(cart.Total, persistedOrder.Total);
        Assert.Contains(await reservations.DepositsAsync(booking.Id), x => x.Type == DepositEntryType.Applied && x.OrderCode == order.Code);

        var secondCart = CartFor(booking, 50_000m);
        var invalidSession = PaymentSession.Create("ORD-DEPOSIT-2", secondCart.Total, "cashier", "Thu ngân", "shift-1", _start, secondCart.PaymentSnapshotKey())
            .AddSucceededDeposit(booking.Id, 10_000m, _start)
            .AddSucceededCash(secondCart.Total - 10_000m, secondCart.Total - 10_000m, _start);
        var invalidOrder = Order.FromPaymentSession(secondCart, "ORD-DEPOSIT-2", _start, invalidSession);
        await Assert.ThrowsAsync<InvalidOperationException>(() => orders.SavePaidAsync(invalidOrder, invalidSession));
        Assert.DoesNotContain(await orders.ByDateAsync(DateOnly.FromDateTime(_start.DateTime)), x => x.Code == "ORD-DEPOSIT-2");

        var otherBooking = Reservation.Create(ReservationKind.Booking, _start.AddHours(3), _start.AddHours(4), 2,
            "Khách khác", "0907000111", ReservationSource.Phone);
        await reservations.SaveAsync(otherBooking, "manager", false, "");
        await reservations.RecordDepositAsync(DepositEntryType.Received,
            new(otherBooking.Id, 10_000m, DepositTenderMethod.BankTransfer, "other-receive", "BANK-2"), "manager", "Quản lý", "shift-1");
        var foreignSession = PaymentSession.Create("ORD-DEPOSIT-3", secondCart.Total, "cashier", "Thu ngân", "shift-1", _start, secondCart.PaymentSnapshotKey())
            .AddSucceededDeposit(otherBooking.Id, 10_000m, _start)
            .AddSucceededCash(secondCart.Total - 10_000m, secondCart.Total - 10_000m, _start);
        var foreignOrder = Order.FromPaymentSession(secondCart, "ORD-DEPOSIT-3", _start, foreignSession);
        await Assert.ThrowsAsync<InvalidOperationException>(() => orders.SavePaidAsync(foreignOrder, foreignSession));
        Assert.Equal(10_000m, await reservations.DepositBalanceAsync(otherBooking.Id));
        Assert.DoesNotContain(await orders.ByDateAsync(DateOnly.FromDateTime(_start.DateTime)), x => x.Code == "ORD-DEPOSIT-3");
    }

    private sealed class WithinTransactionFault : IOrderCommitFaultInjector
    {
        public void ThrowIfRequested(OrderCommitFaultPoint point)
        {
            if (point == OrderCommitFaultPoint.WithinTransaction) throw new InvalidOperationException("fault after deposit application");
        }
    }

    private static Cart CartFor(Reservation booking, decimal price)
    {
        var cart = new Cart();
        cart.Add(new Product("p-booking", "Set booking", price, "Đồ uống"));
        cart.AttachReservation(new(booking.Id, booking.CustomerName, booking.MaskedPhone, booking.TableId, booking.TableName,
            booking.AreaId, booking.AreaName, 30_000m));
        return cart;
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(_path)!, Path.GetFileName(_path) + "*"))
            try { File.Delete(file); } catch { }
    }
}
