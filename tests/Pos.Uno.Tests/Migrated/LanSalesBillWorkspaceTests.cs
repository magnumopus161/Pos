using System.Reflection;
using System.Text.Json;
using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// The LAN client bill-save boundary. Authority stays on the server: the client never invents a
/// bill, code, price or total, and an unresolved intent is never overwritten or cleared.
/// </summary>
public sealed class LanSalesBillWorkspaceTests
{
    private static Product Tea(decimal price = 20_000m) => new("tea", "Trà", price, "Đồ uống", null, true, false, "drinks");

    /// <summary>A published price book for the test cart's own product, so the Server has a real applied price to state.</summary>
    private static PriceBook Book() => new("book", "BOOK", "Giá tại quầy", [SalesChannel.Takeaway],
        [new ProductPrice("tea", 22_000m)], DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1),
        TimeZoneInfo.Local.Id, Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59), 10,
        Status: PricingRuleStatus.Published);

    /// <summary>A published service charge, which feeds the cart total the Client must reproduce exactly.</summary>
    private static ServiceChargeRule Charge() => new("charge", "SERVICE", "Phụ thu", [SalesChannel.Takeaway],
        ServiceChargeKind.FixedAmount, 1_000m, ServiceChargeVatTreatment.Taxable,
        DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddDays(1), TimeZoneInfo.Local.Id,
        Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59), Status: PricingRuleStatus.Published);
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
        // Mirror what FromBill produces, including the routing/identity metadata: a hand-built fixture that omitted it
        // described a different bill from the cart it was built from (a table cart is dine-in, not takeaway).
        return new LanSalesBillSnapshot(billId, code, revision, state,
            cart.Lines.Select(line => new LanSalesBillLine(line.Product, line.Quantity, line.SelectedOptions, line.Note)).ToArray(),
            vat, cart.Total, table, reservation, null, cart.Source, cart.SalesChannel, cart.BranchId);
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
            Workspace = new(Cart, business, Store, Workflow, session, Store);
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
    public async Task Save_sends_coupon_identity_only_and_adopts_server_computed_amount()
    {
        var cart = Coded(TakeawayCart());
        var now = DateTimeOffset.UtcNow;
        cart.ApplyAdjustment(DiscountCalculator.Coupon(cart, new Coupon("coupon-1", "SAVE10", "Coupon 10%",
            PriceAdjustmentKind.Percentage, 10m, now.AddDays(-1), now.AddDays(1)), now));
        using var f = new Fixture(cart);
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, cart.Total, .08m);
        f.Business.Snapshot = Assert.IsType<LanSalesBillSnapshot>(LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-1", cart, 1)));

        await f.Workspace.SaveCurrentAsync();

        Assert.Equal("coupon-1", f.Business.LastCommand!.CouponId);
        Assert.Null(f.Business.LastCommand.Discounts);
        var json = JsonSerializer.Serialize(f.Business.LastCommand);
        Assert.DoesNotContain("\"Amount\"", json);
        Assert.DoesNotContain("SAVE10", json);
        Assert.Equal(4_000m, Assert.Single(f.Cart.Adjustments).Amount);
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
    public async Task Save_sends_loyalty_points_and_order_identity_not_the_client_discount_amount()
    {
        var cart = Coded(TakeawayCart(), "LOYALTY-1");
        var customer = new CustomerSnapshot("c1", "Khách", "0900***123", "Bạc");
        cart.AttachCustomer(customer);
        var policy = new LoyaltyPolicy(RedemptionVndPerPoint: 1_000m);
        cart.ApplyAdjustment(DiscountCalculator.LoyaltyRedemption(cart, 5, policy, customer.Id, Actor()));
        using var f = new Fixture(cart);
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LOYALTY-1", 1, cart.Total, .08m);
        f.Business.Snapshot = Assert.IsType<LanSalesBillSnapshot>(LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-1", cart, 1)));

        await f.Workspace.SaveCurrentAsync();

        Assert.Equal("LOYALTY-1", f.Business.LastCommand!.RequestedOrderCode);
        Assert.Equal("c1", f.Business.LastCommand.CustomerId);
        Assert.Equal(5, f.Business.LastCommand.LoyaltyPoints);
        var json = JsonSerializer.Serialize(f.Business.LastCommand);
        Assert.DoesNotContain("\"Amount\"", json);
        Assert.DoesNotContain("0900***123", json);
    }

    [Fact]
    public async Task Save_sends_customer_id_only_and_adopts_the_server_masked_snapshot()
    {
        var cart = Coded(TakeawayCart());
        cart.AttachCustomer(new CustomerSnapshot("c1", "Khách", "0900***123", "Bạc"));
        using var f = new Fixture(cart);
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, cart.Total, .08m);
        f.Business.Snapshot = Assert.IsType<LanSalesBillSnapshot>(LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-1", cart, 1)));

        var saved = Assert.IsType<OpenBill>(await f.Workspace.SaveCurrentAsync());

        Assert.Equal("c1", f.Business.LastCommand!.CustomerId);
        var json = JsonSerializer.Serialize(f.Business.LastCommand);
        Assert.DoesNotContain("Khách", json);
        Assert.DoesNotContain("0900***123", json);
        Assert.Equal("c1", saved.RestoreCart().CustomerSnapshot?.Id);
    }
    [Fact]
    public async Task Save_persists_before_post_and_hydrates_only_server_prices_then_acknowledges()
    {
        // The local price and service charge are provisional on purpose: the Server must recompute the bill.
        var cart = new Cart();
        cart.SetVatRate(.08m);
        var now = DateTimeOffset.UtcNow;
        cart.ConfigurePricing(
            [new PriceBook("client-book", "CLIENT", "Client preview", [SalesChannel.Takeaway],
                [new ProductPrice("tea", 25_000m)], now.AddDays(-1), now.AddDays(1), TimeZoneInfo.Utc.Id,
                [], TimeOnly.MinValue, new TimeOnly(23, 59), Status: PricingRuleStatus.Published)],
            [new ServiceChargeRule("client-charge", "CLIENT-SERVICE", "Client preview", [SalesChannel.Takeaway],
                ServiceChargeKind.Percentage, 10m, ServiceChargeVatTreatment.Taxable, now.AddDays(-1), now.AddDays(1),
                TimeZoneInfo.Utc.Id, [], TimeOnly.MinValue, new TimeOnly(23, 59), Status: PricingRuleStatus.Published)]);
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
    public async Task Tracked_bill_with_non_default_routing_metadata_is_returned_unchanged_without_any_write()
    {
        // A bill created by another flow (waiter / self-order / online) or in a branch-configured shop carries an order
        // source and a branch that are not the defaults. Hydrating it and re-saving it UNCHANGED must not be mistaken
        // for an unsupported edit: the routing metadata travels with the projection precisely so such a bill can be
        // opened and paid on another register.
        var routed = Coded(TakeawayCart());
        routed.SetSource(OrderSource.Qr);
        routed.ConfigurePricing([], [], "BRANCH-E2E");
        var cart = TakeawayCart();
        cart.LoadBill(OpenBill.Capture("bill-1", routed, 3));
        using var f = new Fixture(cart);
        f.Business.Snapshot = new LanSalesBillSnapshot("bill-1", "LAN-1", 3, OpenBillState.Open,
            routed.Lines.Select(line => new LanSalesBillLine(line.Product, line.Quantity, line.SelectedOptions, line.Note)).ToArray(),
            routed.VatRate, routed.Total, null, null, null, routed.Source, routed.SalesChannel, routed.BranchId);

        var saved = Assert.IsType<OpenBill>(await f.Workspace.SaveCurrentAsync());

        Assert.Equal("bill-1", saved.Id);
        Assert.Equal(OrderSource.Qr, f.Cart.Source);
        Assert.Equal("BRANCH-E2E", f.Cart.BranchId);
        Assert.Equal(0, f.Business.Posts); Assert.Null(f.Store.Pending);
    }

    [Fact]
    public async Task Tracked_bill_that_no_longer_matches_the_cart_is_refused()
    {
        var cart = TakeawayCart();
        cart.LoadBill(OpenBill.Capture("bill-1", Coded(TakeawayCart()), 3));
        using var f = new Fixture(cart);
        f.Business.Snapshot = Authoritative(quantity: 5, revision: 3);
        // Quantity commands only support plain (no options/note) uniquely identified lines.
        await Assert.ThrowsAsync<NotSupportedException>(() => f.Workspace.SaveCurrentAsync());
        Assert.Equal(0, f.Business.Posts); Assert.Null(f.Store.Pending);
    }

    [Theory]
    [InlineData(LanBillEditIntentKind.Quantity)]
    [InlineData(LanBillEditIntentKind.LineNote)]
    [InlineData(LanBillEditIntentKind.LineOptions)]
    [InlineData(LanBillEditIntentKind.LineAddition)]
    [InlineData(LanBillEditIntentKind.LineRemoval)]
    public async Task Each_supported_single_edit_sends_only_intent_and_adopts_authoritative_revision(LanBillEditIntentKind kind)
    {
        var initial = new Cart();
        initial.SetVatRate(.08m);
        initial.AddConfigured(Tea(), [], "", 1);
        if (kind == LanBillEditIntentKind.LineRemoval)
            initial.AddConfigured(new Product("coffee", "Coffee", 30_000m, "Drinks"), [], "", 1);
        var before = OpenBill.Capture("bill-1", Coded(initial), 3);
        var cart = new Cart(); cart.LoadBill(before);
        switch (kind)
        {
            case LanBillEditIntentKind.Quantity: cart.Lines[0].Quantity = 2; break;
            case LanBillEditIntentKind.LineNote: cart.Lines[0].Note = "new"; break;
            case LanBillEditIntentKind.LineOptions:
                var replacement = new Cart(); replacement.SetVatRate(.08m);
                replacement.AddConfigured(Tea(), [new("size", "Size", "large", "Large", 5_000m)], "", 1);
                cart.LoadBill(OpenBill.Capture("bill-1", Coded(replacement), 3)); break;
            case LanBillEditIntentKind.LineAddition:
                cart.AddConfigured(new Product("coffee", "Coffee", 30_000m, "Drinks"),
                    [new CartSelectedOption("size", "Size", "large", "Large", 5_000m)], "", 1); break;
            case LanBillEditIntentKind.LineRemoval: cart.Change(cart.Lines[1], -1); break;
        }
        var after = LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-1", cart, 4));
        using var f = new Fixture(cart);
        f.Business.Snapshot = LanSalesBillSnapshot.FromBill(before);
        f.Business.OnEdit = () =>
        {
            Assert.Equal(kind, f.Store.Edit!.Kind);
            var reloadedIntent = JsonSerializer.Deserialize<LanBillEditIntent>(JsonSerializer.Serialize(f.Store.Edit))!;
            if (kind == LanBillEditIntentKind.LineOptions)
            {
                var sent = Assert.IsType<LanChangeBillLineOptionsCommand>(f.Business.LastEdit!.LineOptions);
                var stored = Assert.IsType<LanChangeBillLineOptionsCommand>(reloadedIntent.LineOptions);
                Assert.Equal(new LanBillOptionSelection("size", "large"), Assert.Single(sent.Selections));
                Assert.Equal(sent.Selections, stored.Selections);
            }
            if (kind == LanBillEditIntentKind.LineAddition)
            {
                var sent = Assert.IsType<LanAddBillLineCommand>(f.Business.LastEdit!.LineAddition);
                var stored = Assert.IsType<LanAddBillLineCommand>(reloadedIntent.LineAddition);
                Assert.Equal(new LanBillOptionSelection("size", "large"), Assert.Single(sent.Selections));
                Assert.Equal(sent.Selections, stored.Selections);
            }
            f.Business.Snapshot = after;
            f.Business.EditReceipt = new(LanBillEditOutcome.Applied, 4);
        };
        Assert.Equal(4, (await f.Workspace.SaveCurrentAsync())!.Revision);
        Assert.Equal(kind, f.Business.LastEdit!.Kind);
        Assert.DoesNotContain("Total", JsonSerializer.Serialize(f.Business.LastEdit));
        Assert.Equal(1, f.Business.EditPosts);
        Assert.Null(f.Store.Edit);
    }

    [Fact]
    public async Task Stale_tracked_revision_never_creates_an_edit_intent()
    {
        var cart = TakeawayCart();
        cart.LoadBill(OpenBill.Capture("bill-1", Coded(TakeawayCart()), 3));
        cart.Lines[0].Note = "new";
        using var f = new Fixture(cart);
        f.Business.Snapshot = Authoritative(revision: 4);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Workspace.SaveCurrentAsync());
        Assert.Null(f.Store.Edit);
        Assert.Equal(0, f.Business.EditPosts);
    }

    [Fact]
    public async Task Tracked_note_edit_persists_intent_uses_server_CAS_and_hydrates_before_clear()
    {
        var cart = TakeawayCart();
        cart.LoadBill(OpenBill.Capture("bill-1", Coded(TakeawayCart()), 3));
        cart.Lines.Single().Note = "mới";
        using var f = new Fixture(cart);
        f.Business.Snapshot = Authoritative(revision: 3);
        f.Business.OnEdit = () =>
        {
            Assert.NotNull(f.Store.Edit);
            Assert.Equal(3, f.Store.Edit.LineNote!.ExpectedRevision);
            f.Business.Snapshot = Authoritative(note: "mới", revision: 4);
            f.Business.EditReceipt = new(LanBillEditOutcome.Applied, 4);
        };
        var saved = Assert.IsType<OpenBill>(await f.Workspace.SaveCurrentAsync());
        Assert.Equal(4, saved.Revision);
        Assert.Equal("mới", f.Cart.Lines.Single().Note);
        Assert.Equal(1, f.Business.EditPosts);
        Assert.Equal(0, f.Business.Posts);
        Assert.Null(f.Store.Edit);
    }

    [Fact]
    public async Task Tracked_edit_lost_reply_recovers_by_lookup_without_another_POST()
    {
        var cart = TakeawayCart();
        cart.LoadBill(OpenBill.Capture("bill-1", Coded(TakeawayCart()), 3));
        cart.Lines.Single().Note = "mới";
        using var f = new Fixture(cart);
        f.Business.Snapshot = Authoritative(revision: 3);
        f.Business.OnEdit = () => f.Business.Snapshot = Authoritative(note: "mới", revision: 4);
        await Assert.ThrowsAsync<InvalidOperationException>(() => f.Workspace.SaveCurrentAsync());
        Assert.NotNull(f.Store.Edit);
        f.Business.EditReceipt = new(LanBillEditOutcome.Replayed, 4);
        Assert.NotNull(await f.Workspace.SaveCurrentAsync());
        Assert.Equal(1, f.Business.EditPosts);
        Assert.Null(f.Store.Edit);
    }

    [Fact]
    public async Task Multiple_tracked_line_changes_fail_before_any_partial_edit()
    {
        var cart = TakeawayCart();
        cart.LoadBill(OpenBill.Capture("bill-1", Coded(TakeawayCart()), 3));
        cart.Lines.Single().Note = "mới";
        cart.Lines.Single().Quantity = 3;
        using var f = new Fixture(cart);
        f.Business.Snapshot = Authoritative(revision: 3);
        await Assert.ThrowsAsync<NotSupportedException>(() => f.Workspace.SaveCurrentAsync());
        Assert.Null(f.Store.Edit);
        Assert.Equal(0, f.Business.EditPosts);
    }

    [Theory]
    [InlineData("orphan-booking")]
    public async Task Unsupported_context_is_not_silently_dropped(string context)
    {
        using var f = new Fixture();
        if (context == "orphan-booking") f.Cart.AttachReservation(new(Guid.NewGuid().ToString("N"), "Khách", "***", "t", "T", "a", "A", 0));
        // "branch" and "dine-in-without-table" used to be refused here. Routing/identity metadata now travels with the
        // projection, and draft prices/service charges are now recomputed by the Server rather than rejected here.
        await Assert.ThrowsAsync<NotSupportedException>(() => f.Workspace.SaveCurrentAsync());
        Assert.Null(f.Store.Pending);
        Assert.Equal(0, f.Business.Posts);
    }

    [Theory]
    [InlineData("combo")]
    [InlineData("price-override")]
    [InlineData("inventory-override")]
    [InlineData("kitchen-sent")]
    public async Task Unsupported_cart_context_fails_closed_without_posting_caller_totals(string shape)
    {
        var cart = TakeawayCart();
        switch (shape)
        {
            case "combo":
                cart.AddCombo(new ComboProduct("combo", "Combo", 40_000m, 0),
                    [new CartComboComponent("slot", "Slot", "tea", "Trà", 20_000m)], "", 1);
                break;
            case "price-override":
                cart.OverridePrice(cart.Lines.Single(), 15_000m, "Manager approved", Actor());
                break;
            case "inventory-override":
                cart.AddConfigured(Tea(), [], "approved shortage", 1,
                    new InventoryOverrideSnapshot("approval", "tea", 1, "Shortage", "cashier", "Cashier",
                        "manager", "Manager", DateTimeOffset.UtcNow));
                break;
            case "kitchen-sent":
                cart.Lines.Single().PreparationStatus = PreparationLineStatus.Sent;
                break;
            // Discounts are recomputed from intent; customer/routing metadata is projected safely.
            default: throw new ArgumentOutOfRangeException(nameof(shape), shape, "Unknown unsupported shape.");
        }
        using var f = new Fixture(cart);
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 1m, .08m);
        f.Business.Snapshot = Authoritative();
        await Assert.ThrowsAsync<NotSupportedException>(() => f.Workspace.SaveCurrentAsync());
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
        // A customer record is display/identity only, so it now travels too: the Server keeps the real record and does
        // any accrual itself, and a customer bill created on the Server must be payable from another register.
        var customerSnapshot = Assert.IsType<LanSalesBillSnapshot>(
            LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-3", customerCart)));
        Assert.Equal(customerCart.CustomerSnapshot, customerSnapshot.Customer);
        Assert.Equal(customerCart.PaymentSnapshotKey(), customerSnapshot.RestoreBill().RestoreCart().PaymentSnapshotKey());
        Assert.Throws<InvalidOperationException>(() => (customerSnapshot with
        {
            Customer = customerSnapshot.Customer! with { Id = " " }
        }).RestoreBill());

        // A shop that uses price rules or service charges produces bills whose money the Client cannot compute. The
        // Server states it, and the projection carries it EXACTLY, so the total and the payment snapshot key survive.
        var priced = Coded(TakeawayCart());
        priced.ConfigurePricing([Book()], [Charge()], "BRANCH-1");
        Assert.NotEmpty(priced.AppliedPrices);
        Assert.NotEmpty(priced.AppliedServiceCharges);
        var pricedSnapshot = Assert.IsType<LanSalesBillSnapshot>(
            LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-priced", priced)));
        Assert.Equal(priced.Total, pricedSnapshot.Total);
        var pricedRestored = pricedSnapshot.RestoreBill().RestoreCart();
        Assert.Equal(priced.PaymentSnapshotKey(), pricedRestored.PaymentSnapshotKey());
        Assert.Equal(priced.Total, pricedRestored.Total);
        Assert.Equal(priced.ServiceChargeTotal, pricedRestored.ServiceChargeTotal);
        Assert.Equal(priced.Lines.Single().ScheduledUnitPrice, pricedRestored.Lines.Single().ScheduledUnitPrice);
        // Tampering with the Server's own money must fail closed rather than rebuild a different bill.
        Assert.Throws<InvalidOperationException>(() => (pricedSnapshot with
        {
            AppliedServiceCharges = [pricedSnapshot.AppliedServiceCharges![0] with { Kind = (ServiceChargeKind)99 }]
        }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (pricedSnapshot with
        {
            AppliedPrices = [pricedSnapshot.AppliedPrices![0] with { RuleId = " " }]
        }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (pricedSnapshot with
        {
            AppliedServiceCharges = [pricedSnapshot.AppliedServiceCharges![0] with { Amount = -1m }]
        }).RestoreBill());
        // Dropping the Server's service charge would understate the bill, so the total check must reject it.
        Assert.Throws<InvalidOperationException>(() => (pricedSnapshot with { AppliedServiceCharges = null }).RestoreBill());

        // Routing/identity metadata now travels, because it carries no money of its own: a waiter/self-order/online
        // bill, or any bill in a branch-configured shop, could otherwise not be opened and paid on another register.
        foreach (var source in new[] { OrderSource.Table, OrderSource.Qr, OrderSource.Delivery, OrderSource.Manual })
        {
            var sourced = Coded(TakeawayCart());
            sourced.SetSource(source);
            var sourcedSnapshot = Assert.IsType<LanSalesBillSnapshot>(
                LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-src", sourced, 2)));
            Assert.Equal(source, sourcedSnapshot.Source);
            Assert.Equal(sourced.PaymentSnapshotKey(), sourcedSnapshot.RestoreBill().RestoreCart().PaymentSnapshotKey());
            Assert.Equal(source, sourcedSnapshot.RestoreBill().RestoreCart().Source);
        }

        var delivery = Coded(TakeawayCart());
        delivery.SetSalesChannel(SalesChannel.Delivery);
        var deliverySnapshot = Assert.IsType<LanSalesBillSnapshot>(
            LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-chan", delivery, 1)));
        Assert.Equal(SalesChannel.Delivery, deliverySnapshot.SalesChannel);
        Assert.Equal(delivery.PaymentSnapshotKey(), deliverySnapshot.RestoreBill().RestoreCart().PaymentSnapshotKey());

        var branched = Coded(TakeawayCart());
        branched.ConfigurePricing([], [], "BRANCH-1");
        var branchSnapshot = Assert.IsType<LanSalesBillSnapshot>(
            LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-branch", branched, 1)));
        Assert.Equal("BRANCH-1", branchSnapshot.BranchId);
        Assert.Equal(branched.PaymentSnapshotKey(), branchSnapshot.RestoreBill().RestoreCart().PaymentSnapshotKey());
        Assert.Equal("BRANCH-1", branchSnapshot.RestoreBill().RestoreCart().BranchId);

        // Tampered or undefined metadata must fail closed rather than rebuild a different bill.
        Assert.Throws<InvalidOperationException>(() => (branchSnapshot with { BranchId = " " }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (branchSnapshot with { BranchId = new string('x', 129) }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (branchSnapshot with { Source = (OrderSource)99 }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (branchSnapshot with { SalesChannel = (SalesChannel)99 }).RestoreBill());

        // The pricing contexts are CARRIED, not refused: a shop that uses price rules or service charges produces bills
        // whose money the Client cannot compute, so the Server states it and the projection reproduces it exactly. The
        // round-trip coverage (key, total, service-charge total, scheduled unit price) lives in the test below; what
        // must stay refused is anything needing per-line data this projection does not carry.
        var comboCart = Coded(TakeawayCart());
        comboCart.AddCombo(new ComboProduct("combo", "Combo", 40_000m, 0),
            [new CartComboComponent("slot", "Slot", "tea", "Trà", 20_000m)], "", 1);
        Assert.Null(LanSalesBillSnapshot.FromBill(OpenBill.Capture("bill-combo", comboCart)));

        Assert.Throws<InvalidOperationException>(() => (exported with { Total = 1m }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { Lines = [] }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { Revision = -1 }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { VatRate = 1.5m }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { State = OpenBillState.Paid }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { OrderCode = " " }).RestoreBill());
        Assert.Throws<InvalidOperationException>(() => (exported with { Lines = [null!] }).RestoreBill());
    }

    [Fact]
    public async Task Snapshot_projection_carries_no_raw_cart_json_and_only_a_masked_customer()
    {
        using var f = new Fixture();
        f.Business.PostResult = new(LanDraftBillOutcome.Applied, "bill-1", "LAN-1", 1, 43_200m, .08m);
        f.Business.Snapshot = Authoritative();
        Assert.NotNull(await f.Workspace.SaveCurrentAsync());
        var json = JsonSerializer.Serialize(f.Business.LastSnapshot);
        Assert.DoesNotContain("CartJson", json, StringComparison.OrdinalIgnoreCase);

        // A customer travels as the Server's MASKED display snapshot only. The projection has no field that could carry
        // a full phone number, an address or an email, and the mask is serialized exactly as the Server stated it.
        var withCustomer = Authoritative() with { Customer = new CustomerSnapshot("c1", "Khách", "0900***123", "Bạc") };
        var customerJson = JsonSerializer.Serialize(withCustomer);
        Assert.Contains("0900***123", customerJson, StringComparison.Ordinal);
        Assert.DoesNotContain("CartJson", customerJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Address", customerJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Email", customerJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("0900123123", customerJson, StringComparison.Ordinal);
    }

    public class BusinessProxy : DispatchProxy
    {
        public int Posts, Lookups, Snapshots, EditPosts;
        public LanBillEditIntent? LastEdit;
        public LanBillEditResult? EditReceipt;
        public Action? OnEdit;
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
                case nameof(ILanBusinessClient.FindCommittedBillQuantityAsync):
                case nameof(ILanBusinessClient.FindCommittedBillLineNoteAsync):
                case nameof(ILanBusinessClient.FindCommittedBillLineOptionsAsync):
                case nameof(ILanBusinessClient.FindCommittedBillLineAdditionAsync):
                case nameof(ILanBusinessClient.FindCommittedBillLineRemovalAsync):
                    return Task.FromResult(EditReceipt);
                case nameof(ILanBusinessClient.ChangeBillQuantityAsync):
                    LastEdit = LanBillEditIntent.ForQuantity((LanChangeBillQuantityCommand)args![0]!); goto case "edit";
                case nameof(ILanBusinessClient.ChangeBillLineNoteAsync):
                    LastEdit = LanBillEditIntent.ForLineNote((LanChangeBillLineNoteCommand)args![0]!); goto case "edit";
                case nameof(ILanBusinessClient.ChangeBillLineOptionsAsync):
                    LastEdit = LanBillEditIntent.ForLineOptions((LanChangeBillLineOptionsCommand)args![0]!); goto case "edit";
                case nameof(ILanBusinessClient.AddBillLineAsync):
                    LastEdit = LanBillEditIntent.ForLineAddition((LanAddBillLineCommand)args![0]!); goto case "edit";
                case nameof(ILanBusinessClient.RemoveBillLineAsync):
                    LastEdit = LanBillEditIntent.ForLineRemoval((LanRemoveBillLineCommand)args![0]!); goto case "edit";
                case "edit":
                    EditPosts++; OnEdit?.Invoke(); return Task.FromResult(EditReceipt);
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

    private sealed class Storage : ILanDraftBillIntentStore, ILanBillEditIntentStore
    {
        public LanBillEditIntent? Edit;
        public Task SavePendingBillEditAsync(LanBillEditIntent intent, CancellationToken cancellationToken = default)
        { Edit = intent; return Task.CompletedTask; }
        public Task<LanBillEditIntentLoadResult> LoadPendingBillEditAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Edit is null ? new LanBillEditIntentLoadResult(LanBillEditIntentLoadStatus.None) : new(LanBillEditIntentLoadStatus.Restored, Edit));
        public Task ClearPendingBillEditAsync(Guid commandId, CancellationToken cancellationToken = default)
        { if (Edit?.CommandId == commandId) Edit = null; return Task.CompletedTask; }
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