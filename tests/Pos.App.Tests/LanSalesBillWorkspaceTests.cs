using System.Reflection;
using System.Text.Json;
using Pos.Core;

namespace Pos.App.Tests;

/// <summary>
/// The LAN client bill-save boundary. Authority stays on the server: the client never invents a
/// bill, code, price or total, and an unresolved intent is never overwritten or cleared.
/// </summary>
public sealed class LanSalesBillWorkspaceTests
{
    private static Product Tea(decimal price = 20_000m) => new("tea", "Trà", price, "Đồ uống", null, true, false, "drinks");
    private static Cart TakeawayCart(int quantity = 2)
    {
        var cart = new Cart();
        cart.SetVatRate(.08m);
        cart.AddConfigured(Tea(), [], "ít đá", quantity);
        return cart;
    }
    private static UserAccount Actor() => new("a", "a", "A", "A", UserRole.Administrator, "h",
        PermissionClaimCatalog.EveryPermission, true, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
    private static Cart Coded(Cart cart, string code = "LAN-1") { cart.AssignOrderCode(code); return cart; }

    /// <summary>Server-authoritative projection: the same lines as the draft, but the server's own price.</summary>
    private static LanSalesBillSnapshot Authoritative(string billId = "bill-1", string code = "LAN-1",
        int quantity = 2, decimal price = 20_000m, string note = "ít đá", decimal vat = .08m,
        DiningTableSnapshot? table = null, int revision = 1, OpenBillState state = OpenBillState.Open,
        ReservationSnapshot? reservation = null)
    {
        var cart = new Cart();
        cart.SetVatRate(vat);
        cart.AddConfigured(Tea(price), [], note, quantity);
        if (table is not null) cart.AttachDiningTable(table);
        if (reservation is not null) cart.AttachReservation(reservation);
        cart.AssignOrderCode(code);
        return new LanSalesBillSnapshot(billId, code, revision, state,
            cart.Lines.Select(line => new LanSalesBillLine(line.Product, line.Quantity, line.SelectedOptions, line.Note)).ToArray(),
            vat, cart.Total, table, reservation);
    }

    private sealed class Fixture : IDisposable
    {
        public readonly Cart Cart;
        public readonly SessionProxy Session;
        public readonly BusinessProxy Business;
        public readonly Storage Store = new();
        public readonly LanDraftBillWorkflow Workflow;
        public readonly LanSalesBillWorkspace Workspace;
        public Fixture(Cart? cart = null)
        {
            Cart = cart ?? TakeawayCart();
            var session = DispatchProxy.Create<IPosSession, SessionProxy>(); Session = (SessionProxy)(object)session;
            var business = DispatchProxy.Create<ILanBusinessClient, BusinessProxy>(); Business = (BusinessProxy)(object)business;
            Workflow = new(business, Store, session);
            Workspace = new(Cart, business, Store, Workflow, session);
        }
        public void Dispose() => Workflow.Dispose();
    }

    [Fact]
    public async Task Save_sends_the_manual_discount_as_intent_and_adopts_the_server_computed_amount()
    {
        var cart = Coded(TakeawayCart());
        // The cart shows a provisional (deliberately wrong) discount amount while the operator works.
        cart.ApplyAdjustment(new PriceAdjustment(Guid.NewGuid().ToString("N"), PriceAdjustmentSource.Manual,
            PriceAdjustmentKind.Percentage, "Giảm 10%", 10m, 1m, "Khuyến mãi", "a", "A"));
        using var f = new Fixture(cart);
        // The Server recomputes 10% of 40.000 = 4.000 and returns its own bill.
        var serverCart = Coded(TakeawayCart());
        serverCart.ApplyAdjustment(DiscountCalculator.ManualPercentage(serverCart, 10m, "Khuyến mãi", Actor()));
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, serverCart.Total, .08m);
        f.Business.Snapshot = new LanSalesBillSnapshot("bill-1", "LAN-1", 1, OpenBillState.Open,
            [new(Tea(), 2, [], "ít đá")], .08m, serverCart.Total, null, null, serverCart.Adjustments.ToArray());

        var saved = Assert.IsType<OpenBill>(await f.Workspace.SaveCurrentAsync());

        var intent = Assert.Single(f.Business.LastCommand!.Discounts!);
        Assert.Equal(LanDraftDiscountKind.ManualPercentage, intent.Kind);
        Assert.Equal(10m, intent.Value);
        Assert.Equal("Khuyến mãi", intent.Reason);
        // The request carries no money for the discount, and the cart adopts the Server's amount, not its own guess.
        var json = JsonSerializer.Serialize(f.Business.LastCommand);
        Assert.DoesNotContain("\"Amount\"", json);
        Assert.Equal(4_000m, Assert.Single(f.Cart.Adjustments).Amount);
        Assert.Equal(serverCart.Total, saved.RestoreCart().Total);
    }

