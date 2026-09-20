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
