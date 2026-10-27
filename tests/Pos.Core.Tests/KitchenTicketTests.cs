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
    public void Sent_quantity_changes_create_only_deltas_and_note_edits_cancel_old_snapshot()
    {
        var cart = new Cart();
        cart.AddConfigured(new Product("tea", "Trà", 20_000m, "Trà"), [], "ít đá", 2);
        var stations = new[] { new KitchenStation("bar", "Bar", [], true) };
        var history = KitchenTicket.FromCart(cart, stations, "ORD-1", "cashier", history: []).ToList();
        cart.MarkPreparationSent(cart.Lines);
        Assert.Empty(KitchenTicket.FromCart(cart, stations, "ORD-1", "cashier", history: history));
        cart.Change(cart.Lines[0], 1);
        var add = Assert.Single(KitchenTicket.FromCart(cart, stations, "ORD-1", "cashier", history: history));
        Assert.Equal(KitchenTicketKind.Add, add.Kind);
        Assert.Equal(1, Assert.Single(add.Lines).Quantity);
        history.Add(add);
        history.Add(add.ReprintCopy("cashier"));
        cart.SetNote(cart.Lines[0], "không đá");
        var edit = KitchenTicket.FromCart(cart, stations, "ORD-1", "cashier", history: history);
        Assert.Equal(2, edit.Count);
        var cancel = Assert.Single(edit, ticket => ticket.Kind == KitchenTicketKind.Cancel);
        Assert.Equal(3, Assert.Single(cancel.Lines).Quantity);
        Assert.Equal("ít đá", cancel.Lines[0].Note);
        Assert.Equal(PreparationLineStatus.Cancelled, cancel.Lines[0].Status);
        Assert.Equal("ít đá", history[0].Lines[0].Note);
        history.AddRange(edit);
        cart.Change(cart.Lines[0], -3);
        var removed = Assert.Single(KitchenTicket.FromCart(cart, stations, "ORD-1", "cashier", history: history));
        Assert.Equal(KitchenTicketKind.Cancel, removed.Kind);
        Assert.Equal(3, removed.Lines[0].Quantity);
    }

    [Fact]
    public async Task Batch_is_atomic_snapshots_immutable_and_progress_is_audited_after_restart()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kitchen-progress-{Guid.NewGuid():N}.db");
        var store = new SqliteKitchenTicketStore(path);
        var cart = new Cart();
        cart.Add(new Product("tea", "Trà", 20_000m, "Trà"));
        var ticket = Assert.Single(KitchenTicket.FromCart(cart, [new KitchenStation("bar", "Bar", [], true)], "ORD-1", "cashier"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveTicketsAsync([ticket, ticket with { Id = "invalid", Lines = [] }]));
        Assert.Empty(await store.TicketsByOrderAsync("ORD-1"));
        await store.SaveTicketAsync(ticket);
        await store.SaveTicketAsync(ticket);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveTicketAsync(ticket with { TableName = "Changed" }));
        var lineId = ticket.Lines[0].Id;
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetLineProgressAsync(ticket.Id, lineId, PreparationLineStatus.Served, "barista"));
        await store.SetLineProgressAsync(ticket.Id, lineId, PreparationLineStatus.InProgress, "barista", "shift-1");
        await store.SetLineProgressAsync(ticket.Id, lineId, PreparationLineStatus.InProgress, "barista", "shift-1");
        await store.SetLineProgressAsync(ticket.Id, lineId, PreparationLineStatus.Ready, "barista", "shift-1");
        await store.SetLineProgressAsync(ticket.Id, lineId, PreparationLineStatus.Served, "server", "shift-1");
        var restarted = new SqliteKitchenTicketStore(path);
        var progress = await restarted.ProgressAsync(ticket.Id);
        Assert.Equal(3, progress.Count);
        Assert.Equal("barista", progress[0].ActorId);
        Assert.Equal("shift-1", progress[0].WorkSessionId);
        Assert.Equal(PreparationLineStatus.Served, progress.Last().Status);
        Assert.Equal(PreparationLineStatus.Sent, Assert.Single(await restarted.TicketsByOrderAsync("ORD-1")).Lines[0].Status);
    }

    [Fact]
    public async Task Failed_batch_keeps_lines_new_and_retry_sends_once()
    {
        var cart = new Cart();
        cart.Add(new Product("tea", "Trà", 20_000m, "Trà"));
        var store = new FailOnceKitchenTicketStore();
        var service = new KitchenTicketDispatchService(store);

        await Assert.ThrowsAsync<IOException>(() => service.SendChangesAsync(cart, "ORD-RETRY", "cashier", "shift-1"));
        Assert.Equal(PreparationLineStatus.New, cart.Lines[0].PreparationStatus);
        Assert.Empty(await store.TicketsByOrderAsync("ORD-RETRY"));

        var sent = await service.SendChangesAsync(cart, "ORD-RETRY", "cashier", "shift-1");
        Assert.Single(sent);
        Assert.Equal(PreparationLineStatus.Sent, cart.Lines[0].PreparationStatus);
        Assert.Single(await store.TicketsByOrderAsync("ORD-RETRY"));
        Assert.Empty(await service.SendChangesAsync(cart, "ORD-RETRY", "cashier", "shift-1"));
    }

    [Fact]
    public async Task Paid_plan_without_kitchen_or_expired_licence_still_dispatches_exactly_once()
    {
        // Licence enforcement removed (owner decision 2026-10-26): dispatch never reads the licence.
        var path = Path.Combine(Path.GetTempPath(), $"pos-kitchen-tier-{Guid.NewGuid():N}.db3");
        var store = new SqliteKitchenTicketStore(path);
        var cart = new Cart();
        cart.Add(new Product("tea", "Trà", 20_000m, "Trà"));
        var now = DateTimeOffset.UtcNow;
        var license = new LicenseStatus(LicenseState.Expired, now, now.AddDays(-1), 0, "",
            LicensedModules: SubscriptionPlans.Standard.Modules, LastPaidOrderReference: "SUB-1");
        var reads = 0;
        var dispatch = new KitchenTicketDispatchService(store, () => { reads++; return Task.FromResult(license); });
        Assert.Single(await dispatch.SendChangesAsync(cart, "ORD-PLAN", "cashier"));
        Assert.Equal(PreparationLineStatus.Sent, cart.Lines[0].PreparationStatus);
        Assert.Single(await store.TicketsByOrderAsync("ORD-PLAN"));
        // Already-sent lines are not dispatched again.
        Assert.Empty(await dispatch.SendChangesAsync(cart, "ORD-PLAN", "cashier"));
        Assert.Single(await store.TicketsByOrderAsync("ORD-PLAN"));
        Assert.Equal(0, reads);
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

    private sealed class FailOnceKitchenTicketStore : IKitchenTicketStore
    {
        private readonly List<KitchenTicket> tickets = [];
        private bool fail = true;

        public Task<IReadOnlyList<KitchenStation>> StationsAsync(bool includeArchived = false) =>
            Task.FromResult<IReadOnlyList<KitchenStation>>([new KitchenStation("default", "Mặc định", [], true)]);

        public Task SaveTicketsAsync(IReadOnlyList<KitchenTicket> batch)
        {
            if (fail) { fail = false; throw new IOException("Mất kết nối máy in."); }
            tickets.AddRange(batch);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<KitchenTicket>> TicketsByOrderAsync(string orderCode) =>
            Task.FromResult<IReadOnlyList<KitchenTicket>>(tickets.Where(ticket => ticket.OrderCode == orderCode).ToArray());

        public Task SaveTicketAsync(KitchenTicket ticket) => SaveTicketsAsync([ticket]);
        public Task SaveStationAsync(KitchenStation station) => throw new NotSupportedException();
        public Task ArchiveStationAsync(string stationId) => throw new NotSupportedException();
        public Task SetLineProgressAsync(string ticketId, string lineId, PreparationLineStatus status, string actorId, string? workSessionId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<KitchenLineProgress>> ProgressAsync(string ticketId) => throw new NotSupportedException();
        public Task<IReadOnlyList<KitchenTicket>> RecentTicketsAsync(int limit = 100) => throw new NotSupportedException();
    }
}