    [Fact]
    public async Task Save_refuses_a_discount_source_the_protocol_cannot_express()
    {
        var cart = Coded(TakeawayCart());
        cart.ApplyAdjustment(new PriceAdjustment(Guid.NewGuid().ToString("N"), PriceAdjustmentSource.Coupon,
            PriceAdjustmentKind.Percentage, "Coupon", 10m, 4_000m, "coupon", "a", "A"));
        using var f = new Fixture(cart);

        await Assert.ThrowsAsync<NotSupportedException>(() => f.Workspace.SaveCurrentAsync());
        Assert.Equal(0, f.Business.Posts);
        Assert.Null(f.Store.Pending);
    }
    [Fact]
    public async Task Save_carries_the_booking_when_the_table_was_seated_from_one()
    {
        var bookingId = Guid.NewGuid().ToString("N");
        var booking = new ReservationSnapshot(bookingId, "Khách", "0900***123", "table-1", "Bàn 1", "area-1", "Khu A", 50_000m);
        var cart = Coded(TakeawayCart());
        cart.AttachDiningTable(new DiningTableSnapshot("table-1", "Bàn 1", "area-1", "Khu A"));
        cart.AttachReservation(booking);
        using var f = new Fixture(cart);
        // A table seated from a booking has no LAN table reservation, so the booking id and the table's own revision
        // are what the draft command must carry.
        f.Business.Tables = new LanTablesSnapshot([],
            [new LanTableSummary("table-1", "area-1", "Bàn 1", DiningTableStatus.Occupied, 4, "rev-7")]);
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, cart.Total, .08m);
        f.Business.Snapshot = Authoritative(reservation: booking,
            table: new DiningTableSnapshot("table-1", "Bàn 1", "area-1", "Khu A"));

        var saved = Assert.IsType<OpenBill>(await f.Workspace.SaveCurrentAsync());

