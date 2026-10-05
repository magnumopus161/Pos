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
    public async Task Updating_existing_bill_does_not_reclaim_a_reassigned_table()
    {
        var path = PathForTest();
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        var cart = new Cart();
        cart.AssignOrderCode("ORD-RECLAIM");
        cart.Add(new Product("tea", "Trà", 20_000m, "Trà"));
        cart.AttachDiningTable(new("table", "Bàn 1", "area", "Trệt"));
        var bills = new SqliteOpenBillStore(path);
        var saved = await bills.SaveAsync(OpenBill.Capture("bill", cart), "cashier", "shift");
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ? WHERE Id = ?", "OTHER", "table");
        cart.Add(new Product("coffee", "Cà phê", 25_000m, "Cà phê"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => bills.SaveAsync(
            OpenBill.Capture(saved.Id, cart, saved.Revision), "cashier", "shift"));
        Assert.Equal(saved, await bills.FindAsync(saved.Id));
        Assert.Single(await bills.AuditAsync(saved.Id));
        Assert.Equal("OTHER", (await tables.TablesAsync()).Single().CurrentOrderCode);
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ? WHERE Id = ?", saved.OrderCode, "table");
        var updated = await bills.SaveAsync(OpenBill.Capture(saved.Id, cart, saved.Revision), "cashier", "shift");
        Assert.Equal(saved.Revision + 1, updated.Revision);
        Assert.Equal(2, (await bills.AuditAsync(saved.Id)).Count);
    }

    [Theory]
    [InlineData("split")]
    [InlineData("merge-source")]
    [InlineData("merge-target")]
    [InlineData("transfer")]
    public async Task Bill_operations_reject_a_reassigned_table_before_mutating_bills_or_audit(string operation)
    {
        var path = PathForTest();
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("t1", "area", "Bàn 1"));
        await tables.SaveTableAsync(new("t2", "area", "Bàn 2"));
        var bills = new SqliteOpenBillStore(path);
        var firstCart = Cart("A");
        firstCart.AttachDiningTable(new("t1", "Bàn 1", "area", "Trệt"));
        var first = await bills.SaveAsync(OpenBill.Capture("A", firstCart), "cashier", "shift");
        var secondCart = Cart("B");
        secondCart.AttachDiningTable(new("t2", "Bàn 2", "area", "Trệt"));
        var second = await bills.SaveAsync(OpenBill.Capture("B", secondCart), "cashier", "shift");
        var affectedTable = operation == "merge-source" ? "t2" : "t1";
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ? WHERE Id = ?", "OTHER", affectedTable);
        var beforeAudit = (await tables.AuditEventsAsync()).Count;
        await Assert.ThrowsAsync<InvalidOperationException>(() => operation switch
        {
            "split" => bills.SplitAsync(new(first.Id, first.Revision), new Dictionary<int, int> { [0] = 1 }, "cashier", "shift"),
            "transfer" => bills.TransferAsync(new(first.Id, first.Revision), "t2", "cashier", "shift"),
            "merge-source" => bills.MergeAsync(new(first.Id, first.Revision), [new(second.Id, second.Revision)], "cashier", "shift"),
            _ => bills.MergeAsync(new(second.Id, second.Revision), [new(first.Id, first.Revision)], "cashier", "shift")
        });
        Assert.Equal(first, await bills.FindAsync(first.Id));
        Assert.Equal(second, await bills.FindAsync(second.Id));
        Assert.Single(await bills.AuditAsync(first.Id));
        Assert.Single(await bills.AuditAsync(second.Id));
        Assert.Equal(beforeAudit, (await tables.AuditEventsAsync()).Count);
        Assert.Equal("OTHER", (await tables.TablesAsync()).Single(table => table.Id == affectedTable).CurrentOrderCode);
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
    public async Task Transfer_refuses_source_table_reassignment_without_moving_bill_or_target()
    {
        var path = PathForTest();
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("t1", "area", "Bàn 1"));
        await tables.SaveTableAsync(new("t2", "area", "Bàn 2"));
        var cart = Cart("A");
        cart.AttachDiningTable(new("t1", "Bàn 1", "area", "Trệt"));
        var bills = new SqliteOpenBillStore(path);
        var saved = await bills.SaveAsync(OpenBill.Capture("A", cart), "cashier", "shift");
        var auditCount = (await bills.AuditAsync(saved.Id)).Count;
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ? WHERE Id = ?", "B", "t1");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bills.TransferAsync(new(saved.Id, saved.Revision), "t2", "cashier", "shift"));
        Assert.Equal(saved, await bills.FindAsync(saved.Id));
        Assert.Equal(auditCount, (await bills.AuditAsync(saved.Id)).Count);
        var snapshots = await tables.TablesAsync();
        Assert.Equal("B", snapshots.Single(table => table.Id == "t1").CurrentOrderCode);
        Assert.Equal(DiningTableStatus.Available, snapshots.Single(table => table.Id == "t2").Status);
        Assert.Null(snapshots.Single(table => table.Id == "t2").CurrentOrderCode);
    }

    [Fact]
    public async Task Open_bill_preserves_contextual_pricing_snapshot_when_checkout_locks_payment()
    {
        var path = PathForTest();
        var now = DateTimeOffset.Now;
        var cart = Cart("ORD-PRICED", 1);
        var book = new PriceBook("book", "BOOK", "Giá tại quầy", [SalesChannel.Takeaway],
            [new ProductPrice("tea", 22_000m)], now.AddDays(-1), now.AddDays(1), TimeZoneInfo.Local.Id,
            Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59), 10, Status: PricingRuleStatus.Published);
        var charge = new ServiceChargeRule("charge", "SERVICE", "Phụ thu", [SalesChannel.Takeaway],
            ServiceChargeKind.FixedAmount, 1_000m, ServiceChargeVatTreatment.Taxable,
            now.AddDays(-1), now.AddDays(1), TimeZoneInfo.Local.Id, Enum.GetValues<DayOfWeek>(),
            new(0, 0), new(23, 59), Status: PricingRuleStatus.Published);
        cart.ConfigurePricing([book], [charge], branchId: "BRANCH-1");

        var bills = new SqliteOpenBillStore(path);
        var saved = await bills.SaveAsync(OpenBill.Capture("ORD-PRICED", cart), "cashier");
        var restored = saved.RestoreCart();

        Assert.Equal(cart.VatRate, restored.VatRate);
        Assert.Equal(cart.SalesChannel, restored.SalesChannel);
        Assert.Equal(cart.Source, restored.Source);
        Assert.Equal(cart.BranchId, restored.BranchId);
        Assert.Equal(cart.AppliedPrices, restored.AppliedPrices);
        Assert.Equal(cart.AppliedServiceCharges, restored.AppliedServiceCharges);
        Assert.Equal(cart.Lines.Single().UnitPrice, restored.Lines.Single().UnitPrice);
        Assert.Equal(cart.PaymentSnapshotKey(), restored.PaymentSnapshotKey());
        Assert.Equal(cart.Total, restored.Total);
        Assert.Equal("BRANCH-1", restored.BranchId);
        Assert.Single(restored.AppliedPrices);
        Assert.Single(restored.AppliedServiceCharges);

        var session = PaymentSession.Create(saved.OrderCode, cart.Total, "cashier", "Thu ngân", "shift",
            snapshotKey: cart.PaymentSnapshotKey());
        await new SqliteOrderStore(path).SavePaymentSessionAsync(session);
        Assert.Equal(OpenBillState.PaymentInProgress, (await bills.FindAsync(saved.Id))!.State);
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
        // Local split, lock, unlock and paid settlement all publish from the
        // same committed audit boundary; the failed merge publishes nothing.
        var page = await new SqliteLanBillEventJournal(path).ReadAsync(null, 0);
        Assert.False(page.ResyncRequired);
        Assert.Equal(7, page.HighWatermark);
        Assert.Equal(new[] { "open", "open", "open", "paymentinprogress", "open", "paymentinprogress", "paid" },
            page.Events.Select(item => item.Kind));
        Assert.Equal(Enumerable.Range(1, 7).Select(value => (long)value), page.Events.Select(item => item.Sequence));
        Assert.Equal("A", page.Events.Last().BillId);
    }

    [Fact]
    public async Task Saving_bill_cannot_reoccupy_table_reserved_for_payment()
    {
        var path = PathForTest();
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("t1", "area", "Bàn 1"));
        var cart = Cart("A");
        cart.AttachDiningTable(new("t1", "Bàn 1", "area", "Trệt"));
        var bills = new SqliteOpenBillStore(path);
        var saved = await bills.SaveAsync(OpenBill.Capture("A", cart), "cashier", "shift");
        var before = (await tables.TablesAsync()).Single();
        await tables.SetTableStatusAsync("t1", DiningTableStatus.AwaitingPayment, "A", before.UpdatedAt);
        var reserved = (await tables.TablesAsync()).Single();
        var auditsBefore = (await bills.AuditAsync(saved.Id)).Count;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bills.SaveAsync(OpenBill.Capture(saved.Id, cart, saved.Revision), "cashier", "shift"));
        Assert.Equal(saved, await bills.FindAsync(saved.Id));
        Assert.Equal(auditsBefore, (await bills.AuditAsync(saved.Id)).Count);
        Assert.Equal(reserved, (await tables.TablesAsync()).Single());
    }

    [Fact]
    public async Task Saving_bill_refuses_archived_dining_area_without_bill_or_audit()
    {
        var path = PathForTest();
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("t1", "area", "Bàn 1"));
        var cart = Cart("A");
        cart.AttachDiningTable(new("t1", "Bàn 1", "area", "Trệt"));
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_areas SET IsArchived = 1 WHERE Id = ?", "area");
        var bills = new SqliteOpenBillStore(path);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bills.SaveAsync(OpenBill.Capture("A", cart), "cashier", "shift"));
        Assert.Null(await bills.FindAsync("A"));
        Assert.Empty(await bills.AuditAsync("A"));
        var table = (await tables.TablesAsync()).Single();
        Assert.Equal(DiningTableStatus.Available, table.Status);
        Assert.Null(table.CurrentOrderCode);
    }

    [Fact]
    public async Task Releasing_payment_refuses_reassigned_table_and_preserves_session_until_reconciled()
    {
        var path = PathForTest();
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("t1", "area", "Bàn 1"));
        var cart = Cart("A");
        cart.AttachDiningTable(new("t1", "Bàn 1", "area", "Trệt"));
        var bills = new SqliteOpenBillStore(path);
        var saved = await bills.SaveAsync(OpenBill.Capture("A", cart), "cashier", "shift");
        var orders = new SqliteOrderStore(path);
        var session = PaymentSession.Create("A", cart.Total, "cashier", "Thu ngân", "shift",
            snapshotKey: cart.PaymentSnapshotKey());
        await orders.SavePaymentSessionAsync(session);
        var locked = (await bills.FindAsync(saved.Id))!;
        Assert.Equal(OpenBillState.PaymentInProgress, locked.State);
        var auditsBefore = (await bills.AuditAsync(saved.Id)).Count;

        // Simulate a competing/older writer bypassing the table ownership invariant.
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ? WHERE Id = ?", "B", "t1");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bills.ReleasePaymentAsync(new BillRevision(saved.Id, locked.Revision), "cashier", "shift"));
        Assert.Equal(locked, await bills.FindAsync(saved.Id));
        Assert.NotNull(await orders.FindPaymentSessionAsync("A"));
        Assert.Equal(auditsBefore, (await bills.AuditAsync(saved.Id)).Count);
        Assert.Equal("B", (await tables.TablesAsync()).Single().CurrentOrderCode);
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ?, Status = ? WHERE Id = ?",
                "A", (int)DiningTableStatus.NeedsCleaning, "t1");
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bills.ReleasePaymentAsync(new BillRevision(saved.Id, locked.Revision), "cashier", "shift"));
        Assert.Equal(locked, await bills.FindAsync(saved.Id));
        Assert.NotNull(await orders.FindPaymentSessionAsync("A"));
        Assert.Equal(auditsBefore, (await bills.AuditAsync(saved.Id)).Count);

        // An inactive area must not be reoccupied by cancelling checkout either.
        using (var db = new SQLite.SQLiteConnection(path))
        {
            db.Execute("UPDATE dining_tables SET Status = ? WHERE Id = ?",
                (int)DiningTableStatus.AwaitingPayment, "t1");
            db.Execute("UPDATE dining_areas SET IsArchived = 1 WHERE Id = ?", "area");
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            bills.ReleasePaymentAsync(new BillRevision(saved.Id, locked.Revision), "cashier", "shift"));
        Assert.Equal(locked, await bills.FindAsync(saved.Id));
        Assert.NotNull(await orders.FindPaymentSessionAsync("A"));
        Assert.Equal(auditsBefore, (await bills.AuditAsync(saved.Id)).Count);

        // After operator reconciliation, the exact original intent can be released.
        using (var db = new SQLite.SQLiteConnection(path))
            db.Execute("UPDATE dining_areas SET IsArchived = 0 WHERE Id = ?", "area");
        var before = (await tables.TablesAsync()).Single().UpdatedAt;
        var reopened = await bills.ReleasePaymentAsync(new BillRevision(saved.Id, locked.Revision), "cashier", "shift");
        Assert.Equal(OpenBillState.Open, reopened.State);
        Assert.Null(await orders.FindPaymentSessionAsync("A"));
        var table = (await tables.TablesAsync()).Single();
        Assert.Equal(DiningTableStatus.Occupied, table.Status);
        Assert.Equal("A", table.CurrentOrderCode);
        Assert.True(table.UpdatedAt > before);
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
