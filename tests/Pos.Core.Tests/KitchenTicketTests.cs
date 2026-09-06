using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class KitchenTicketTests
{
    [Fact]
    public void Kitchen_ticket_groups_new_cart_lines_by_station_and_keeps_option_snapshot()
    {
        var cart = new Cart();
        cart.AssignOrderCode("ORD-100");
        cart.AttachDiningTable(new DiningTableSnapshot("table-1", "Bàn 01", "area-1", "Tầng trệt"));
        cart.AddConfigured(
            new Product("latte", "Latte", 45_000m, "Đồ uống"),
            [new CartSelectedOption("size", "Size", "l", "L", 5_000m)],
            "ít đá",
            2);
        cart.Add(new Product("cake", "Bánh chuối", 35_000m, "Bánh"));
        var stations = new[]
        {
            new KitchenStation("bar", "Bar", ["Đồ uống"], true),
            new KitchenStation("bakery", "Quầy bánh", ["Bánh"]),
        };

        var tickets = KitchenTicket.FromCart(cart, stations, cart.OrderCode!, "cashier-1", "shift-1");

        Assert.Equal(2, tickets.Count);
        var bar = tickets.Single(ticket => ticket.StationId == "bar");
        Assert.Equal("ORD-100", bar.OrderCode);
        Assert.Equal("Bàn 01", bar.TableName);
        Assert.Equal("cashier-1", bar.ActorId);
        var line = Assert.Single(bar.Lines);
        Assert.Equal("Latte", line.ProductName);
        Assert.Equal(2, line.Quantity);
        Assert.Contains("Size: L", line.Options);
        Assert.Equal("ít đá", line.Note);
    }

    [Fact]
    public async Task Sqlite_kitchen_ticket_store_persists_stations_and_tickets()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), $"pos-kitchen-{Guid.NewGuid():N}.db3");
        IKitchenTicketStore store = new SqliteKitchenTicketStore(dbPath);
        var station = KitchenStation.Create("Bar", ["Đồ uống"], isDefault: true);
        await store.SaveStationAsync(station);
        var ticket = new KitchenTicket(
            "ticket-1",
            "ORD-200",
            "Bàn 02",
            station.Id,
            station.Name,
            KitchenTicketKind.New,
            [new KitchenTicketLine("line-1", "coffee", "Cà phê", 1, ["Đường: ít"], "mang ra sau")],
            DateTimeOffset.Now,
            "cashier-1",
            "shift-1");
        await store.SaveTicketAsync(ticket);

        store = new SqliteKitchenTicketStore(dbPath);
        var stations = await store.StationsAsync();
        var tickets = await store.TicketsByOrderAsync("ORD-200");

        Assert.Contains(stations, item => item.Id == station.Id && item.CategoryNames.Contains("Đồ uống"));
        var stored = Assert.Single(tickets);
        Assert.Equal("Bàn 02", stored.TableName);
        Assert.Equal("cashier-1", stored.ActorId);
        Assert.Equal("Đường: ít", Assert.Single(stored.Lines).Options.Single());
    }
}