        var command = Assert.IsType<LanSaveDraftBillCommand>(f.Business.LastCommand);
        Assert.Equal(Guid.ParseExact(bookingId, "N"), command.ReservationId);
        Assert.Equal("table-1", command.TableId);
        Assert.Equal("rev-7", command.ExpectedTableRevision);
        Assert.Equal("bill-1", saved.Id);
        Assert.Equal(booking, f.Cart.Reservation);
    }

    [Fact]
    public async Task Save_still_refuses_a_customer_record_on_a_booking_cart()
    {
        // The booking itself is supported now, but the draft protocol does not transport the customer record that a
        // booking with a linked customer attaches at check-in, so that case stays explicitly refused.
        var cart = Coded(TakeawayCart());
        cart.AttachDiningTable(new DiningTableSnapshot("table-1", "Bàn 1", "area-1", "Khu A"));
        cart.AttachReservation(new ReservationSnapshot("booking-1", "Khách", "0900***123", "table-1", "Bàn 1", "area-1", "Khu A", 0m));
        cart.AttachCustomer(new CustomerSnapshot("c1", "Khách", "0900***123", "Bạc"));
        using var f = new Fixture(cart);

        await Assert.ThrowsAsync<NotSupportedException>(() => f.Workspace.SaveCurrentAsync());
        Assert.Equal(0, f.Business.Posts);
    }
    [Fact]
    public async Task Save_persists_before_post_and_hydrates_only_server_prices_then_acknowledges()
    {
        // The locally displayed catalogue price is stale on purpose: the server price must win.
        var cart = new Cart();
        cart.SetVatRate(.08m);
        cart.AddConfigured(Tea(19_000m), [], "ít đá", 2);
        using var f = new Fixture(cart);
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        f.Business.Snapshot = Authoritative(price: 20_000m);

        var saved = Assert.IsType<OpenBill>(await f.Workspace.SaveCurrentAsync());

        Assert.Equal(1, f.Business.Posts);
        Assert.Equal(1, f.Business.Lookups);
        Assert.Equal(1, f.Business.Snapshots);
        Assert.Equal("bill-1", saved.Id);
        Assert.Equal("LAN-1", f.Cart.OrderCode);
        Assert.Equal(20_000m, f.Cart.Lines.Single().UnitPrice);
        Assert.Equal(43_200m, f.Cart.Total);
        Assert.Null(f.Store.Pending);
        Assert.Equal(1, f.Store.Clears);
        var posted = Assert.Single(f.Business.PostedLines);
        Assert.Equal("tea", posted.ProductId);
        Assert.Equal(2, posted.Quantity);
        Assert.Equal("ít đá", posted.Note);
        Assert.Null(posted.ComboId);
        // The command itself carries no price, total, paid flag or cart JSON.
        var json = JsonSerializer.Serialize(f.Business.LastCommand);
        Assert.DoesNotContain("Total", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("CartJson", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Paid", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Price", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Snapshot_that_disagrees_with_the_receipt_or_its_own_total_is_never_trusted()
    {
        using var inconsistent = new Fixture();
        inconsistent.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        inconsistent.Business.Snapshot = Authoritative() with { Total = 1m };
        await Assert.ThrowsAsync<InvalidOperationException>(() => inconsistent.Workspace.SaveCurrentAsync());
        Assert.Equal(0, inconsistent.Store.Clears); Assert.NotNull(inconsistent.Store.Pending);

        using var otherBill = new Fixture();
        otherBill.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        otherBill.Business.Snapshot = Authoritative(billId: "other-bill");
        await Assert.ThrowsAsync<InvalidOperationException>(() => otherBill.Workspace.SaveCurrentAsync());
        Assert.Equal(0, otherBill.Store.Clears); Assert.NotNull(otherBill.Store.Pending);

        using var otherRevision = new Fixture();
        otherRevision.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        otherRevision.Business.Snapshot = Authoritative(revision: 2);
        await Assert.ThrowsAsync<InvalidOperationException>(() => otherRevision.Workspace.SaveCurrentAsync());
        Assert.Equal(0, otherRevision.Store.Clears); Assert.NotNull(otherRevision.Store.Pending);

        using var wrongQuantity = new Fixture();
        wrongQuantity.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        wrongQuantity.Business.Snapshot = Authoritative(quantity: 3);
        await Assert.ThrowsAsync<InvalidOperationException>(() => wrongQuantity.Workspace.SaveCurrentAsync());
        Assert.Equal(0, wrongQuantity.Store.Clears); Assert.NotNull(wrongQuantity.Store.Pending);
    }

    [Fact]
    public async Task Hydration_failure_keeps_the_pending_intent_and_never_posts_a_new_id()
    {
        using var f = new Fixture();
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        f.Business.Snapshot = null; // committed, but the authoritative bill cannot be read yet
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Workspace.SaveCurrentAsync());
        Assert.NotNull(f.Store.Pending); Assert.Equal(1, f.Business.Posts); Assert.Equal(0, f.Store.Clears);

        f.Business.LookupReceipt = f.Business.PostResult; // the retry must find the committed receipt
        f.Business.Snapshot = Authoritative();
        Assert.NotNull(await f.Workspace.SaveCurrentAsync());
        Assert.Equal(1, f.Business.Posts); // retry recovers the same immutable command, never a new one
        Assert.Single(f.Business.PostedIds.Distinct());
        Assert.Equal(2, f.Business.Lookups);
        Assert.Null(f.Store.Pending);
    }

    [Fact]
    public async Task Restart_with_a_pending_intent_recovers_the_receipt_without_posting_again()
    {
        var command = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 2, [], "ít đá")]);
        var store = new Storage { Pending = command };
        var session = DispatchProxy.Create<IPosSession, SessionProxy>();
        var business = DispatchProxy.Create<ILanBusinessClient, BusinessProxy>();
        var proxy = (BusinessProxy)(object)business;
        proxy.LookupReceipt = new(LanDraftBillOutcome.Replayed, "bill-1", "LAN-1", 1, 43_200m, .08m);
        proxy.Snapshot = Authoritative();
        var cart = TakeawayCart();
        using var workflow = new LanDraftBillWorkflow(business, store, session);
        var workspace = new LanSalesBillWorkspace(cart, business, store, workflow, session);

        Assert.NotNull(await workspace.SaveCurrentAsync());

        Assert.Equal(0, proxy.Posts);
        Assert.Equal(1, proxy.Lookups);
        Assert.Equal("LAN-1", cart.OrderCode);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Cart_change_between_commit_and_hydration_is_refused_and_keeps_the_intent()
    {
        using var f = new Fixture();
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        f.Business.Snapshot = Authoritative();
        f.Business.OnSnapshot = () => f.Cart.AddConfigured(Tea(), [], "", 1);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Workspace.SaveCurrentAsync());
        Assert.NotNull(f.Store.Pending); Assert.Equal(0, f.Store.Clears);
    }

    [Fact]
    public async Task Pending_intent_for_a_different_cart_blocks_without_overwriting_it()
    {
        using var f = new Fixture();
        f.Store.Pending = new LanSaveDraftBillCommand(Guid.NewGuid(), [new("tea", 5, [], "ít đá")]);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Workspace.SaveCurrentAsync());
        Assert.Equal(5, f.Store.Pending.Lines.Single().Quantity);
        Assert.Equal(0, f.Business.Posts); Assert.Equal(0, f.Store.Clears);
    }

    [Fact]
    public async Task Closed_shift_or_missing_permission_blocks_before_any_write_or_post()
    {
        using var f = new Fixture();
        f.Session.Allowed = false;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => f.Workspace.SaveCurrentAsync());
        Assert.Null(f.Store.Pending); Assert.Equal(0, f.Business.Posts);

        using var closed = new Fixture(); closed.Session.OpenShift = false;
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => closed.Workspace.SaveCurrentAsync());
        Assert.Null(closed.Store.Pending);
    }

    [Fact]
    public async Task Unchanged_tracked_bill_is_returned_without_any_draft_write_or_post()
    {
        var cart = TakeawayCart();
        cart.LoadBill(OpenBill.Capture("bill-1", Coded(TakeawayCart()), 3));
        using var f = new Fixture(cart);
        f.Business.Snapshot = Authoritative(revision: 3);

        var saved = Assert.IsType<OpenBill>(await f.Workspace.SaveCurrentAsync());

        Assert.Equal("bill-1", saved.Id);
        Assert.Equal(3, saved.Revision);
        Assert.Equal(0, f.Business.Posts); Assert.Equal(0, f.Business.Lookups);
        Assert.Null(f.Store.Pending); Assert.Equal(0, f.Store.Clears);
    }

    [Fact]
    public async Task Tracked_bill_that_no_longer_matches_the_cart_is_refused()
    {
        var cart = TakeawayCart();
        cart.LoadBill(OpenBill.Capture("bill-1", Coded(TakeawayCart()), 3));
        using var f = new Fixture(cart);
        f.Business.Snapshot = Authoritative(quantity: 5, revision: 3);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Workspace.SaveCurrentAsync());
        Assert.Equal(0, f.Business.Posts); Assert.Null(f.Store.Pending);
    }

    [Theory]
    [InlineData("combo")] [InlineData("customer")] [InlineData("delivery-channel")] [InlineData("waiter-source")]
    public async Task Unsupported_cart_context_fails_closed_without_posting_caller_totals(string shape)
    {
        var cart = TakeawayCart();
        switch (shape)
        {
            case "combo":
                cart.AddCombo(new ComboProduct("combo", "Combo", 40_000m, 0),
                    [new CartComboComponent("slot", "Slot", "tea", "Trà", 20_000m)], "", 1);
                break;
            case "customer":
                cart.AttachCustomer(new CustomerSnapshot("c1", "Khách", "0900***123", "Bạc"));
                break;
            // "discount" used to be refused here; the Server now computes it from an intent, so it is supported and has
            // its own coverage (Snapshot_export_is_purpose_bound... and LanDraftBillDiscountTests).
            case "delivery-channel":
                cart.SetSalesChannel(SalesChannel.Delivery);
                break;
            default:
                cart.SetSource(OrderSource.Qr);
                break;
        }
        using var f = new Fixture(cart);
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 1m, .08m);
        f.Business.Snapshot = Authoritative();
        await Assert.ThrowsAnyAsync<Exception>(() => f.Workspace.SaveCurrentAsync());
        Assert.Equal(0, f.Business.Posts); Assert.Null(f.Store.Pending); Assert.Null(LanSalesBillSnapshot.FromBill(OpenBill.Capture("x", Coded(cart))));
    }

    [Fact]
    public async Task Table_draft_requires_an_actor_owned_reservation_before_it_can_post()
    {
        var table = new DiningTableSnapshot("t1", "Bàn 1", "area", "Tầng 1");
        var draft = TakeawayCart();
        draft.AttachDiningTable(table);
        using var missing = new Fixture(draft);
        missing.Business.Reservation = new(LanTableReservationOutcome.Missing);
        await Assert.ThrowsAsync<InvalidOperationException>(() => missing.Workspace.SaveCurrentAsync());
        Assert.Equal(0, missing.Business.Posts); Assert.Null(missing.Store.Pending);

        var ownedCart = TakeawayCart();
        ownedCart.AttachDiningTable(table);
        using var owned = new Fixture(ownedCart);
        owned.Business.Reservation = new(LanTableReservationOutcome.Applied, "t1", "rev-9", DiningTableStatus.Occupied, Guid.NewGuid());
        owned.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        owned.Business.Snapshot = Authoritative(table: table);
        Assert.NotNull(await owned.Workspace.SaveCurrentAsync());
        Assert.Equal("t1", owned.Business.LastTableId);
        Assert.Equal("rev-9", owned.Business.LastTableRevision);
        Assert.Equal(SalesChannel.DineIn, owned.Cart.SalesChannel);
        Assert.Equal("t1", owned.Cart.DiningTable?.TableId);
    }

    [Fact]
    public void Snapshot_export_is_purpose_bound_and_rejects_unsupported_or_tampered_bills()
    {
        var cart = Coded(TakeawayCart());
        var exported = Assert.IsType<LanSalesBillSnapshot>(LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-1", cart, 4)));
        Assert.Equal(.08m, exported.VatRate);
        Assert.Equal(cart.Total, exported.Total);
        Assert.Equal("ít đá", exported.Lines.Single().Note);

        var roundTripped = exported.RestoreBill();
        Assert.Equal("bill-1", roundTripped.Id);
        Assert.Equal(4, roundTripped.Revision);
        Assert.Equal(cart.OrderCode, roundTripped.OrderCode);
        Assert.Equal(cart.PaymentSnapshotKey(), roundTripped.RestoreCart().PaymentSnapshotKey());

        var withOptions = Coded(new Cart());
        withOptions.SetVatRate(.08m);
        withOptions.AddConfigured(Tea(), [new CartSelectedOption("size", "Cỡ", "l", "Lớn", 5_000m)], "", 1);
        var optionSnapshot = Assert.IsType<LanSalesBillSnapshot>(LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-4", withOptions, 1)));
        Assert.Equal(25_000m, optionSnapshot.RestoreBill().RestoreCart().Lines.Single().UnitPrice);

        // A booking now travels through the projection: the Client cannot price with it, but it must be able to name
        // the booking on a deposit command, and the payment snapshot key must survive the round trip intact.
        var booked = Coded(TakeawayCart());
        var booking = new ReservationSnapshot("booking-1", "Khách", "0900***123", "t1", "Bàn 1", "a1", "Khu A", 50_000m);
        booked.AttachReservation(booking);
        var bookingSnapshot = Assert.IsType<LanSalesBillSnapshot>(LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-5", booked, 1)));
        Assert.Equal(booking, bookingSnapshot.Reservation);
        Assert.Equal(booked.PaymentSnapshotKey(), bookingSnapshot.RestoreBill().RestoreCart().PaymentSnapshotKey());
        Assert.Throws<InvalidOperationException>(() => (bookingSnapshot with
        {
            Reservation = booking with { Id = " " }
        }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (bookingSnapshot with
        {
            Reservation = booking with { DepositBalance = -1m }
        }).RestoreBill());

        // A Server-computed discount now travels through the projection, and the payment snapshot key must survive it.
        var discounted = Coded(TakeawayCart());
        discounted.ApplyAdjustment(DiscountCalculator.ManualPercentage(discounted, 10m, "test", Actor()));
        var discountedSnapshot = Assert.IsType<LanSalesBillSnapshot>(
            LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-2", discounted)));
        var adjustment = Assert.Single(discountedSnapshot.Adjustments!);
        Assert.Equal(4_000m, adjustment.Amount);
        Assert.Equal(discounted.PaymentSnapshotKey(), discountedSnapshot.RestoreBill().RestoreCart().PaymentSnapshotKey());
        Assert.Throws<InvalidOperationException>(() => (discountedSnapshot with
        {
            Adjustments = [adjustment with { Amount = 0m }]
        }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (discountedSnapshot with
        {
            Adjustments = [adjustment with { Kind = (PriceAdjustmentKind)99 }]
        }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (discountedSnapshot with
        {
            Adjustments = [adjustment with { Label = new string('x', 121) }]
        }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (discountedSnapshot with
        {
            Adjustments = [adjustment with { Allocations = [new AdjustmentAllocation("a", " ", 1m, 0m)] }]
        }).RestoreBill());

        var customerCart = Coded(TakeawayCart());
        customerCart.AttachCustomer(new CustomerSnapshot("c1", "Khách", "0900***123", "Bạc"));
        Assert.Null(LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-3", customerCart)));

        Assert.Throws<InvalidOperationException>(() => (exported with { Total = 1m }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { Lines = [] }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { Revision = -1 }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { VatRate = 1.5m }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { State = OpenBillState.Paid }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { OrderCode = " " }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { Lines = [null!] }).RestoreBill());
    }

    [Fact]
    public async Task Snapshot_projection_carries_no_customer_identity_or_raw_cart_json()
    {
        using var f = new Fixture();
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        f.Business.Snapshot = Authoritative();
        Assert.NotNull(await f.Workspace.SaveCurrentAsync());
        var json = JsonSerializer.Serialize(f.Business.LastSnapshot);
        Assert.DoesNotContain("CartJson", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Customer", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0900", json, StringComparison.Ordinal);
    }

    public class BusinessProxy : DispatchProxy
    {
        public int Posts, Lookups, Snapshots;
        public List<Guid> PostedIds = [];
        public List<LanDraftBillLine> PostedLines = [];
        public LanSaveDraftBillCommand? LastCommand;
        public LanSalesBillSnapshot? LastSnapshot;
        public string? LastTableId, LastTableRevision;
        public LanDraftBillResult? LookupReceipt, PostResult;
        public LanSalesBillSnapshot? Snapshot;
        public LanTableReservationResult? Reservation;
        public LanTablesSnapshot? Tables;
        public Action? OnSnapshot;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case nameof(ILanBusinessClient.SaveDraftBillAsync):
                    Posts++;
                    LastCommand = (LanSaveDraftBillCommand)args![0]!;
                    PostedIds.Add(LastCommand.CommandId);
                    PostedLines = LastCommand.Lines.ToList();
                    LastTableId = LastCommand.TableId; LastTableRevision = LastCommand.ExpectedTableRevision;
                    return Task.FromResult(PostResult);
                case nameof(ILanBusinessClient.FindDraftBillReceiptAsync):
                    Lookups++; return Task.FromResult(LookupReceipt);
                case nameof(ILanBusinessClient.SalesBillSnapshotAsync):
                    Snapshots++; OnSnapshot?.Invoke();
                    LastSnapshot = Snapshot;
                    return Task.FromResult(Snapshot is not null && Snapshot.BillId == (string?)args![0] ? Snapshot : null);
                case nameof(ILanBusinessClient.FindCurrentTableReservationAsync):
                    return Task.FromResult(Reservation);
                case nameof(ILanBusinessClient.TablesAsync):
                    return Task.FromResult(Tables);
                default:
                    throw new NotSupportedException(method.Name);
            }
        }
    }

    public class SessionProxy : DispatchProxy
    {
        private Action? _changed;
        public string Actor = "actor";
        public bool Allowed = true, OpenShift = true;
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var now = DateTimeOffset.UtcNow;
            return method!.Name switch
            {
                "get_User" => new UserAccount(Actor, Actor, Actor.ToUpperInvariant(), Actor, UserRole.Administrator,
                    "hash", PermissionClaimCatalog.EveryPermission, true, now, now),
                "get_WorkSession" => new WorkSession("shift", Actor, Actor, UserRole.Administrator,
                    DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now),
                "get_IsAuthenticated" => true,
                "get_HasOpenShift" => OpenShift,
                nameof(IPosSession.HasPermission) => Allowed,
                nameof(IPosSession.RefreshAsync) => Task.CompletedTask,
                "add_Changed" => Add((Action)args![0]!), "remove_Changed" => Remove((Action)args![0]!),
                _ => throw new NotSupportedException(method.Name)
            };
        }
        private object? Add(Action a) { _changed += a; return null; }
        private object? Remove(Action a) { _changed -= a; return null; }
    }

    private sealed class Storage : ILanDraftBillIntentStore
    {
        public LanSaveDraftBillCommand? Pending;
        public int Clears;
        public Task SavePendingDraftBillAsync(LanSaveDraftBillCommand command, string actorId, string shiftId, CancellationToken cancellationToken = default)
        { Pending = JsonSerializer.Deserialize<LanSaveDraftBillCommand>(JsonSerializer.Serialize(command)); return Task.CompletedTask; }
        public Task<LanDraftBillIntentLoadResult> LoadPendingDraftBillAsync(string actorId, string shiftId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pending is null ? LanDraftBillIntentLoadResult.None() : LanDraftBillIntentLoadResult.Restored(Pending));
        public Task ClearPendingDraftBillAsync(Guid commandId, string actorId, string shiftId, CancellationToken cancellationToken = default)
        { Clears++; if (Pending?.CommandId == commandId) Pending = null; return Task.CompletedTask; }
    }
}
