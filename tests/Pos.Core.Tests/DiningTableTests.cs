using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class DiningTableTests
{
    [Fact]
    public void Cart_snapshot_includes_selected_dining_table()
    {
        var cart = new Cart();
        var baseline = cart.PaymentSnapshotKey();
        var table = new DiningTableSnapshot("table-1", "Bàn 01", "area-1", "Tầng trệt");

        cart.AttachDiningTable(table);

        Assert.Equal(table, cart.DiningTable);
        Assert.NotEqual(baseline, cart.PaymentSnapshotKey());
    }

    [Fact]
    public async Task Sqlite_store_persists_areas_tables_and_status_after_restart()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"pos-table-{Guid.NewGuid():N}.db3");
        IDiningTableStore store = new SqliteDiningTableStore(dbPath);
        var area = DiningArea.Create("Tầng trệt");
        await store.SaveAreaAsync(area);
        var table = DiningTable.Create(area.Id, "Bàn 01", seats: 4);
        await store.SaveTableAsync(table);
        await store.SetTableStatusAsync(table.Id, DiningTableStatus.Occupied, "ORD-1");

        store = new SqliteDiningTableStore(dbPath);
        var storedAreas = await store.AreasAsync();
        var storedTables = await store.TablesAsync();

        Assert.Single(storedAreas);
        var stored = Assert.Single(storedTables);
        Assert.Equal(area.Id, stored.AreaId);
        Assert.Equal("Bàn 01", stored.Name);
        Assert.Equal(DiningTableStatus.Occupied, stored.Status);
        Assert.Equal("ORD-1", stored.CurrentOrderCode);
    }

    [Fact]
    public async Task Sqlite_store_rejects_normalized_duplicate_area_and_table_names_without_partial_rows()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"pos-table-duplicates-{Guid.NewGuid():N}.db3");
        IDiningTableStore store = new SqliteDiningTableStore(dbPath);
        var area = DiningArea.Create("Sân vườn");
        await store.SaveAreaAsync(area);
        var areaError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SaveAreaAsync(DiningArea.Create("  SÂN   VƯỜN  ")));
        Assert.Equal("Tên khu vực đã tồn tại.", areaError.Message);

        var table = DiningTable.Create(area.Id, "Bàn 01");
        await store.SaveTableAsync(table);
        var tableError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SaveTableAsync(DiningTable.Create(area.Id, "  BÀN   01  ")));
        Assert.Equal("Tên bàn đã tồn tại trong khu vực.", tableError.Message);
        Assert.Single(await store.AreasAsync(true));
        Assert.Single(await store.TablesAsync(true));
    }

    [Fact]
    public async Task Stale_management_save_cannot_erase_a_concurrent_order_or_table_revision()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-table-revision-{Guid.NewGuid():N}.db3");
        var first = new SqliteDiningTableStore(path);
        var second = new SqliteDiningTableStore(path);
        var area = DiningArea.Create("Sảnh");
        await first.SaveAreaAsync(area);
        var table = DiningTable.Create(area.Id, "Bàn 01");
        await first.SaveTableAsync(table);
        var stale = Assert.Single(await first.TablesAsync());
        await second.SetTableStatusAsync(table.Id, DiningTableStatus.NeedsCleaning, "PAID-1");
        var current = Assert.Single(await second.TablesAsync());
        Assert.NotEqual(stale.UpdatedAt, current.UpdatedAt);
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.SaveTableAsync(stale with { Name = "Ghi đè" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.SaveTableAsync(current with
        {
            Status = DiningTableStatus.Available
        }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.ArchiveTableAsync(table.Id));
        var saved = Assert.Single(await second.TablesAsync());
        Assert.Equal("PAID-1", saved.CurrentOrderCode);
        Assert.Equal(DiningTableStatus.NeedsCleaning, saved.Status);
        Assert.Equal("Bàn 01", saved.Name);
        await first.SaveTableAsync(saved with { Name = "Bàn mới" });
        var edited = Assert.Single(await second.TablesAsync());
        Assert.Equal("PAID-1", edited.CurrentOrderCode);
        Assert.Equal(DiningTableStatus.NeedsCleaning, edited.Status);
        Assert.NotEqual(saved.UpdatedAt, edited.UpdatedAt);
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.SaveTableAsync(saved with { Name = "Cũ" }));
    }

    [Fact]
    public async Task Uncommitted_cart_switch_is_atomic_and_rejects_stale_or_order_linked_tables()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-cart-switch-{Guid.NewGuid():N}.db3");
        var first = new SqliteDiningTableStore(path);
        var second = new SqliteDiningTableStore(path);
        var area = DiningArea.Create("Sảnh");
        await first.SaveAreaAsync(area);
        var source = DiningTable.Create(area.Id, "Nguồn");
        var target = DiningTable.Create(area.Id, "Đích");
        await first.SaveTableAsync(source);
        await first.SaveTableAsync(target);
        await first.SetTableStatusAsync(source.Id, DiningTableStatus.Occupied);
        var observed = await first.TablesAsync();
        var sourceRevision = observed.Single(t => t.Id == source.Id).UpdatedAt!.Value;
        var targetRevision = observed.Single(t => t.Id == target.Id).UpdatedAt!.Value;
        await second.SetTableStatusAsync(target.Id, DiningTableStatus.Occupied, "OTHER", targetRevision);
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.SwitchUncommittedCartTableAsync(source.Id, sourceRevision, target.Id, targetRevision));
        Assert.Equal(DiningTableStatus.Occupied, (await second.TablesAsync()).Single(t => t.Id == source.Id).Status);
        var linkedRevision = (await second.TablesAsync()).Single(t => t.Id == target.Id).UpdatedAt;
        await Assert.ThrowsAsync<InvalidOperationException>(() => second.SetTableStatusAsync(target.Id, DiningTableStatus.Available,
            expectedRevision: linkedRevision));
        // An order-linked target cannot be cleared by this cart-only operation; use a fresh target instead.
        var free = DiningTable.Create(area.Id, "Trống");
        await second.SaveTableAsync(free);
        var freeRevision = (await second.TablesAsync()).Single(t => t.Id == free.Id).UpdatedAt!.Value;
        await first.SwitchUncommittedCartTableAsync(source.Id, sourceRevision, free.Id, freeRevision);
        var after = await second.TablesAsync();
        Assert.Equal(DiningTableStatus.Available, after.Single(t => t.Id == source.Id).Status);
        Assert.Equal(DiningTableStatus.Occupied, after.Single(t => t.Id == free.Id).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.SwitchUncommittedCartTableAsync(source.Id, sourceRevision, target.Id, targetRevision));
        Assert.Equal("OTHER", (await second.TablesAsync()).Single(t => t.Id == target.Id).CurrentOrderCode);
    }

    [Fact]
    public async Task Lan_cart_reservation_is_actor_shift_scoped_moves_atomically_and_is_consumed_by_bill_create()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-table-reservation-{Guid.NewGuid():N}.db3");
        var tables = new SqliteDiningTableStore(path);
        var reservations = new SqliteLanTableReservationStore(path);
        var bills = new SqliteOpenBillStore(path);
        var products = new SqliteProductStore(path);
        var area = DiningArea.Create("Sảnh");
        await tables.SaveAreaAsync(area);
        await tables.SaveTableAsync(DiningTable.Create(area.Id, "Bàn 1"));
        await tables.SaveTableAsync(DiningTable.Create(area.Id, "Bàn 2"));
        await products.SaveAsync(new Product("tea", "Trà", 20_000m, "Đồ uống"));
        var observed = await tables.TablesAsync();
        var first = observed.Single(table => table.Name == "Bàn 1");
        var second = observed.Single(table => table.Name == "Bàn 2");
        var id = Guid.NewGuid();

        var reserved = await reservations.ReserveAsync(
            new(id, first.Id, first.UpdatedAt!.Value.ToString("O")), "cashier", "shift");
        Assert.Equal(LanTableReservationOutcome.Applied, reserved.Outcome);
        Assert.Equal(LanTableReservationOutcome.Replayed,
            (await reservations.ReserveAsync(new(id, first.Id, first.UpdatedAt.Value.ToString("O")), "cashier", "shift")).Outcome);
        Assert.Equal(LanTableReservationOutcome.Conflict,
            (await reservations.ReserveAsync(new(Guid.NewGuid(), first.Id, reserved.TableRevision!), "other", "shift")).Outcome);
        Assert.Null(await reservations.FindAsync(id, "other", "shift"));

        var moved = await reservations.MoveAsync(new(id, first.Id, reserved.TableRevision!, second.Id,
            second.UpdatedAt!.Value.ToString("O")), "cashier", "shift");
        Assert.Equal(LanTableReservationOutcome.Applied, moved.Outcome);
        var afterMove = await tables.TablesAsync();
        Assert.Equal(DiningTableStatus.Available, afterMove.Single(table => table.Id == first.Id).Status);
        Assert.Equal(DiningTableStatus.Occupied, afterMove.Single(table => table.Id == second.Id).Status);

        var created = await bills.CreatePlainBillAsync(new(Guid.NewGuid(), second.Id, moved.TableRevision!,
            [new("tea", 1)], id), "cashier", "shift");
        Assert.Equal(LanCreateBillOutcome.Applied, created.Outcome);
        Assert.Null(await reservations.FindAsync(id, "cashier", "shift"));
        var committedTable = (await tables.TablesAsync()).Single(table => table.Id == second.Id);
        Assert.Equal(created.OrderCode, committedTable.CurrentOrderCode);
        Assert.Equal(DiningTableStatus.Occupied, committedTable.Status);
    }

    [Fact]
    public async Task Lan_cart_reservation_release_requires_owner_revision_and_leaves_no_false_receipt()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-table-reservation-release-{Guid.NewGuid():N}.db3");
        var tables = new SqliteDiningTableStore(path);
        var reservations = new SqliteLanTableReservationStore(path);
        var area = DiningArea.Create("Sảnh");
        await tables.SaveAreaAsync(area);
        await tables.SaveTableAsync(DiningTable.Create(area.Id, "Bàn 1"));
        var table = Assert.Single(await tables.TablesAsync());
        var id = Guid.NewGuid();
        var reserved = await reservations.ReserveAsync(new(id, table.Id, table.UpdatedAt!.Value.ToString("O")), "cashier", "shift");

        Assert.Equal(LanTableReservationOutcome.Conflict,
            (await reservations.ReleaseAsync(new(id, table.Id, table.UpdatedAt.Value.ToString("O")), "cashier", "shift")).Outcome);
        Assert.Equal(LanTableReservationOutcome.Conflict,
            (await reservations.ReleaseAsync(new(id, table.Id, reserved.TableRevision!), "other", "shift")).Outcome);
        Assert.NotNull(await reservations.FindAsync(id, "cashier", "shift"));
        Assert.Equal(LanTableReservationOutcome.Applied,
            (await reservations.ReleaseAsync(new(id, table.Id, reserved.TableRevision!), "cashier", "shift")).Outcome);
        var releaseReceipt = Assert.IsType<LanTableReservationResult>(
            await reservations.FindAsync(id, "cashier", "shift"));
        Assert.Equal(LanTableReservationOutcome.Replayed, releaseReceipt.Outcome);
        Assert.Equal(DiningTableStatus.Available, releaseReceipt.TableStatus);
        Assert.Equal(DiningTableStatus.Available, Assert.Single(await tables.TablesAsync()).Status);
    }

    [Fact]
    public async Task Transfer_table_moves_status_and_writes_audit_event()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"pos-table-transfer-{Guid.NewGuid():N}.db3");
        IDiningTableStore store = new SqliteDiningTableStore(dbPath);
        var area = DiningArea.Create("Tầng trệt");
        await store.SaveAreaAsync(area);
        var source = DiningTable.Create(area.Id, "Bàn 01");
        var target = DiningTable.Create(area.Id, "Bàn 02");
        await store.SaveTableAsync(source);
        await store.SaveTableAsync(target);
        await store.SetTableStatusAsync(source.Id, DiningTableStatus.Occupied, "ORD-42");

        await store.TransferTableAsync(source.Id, target.Id, "ORD-42", "cashier-1", "shift-1");

        var tables = await store.TablesAsync();
        Assert.Equal(DiningTableStatus.Available, tables.Single(table => table.Id == source.Id).Status);
        var moved = tables.Single(table => table.Id == target.Id);
        Assert.Equal(DiningTableStatus.Occupied, moved.Status);
        Assert.Equal("ORD-42", moved.CurrentOrderCode);
        var audit = Assert.Single(await store.AuditEventsAsync());
        Assert.Equal(DiningTableAuditAction.Transferred, audit.Action);
        Assert.Equal(source.Id, audit.SourceTableId);
        Assert.Equal(target.Id, audit.TargetTableId);
        Assert.Equal("cashier-1", audit.ActorId);
        Assert.Equal("shift-1", audit.WorkSessionId);
    }

    [Fact]
    public async Task Status_writer_rejects_stale_expected_revision_across_two_connections()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-table-status-cas-{Guid.NewGuid():N}.db3");
        var first = new SqliteDiningTableStore(path);
        var second = new SqliteDiningTableStore(path);
        var area = DiningArea.Create("Sảnh");
        await first.SaveAreaAsync(area);
        var table = DiningTable.Create(area.Id, "Bàn 01");
        await first.SaveTableAsync(table);
        var observed = Assert.Single(await second.TablesAsync()).UpdatedAt;
        Assert.NotNull(observed);
        await first.SetTableStatusAsync(table.Id, DiningTableStatus.Occupied, "ORDER-1", observed);
        var changed = Assert.Single(await first.TablesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => second.SetTableStatusAsync(
            table.Id, DiningTableStatus.Available, expectedRevision: observed));
        Assert.Equal(changed, Assert.Single(await second.TablesAsync()));
        await second.SetTableStatusAsync(table.Id, DiningTableStatus.AwaitingPayment, "ORDER-1", changed.UpdatedAt);
        Assert.Equal(DiningTableStatus.AwaitingPayment, Assert.Single(await first.TablesAsync()).Status);
    }

    [Theory]
    [InlineData(DiningTableStatus.Occupied)]
    [InlineData(DiningTableStatus.AwaitingPayment)]
    public async Task Stale_local_status_write_cannot_steal_an_active_order(DiningTableStatus status)
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-table-active-code-{Guid.NewGuid():N}.db3");
        var checkout = new SqliteDiningTableStore(path);
        var staleScreen = new SqliteDiningTableStore(path);
        var area = DiningArea.Create("Sảnh");
        await checkout.SaveAreaAsync(area);
        var table = DiningTable.Create(area.Id, "Bàn 01");
        await checkout.SaveTableAsync(table);
        await checkout.SetTableStatusAsync(table.Id, status, "ORD-ACTIVE");
        var active = Assert.Single(await staleScreen.TablesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleScreen.SetTableStatusAsync(table.Id, DiningTableStatus.Available));
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleScreen.SetTableStatusAsync(table.Id, DiningTableStatus.Occupied));
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleScreen.SetTableStatusAsync(table.Id, DiningTableStatus.AwaitingPayment, "ORD-OTHER"));
        Assert.Equal(active, Assert.Single(await checkout.TablesAsync()));
        await checkout.SetTableStatusAsync(table.Id, DiningTableStatus.NeedsCleaning, "ORD-ACTIVE", active.UpdatedAt);
        Assert.Equal("ORD-ACTIVE", Assert.Single(await staleScreen.TablesAsync()).CurrentOrderCode);
    }

    [Fact]
    public async Task Stale_local_status_write_cannot_clear_a_paid_table_order_link()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-table-status-paid-{Guid.NewGuid():N}.db3");
        var checkout = new SqliteDiningTableStore(path);
        var staleScreen = new SqliteDiningTableStore(path);
        var area = DiningArea.Create("Sảnh");
        await checkout.SaveAreaAsync(area);
        var table = DiningTable.Create(area.Id, "Bàn 01");
        await checkout.SaveTableAsync(table);
        await checkout.SetTableStatusAsync(table.Id, DiningTableStatus.AwaitingPayment, "ORD-PAID");
        await checkout.SetTableStatusAsync(table.Id, DiningTableStatus.NeedsCleaning, "ORD-PAID");
        var paid = Assert.Single(await staleScreen.TablesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleScreen.SetTableStatusAsync(table.Id, DiningTableStatus.Available));
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleScreen.SetTableStatusAsync(table.Id, DiningTableStatus.Occupied, "ORD-OTHER"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => staleScreen.SetTableStatusAsync(table.Id, DiningTableStatus.NeedsCleaning, "ORD-OTHER"));
        Assert.Equal(paid, Assert.Single(await checkout.TablesAsync()));
        await staleScreen.SetTableStatusAsync(table.Id, DiningTableStatus.NeedsCleaning, "ORD-PAID");
        Assert.Equal("ORD-PAID", Assert.Single(await checkout.TablesAsync()).CurrentOrderCode);
    }

    [Fact]
    public async Task Restore_rejects_active_table_and_advances_revision_after_archive()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-table-restore-race-{Guid.NewGuid():N}.db3");
        var first = new SqliteDiningTableStore(path);
        var second = new SqliteDiningTableStore(path);
        var area = DiningArea.Create("Sảnh");
        await first.SaveAreaAsync(area);
        var table = DiningTable.Create(area.Id, "Bàn 01");
        await first.SaveTableAsync(table);
        var initial = Assert.Single(await second.TablesAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => second.RestoreTableAsync(table.Id));
        await first.ArchiveTableAsync(table.Id);
        var archived = Assert.Single(await second.TablesAsync(true));
        Assert.NotEqual(initial.UpdatedAt, archived.UpdatedAt);
        await second.RestoreTableAsync(table.Id);
        var restored = Assert.Single(await first.TablesAsync());
        Assert.Equal(DiningTableStatus.Available, restored.Status);
        Assert.NotEqual(archived.UpdatedAt, restored.UpdatedAt);
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.SaveTableAsync(archived with { Name = "Bản cũ" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => first.DeleteTableAsync(table.Id));
    }

    [Fact]
    public async Task Transfer_rejects_stale_order_code_without_moving_tables_or_writing_audit()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-table-transfer-stale-{Guid.NewGuid():N}.db3");
        var first = new SqliteDiningTableStore(path);
        var second = new SqliteDiningTableStore(path);
        var area = DiningArea.Create("Sảnh");
        await first.SaveAreaAsync(area);
        var source = DiningTable.Create(area.Id, "Bàn 01");
        var target = DiningTable.Create(area.Id, "Bàn 02");
        await first.SaveTableAsync(source);
        await first.SaveTableAsync(target);
        await first.SetTableStatusAsync(source.Id, DiningTableStatus.Occupied, "ORD-NEW");
        var before = await second.TablesAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => second.TransferTableAsync(source.Id, target.Id, "ORD-OLD", "cashier"));
        var after = await first.TablesAsync();
        Assert.Equal(before, after);
        Assert.Empty(await second.AuditEventsAsync());
        await second.TransferTableAsync(source.Id, target.Id, "ORD-NEW", "cashier");
        var moved = await first.TablesAsync();
        Assert.Equal("ORD-NEW", moved.Single(x => x.Id == target.Id).CurrentOrderCode);
        Assert.NotEqual(before.Single(x => x.Id == source.Id).UpdatedAt, moved.Single(x => x.Id == source.Id).UpdatedAt);
        Assert.NotEqual(before.Single(x => x.Id == target.Id).UpdatedAt, moved.Single(x => x.Id == target.Id).UpdatedAt);
        Assert.Single(await first.AuditEventsAsync());
    }

    [Fact]
    public async Task Paid_order_persists_dining_table_snapshot()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"pos-order-table-{Guid.NewGuid():N}.db3");
        var cart = new Cart();
        cart.AttachDiningTable(new DiningTableSnapshot("table-1", "Bàn 01", "area-1", "Tầng trệt"));
        cart.Add(new Product("coffee", "Cà phê", 30_000m, "Đồ uống"));
        var order = Order.From(cart, "ORD-1", DateTimeOffset.Now, PaymentMethod.Cash, 30_000m);
        var store = new SqliteOrderStore(dbPath);

        await store.SaveAsync(order);
        var stored = Assert.Single(await store.ByDateAsync(DateOnly.FromDateTime(order.PlacedAt.DateTime)));

        Assert.NotNull(stored.DiningTableSnapshot);
        Assert.Equal("Bàn 01", stored.DiningTableSnapshot!.TableName);
    }
}
