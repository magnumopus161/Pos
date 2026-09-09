using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class BillOperationTests
{
    private static Cart Cart(string code, int quantity = 3)
    {
        var cart = new Cart();
        cart.AssignOrderCode(code);
        cart.AddConfigured(new Product("tea", "Trà", 20_000m, "Tea"), [new("size", "Size", "l", "L", 5_000m)], "ít đá", quantity);
        return cart;
    }
    private static string PathForTest() => Path.Combine(Path.GetTempPath(), $"bill-ops-{Guid.NewGuid():N}.db");

    [Fact]
    public void Split_and_merge_preserve_money_and_option_snapshots_without_mutating_original()
    {
        var cart = Cart("A");
        cart.ApplyAdjustment(new("d", PriceAdjustmentSource.Manual, PriceAdjustmentKind.FixedAmount, "Giảm", 1001, 1001));
        var original = OpenBill.Capture("A", cart);
        var split = BillOperations.Split(original, new Dictionary<int, int> { [0] = 1 }, "B");
        Assert.Equal(333, split.Target.RestoreCart().DiscountTotal);
        Assert.Equal(668, split.Source.RestoreCart().DiscountTotal);
        var merged = BillOperations.Merge(split.Source, [split.Target]).RestoreCart();
        Assert.Equal(cart.Subtotal, merged.Subtotal);
        Assert.Equal(cart.DiscountTotal, merged.DiscountTotal);
        Assert.Equal(cart.Total, merged.Total);
        Assert.Equal(3, original.RestoreCart().ItemCount);
        Assert.All(merged.Lines, line => Assert.Equal("L", Assert.Single(line.SelectedOptions).ValueLabel));
    }

    [Fact]
    public void Split_rejects_bad_quantity_empty_source_locked_and_reserved_discounts()
    {
        var cart = Cart("A");
        var bill = OpenBill.Capture("A", cart);
        foreach (var quantity in new[] { -1, 0, 3, 4 })
            Assert.Throws<InvalidOperationException>(() => BillOperations.Split(bill, new Dictionary<int, int> { [0] = quantity }, "B"));
        Assert.Throws<InvalidOperationException>(() => BillOperations.Split(bill with { State = OpenBillState.Paid }, new Dictionary<int, int> { [0] = 1 }, "B"));
        cart.ApplyAdjustment(new("coupon", PriceAdjustmentSource.Coupon, PriceAdjustmentKind.FixedAmount, "Coupon", 1000, 1000));
        Assert.Throws<InvalidOperationException>(() => BillOperations.Split(OpenBill.Capture("A", cart), new Dictionary<int, int> { [0] = 1 }, "B"));
    }

    [Fact]
    public async Task Split_merge_transfer_are_atomic_audited_and_survive_restart_without_resending_kitchen()
    {
        var path = PathForTest();
        var store = new SqliteOpenBillStore(path);
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("t1", "area", "Bàn 1"));
        await tables.SaveTableAsync(new("t2", "area", "Bàn 2"));
        var cart = Cart("A");
        cart.AttachDiningTable(new("t1", "Bàn 1", "area", "Trệt"));
        var saved = await store.SaveAsync(OpenBill.Capture("A", cart), "cashier", "shift");
        var kitchen = new SqliteKitchenTicketStore(path);
        var stations = await kitchen.StationsAsync();
        await kitchen.SaveTicketsAsync(KitchenTicket.FromCart(cart, stations, "A", "cashier", history: []));
        var split = await store.SplitAsync(new(saved.Id, saved.Revision), new Dictionary<int, int> { [0] = 1 }, "cashier", "shift");
        Assert.Empty(KitchenTicket.FromCart(split.Source.RestoreCart(), stations, "A", "cashier", history: await kitchen.TicketsByOrderAsync("A")));
        Assert.Empty(KitchenTicket.FromCart(split.Target.RestoreCart(), stations, split.Target.OrderCode, "cashier", history: await kitchen.TicketsByOrderAsync(split.Target.OrderCode)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SplitAsync(new(saved.Id, saved.Revision), new Dictionary<int, int> { [0] = 1 }, "cashier"));
        var moved = await store.TransferAsync(new(split.Target.Id, split.Target.Revision), "t2", "cashier", "shift");
        var merged = await store.MergeAsync(new(split.Source.Id, split.Source.Revision), [new(moved.Id, moved.Revision)], "cashier", "shift");
        Assert.Equal(cart.Total, merged.RestoreCart().Total);
        Assert.Empty(KitchenTicket.FromCart(merged.RestoreCart(), stations, "A", "cashier", history: await kitchen.TicketsByOrderAsync("A")));
        Assert.Equal(DiningTableStatus.Available, (await tables.TablesAsync()).Single(table => table.Id == "t2").Status);
        Assert.Equal(merged, Assert.Single(await new SqliteOpenBillStore(path).ActiveAsync()));
        var audits = await tables.AuditEventsAsync();
        Assert.Equal(3, audits.Count);
        Assert.All(audits, audit => { Assert.Equal("cashier", audit.ActorId); Assert.Equal("shift", audit.WorkSessionId); Assert.NotNull(audit.SourceOrderCode); Assert.NotNull(audit.TargetOrderCode); });
        Assert.Contains(await kitchen.RecentTicketsAsync(), ticket => ticket.Kind == KitchenTicketKind.Routing);
        Assert.Equal(3, (await kitchen.RecentTicketsAsync()).Single(ticket => ticket.Kind == KitchenTicketKind.New).Lines[0].Quantity);
    }

    [Fact]
    public async Task Payment_store_locks_bill_atomically_and_stale_checkout_cannot_charge_after_split()
    {
        var path = PathForTest();
        var bills = new SqliteOpenBillStore(path);
        var orders = new SqliteOrderStore(path);
        var cart = Cart("A");
        var saved = await bills.SaveAsync(OpenBill.Capture("A", cart), "cashier");
        var session = PaymentSession.Create("A", cart.Total, "cashier", "Thu ngân", "shift", snapshotKey: cart.PaymentSnapshotKey());
        var split = await bills.SplitAsync(new("A", saved.Revision), new Dictionary<int, int> { [0] = 1 }, "cashier");
        await Assert.ThrowsAsync<InvalidOperationException>(() => orders.SavePaymentSessionAsync(session));
        Assert.Null(await orders.FindPaymentSessionAsync("A"));
        cart = split.Source.RestoreCart();
        session = PaymentSession.Create("A", cart.Total, "cashier", "Thu ngân", "shift", snapshotKey: cart.PaymentSnapshotKey());
        await orders.SavePaymentSessionAsync(session);
        var locked = (await bills.FindAsync("A"))!;
        Assert.Equal(OpenBillState.PaymentInProgress, locked.State);
        await Assert.ThrowsAsync<InvalidOperationException>(() => bills.MergeAsync(new("A", locked.Revision), [new(split.Target.Id, split.Target.Revision)], "cashier"));
        var open = await bills.ReleasePaymentAsync(new("A", locked.Revision), "cashier");
        Assert.Null(await orders.FindPaymentSessionAsync("A"));
        Assert.Equal(OpenBillState.Open, open.State);
        await orders.SavePaymentSessionAsync(session);
        var paidSession = session.AddSucceededCash(cart.Total, cart.Total, DateTimeOffset.Now);
        var order = Order.FromPaymentSession(cart, "A", DateTimeOffset.Now, paidSession);
        await orders.SavePaidAsync(order, paidSession);
        Assert.Equal(OpenBillState.Paid, (await bills.FindAsync("A"))!.State);
        await Assert.ThrowsAsync<InvalidOperationException>(() => bills.SaveAsync(open, "cashier"));
        Assert.Single(await orders.ByDateAsync(DateOnly.FromDateTime(DateTime.Now)));
    }

    [Fact]
    public async Task Denied_permission_does_not_write_draft()
    {
        var inner = new SqliteOpenBillStore(PathForTest());
        var auth = new AuthSession(new SqliteUserStore(PathForTest()), new SqliteWorkSessionStore(PathForTest()), new Pbkdf2PasswordHasher());
        var store = new AuthorizedOpenBillStore(inner, auth);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () => await store.SaveAsync(OpenBill.Capture("A", Cart("A")), "spoof"));
        Assert.Empty(await inner.ActiveAsync());
    }
}
