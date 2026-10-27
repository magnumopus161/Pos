using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

/// <summary>`Mang đi` / `Tại chỗ` / table / `Giao hàng` as a projection of SalesChannel + table snapshot.</summary>
public sealed class ServiceModeTests
{
    private static readonly Product Tea = new("tea", "Trà", 20_000m, "Đồ uống");
    private static readonly DiningTableSnapshot Table = new("t1", "Bàn 1", "a1", "Trệt", Guid.NewGuid().ToString("D"));

    private static Cart CartWithTea(int quantity = 2)
    {
        var cart = new Cart();
        for (var index = 0; index < quantity; index++) cart.Add(Tea);
        return cart;
    }

    private static PriceAdjustment Discount(decimal amount = 1_000m) =>
        new("discount", PriceAdjustmentSource.Manual, PriceAdjustmentKind.FixedAmount, "Giảm", amount, amount);

    // ── Labels ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(SalesChannel.Takeaway, null, "Mang đi")]
    [InlineData(SalesChannel.DineIn, null, "Tại chỗ")]
    [InlineData(SalesChannel.DineIn, "  ", "Tại chỗ")]
    [InlineData(SalesChannel.DineIn, "Bàn 7", "Bàn 7")]
    [InlineData(SalesChannel.Delivery, null, "Giao hàng")]
    [InlineData(SalesChannel.Delivery, "Bàn 7", "Giao hàng")]
    public void Label_is_derived_for_all_four_cases_and_never_blank_or_takeaway_for_dine_in(
        SalesChannel channel, string? table, string expected) =>
        Assert.Equal(expected, ServiceModes.Label(channel, table));

    [Fact]
    public void Mode_projection_distinguishes_unassigned_dine_in_from_a_table()
    {
        Assert.Equal(ServiceMode.Takeaway, ServiceModes.From(SalesChannel.Takeaway, false));
        Assert.Equal(ServiceMode.DineInUnassigned, ServiceModes.From(SalesChannel.DineIn, false));
        Assert.Equal(ServiceMode.DineInTable, ServiceModes.From(SalesChannel.DineIn, true));
        Assert.Equal(ServiceMode.Delivery, ServiceModes.From(SalesChannel.Delivery, false));
    }

    [Fact]
    public void Persisted_token_round_trips_and_a_missing_one_reads_as_takeaway()
    {
        foreach (var channel in Enum.GetValues<SalesChannel>())
            Assert.Equal(channel, ServiceModes.FromToken(ServiceModes.Token(channel)));
        Assert.Equal(SalesChannel.Takeaway, ServiceModes.FromToken(null));
        Assert.Equal(SalesChannel.Takeaway, ServiceModes.FromToken("garbage"));
    }

    // ── ApplyServiceMode ─────────────────────────────────────────────────────

    [Fact]
    public void Takeaway_to_unassigned_dine_in_keeps_every_line_and_reprices_once()
    {
        var cart = CartWithTea(3);
        var changes = 0;
        cart.Changed += () => changes++;

        var change = cart.ApplyServiceMode(SalesChannel.DineIn);

        Assert.True(change.Applied);
        Assert.Equal(ServiceMode.DineInUnassigned, change.Mode);
        Assert.Equal(SalesChannel.DineIn, cart.SalesChannel);
        Assert.Null(cart.DiningTable);
        Assert.Equal(3, cart.Lines.Sum(line => line.Quantity));
        Assert.Equal(1, changes); // one transition, one notification/repricing pass
        Assert.Equal(ServiceModes.DineInLabel, ServiceModes.Label(cart));
    }

    [Fact]
    public void A_channel_change_returns_the_adjustments_it_dropped_instead_of_losing_them_silently()
    {
        var cart = CartWithTea();
        cart.ApplyAdjustment(Discount());
        Assert.Equal(1_000m, cart.DiscountTotal);

        var change = cart.ApplyServiceMode(SalesChannel.DineIn);

        var dropped = Assert.Single(change.DroppedAdjustments);
        Assert.Equal("Giảm", dropped.Label);
        Assert.Equal(0m, cart.DiscountTotal);
    }

    [Fact]
    public void Unassigned_dine_in_to_table_and_back_changes_no_money_and_keeps_discounts()
    {
        var cart = CartWithTea();
        cart.ApplyServiceMode(SalesChannel.DineIn);
        cart.ApplyAdjustment(Discount());
        var total = cart.Total;
        var changes = 0;
        cart.Changed += () => changes++;

        var toTable = cart.ApplyServiceMode(SalesChannel.DineIn, Table);
        Assert.Empty(toTable.DroppedAdjustments);
        Assert.Equal(ServiceMode.DineInTable, toTable.Mode);
        Assert.Equal(Table, cart.DiningTable);
        Assert.Equal(total, cart.Total);
        Assert.Equal(1_000m, cart.DiscountTotal);

        var back = cart.ApplyServiceMode(SalesChannel.DineIn);
        Assert.Empty(back.DroppedAdjustments);
        Assert.Equal(ServiceMode.DineInUnassigned, back.Mode);
        Assert.Null(cart.DiningTable);
        Assert.Equal(SalesChannel.DineIn, cart.SalesChannel); // never silently falls back to takeaway
        Assert.Equal(total, cart.Total);
        Assert.Equal(1_000m, cart.DiscountTotal);
        Assert.Equal(2, changes); // each is a notification only
    }

    [Fact]
    public void Takeaway_cannot_carry_a_table()
    {
        var cart = CartWithTea();
        Assert.Throws<InvalidOperationException>(() => cart.ApplyServiceMode(SalesChannel.Takeaway, Table));
        Assert.Equal(SalesChannel.Takeaway, cart.SalesChannel);
        Assert.Null(cart.DiningTable);
    }

    [Fact]
    public void A_tracked_open_bill_refuses_a_mode_change_in_the_domain()
    {
        var cart = CartWithTea();
        cart.AssignOrderCode("ORD-1");
        var bill = OpenBill.Capture("bill-1", cart, 1);
        var tracked = new Cart();
        tracked.LoadBill(bill);

        Assert.Throws<InvalidOperationException>(() => tracked.ApplyServiceMode(SalesChannel.DineIn));
        Assert.Equal(SalesChannel.Takeaway, tracked.SalesChannel);
    }

    [Fact]
    public void A_payment_locked_cart_refuses_a_mode_change()
    {
        var cart = CartWithTea();
        cart.AssignOrderCode("ORD-2");
        var bill = OpenBill.Capture("bill-2", cart, 1) with { State = OpenBillState.PaymentInProgress };
        var locked = new Cart();
        locked.LoadBill(bill);
        Assert.True(locked.IsPaymentLocked);
        Assert.Throws<InvalidOperationException>(() => locked.ApplyServiceMode(SalesChannel.DineIn));
    }

    [Fact]
    public void A_delivery_cart_is_read_only_and_delivery_cannot_be_chosen_here()
    {
        var delivery = new Cart();
        delivery.SetSalesChannel(SalesChannel.Delivery);
        Assert.Throws<InvalidOperationException>(() => delivery.ApplyServiceMode(SalesChannel.DineIn));
        Assert.Throws<InvalidOperationException>(() => delivery.ApplyServiceMode(SalesChannel.Takeaway));
        Assert.Equal(SalesChannel.Delivery, delivery.SalesChannel);
        Assert.Throws<InvalidOperationException>(() => CartWithTea().ApplyServiceMode(SalesChannel.Delivery));
    }

    [Fact]
    public void Dine_in_prices_with_the_dine_in_price_book_and_the_same_order_totals_the_same_with_or_without_a_table()
    {
        var now = DateTimeOffset.UtcNow;
        var book = new PriceBook("book", "DINEIN", "Giá tại chỗ", [SalesChannel.DineIn], [new ProductPrice("tea", 30_000m)],
            now.AddDays(-1), now.AddDays(1), TimeZoneInfo.Utc.Id, [], TimeOnly.MinValue, new TimeOnly(23, 59),
            Status: PricingRuleStatus.Published);

        Cart Build(DiningTableSnapshot? table)
        {
            var cart = CartWithTea();
            cart.ConfigurePricing([book], [], "*", TimeProvider.System);
            cart.ApplyServiceMode(SalesChannel.DineIn, table);
            return cart;
        }

        var unassigned = Build(null);
        var seated = Build(Table);
        var takeaway = CartWithTea();
        takeaway.ConfigurePricing([book], [], "*", TimeProvider.System);

        Assert.Equal(seated.Total, unassigned.Total);
        Assert.NotEqual(takeaway.Total, unassigned.Total); // channel-specific pricing differs only where configured
    }

    // ── New-cart default ─────────────────────────────────────────────────────

    [Fact]
    public void Default_is_unassigned_dine_in_only_when_the_catalog_was_read_and_has_no_table()
    {
        var empty = new Cart();
        Assert.True(empty.DefaultForNewCart(false));
        Assert.Equal(SalesChannel.DineIn, empty.SalesChannel);

        var withTables = new Cart();
        Assert.False(withTables.DefaultForNewCart(true));
        Assert.Equal(SalesChannel.Takeaway, withTables.SalesChannel);

        var unknown = new Cart();
        Assert.False(unknown.DefaultForNewCart(null)); // a failed catalog read never guesses `Tại chỗ`
        Assert.Equal(SalesChannel.Takeaway, unknown.SalesChannel);
    }

    [Fact]
    public void Default_never_touches_a_cart_with_lines_a_tracked_bill_a_locked_cart_a_table_or_delivery()
    {
        var withLines = CartWithTea();
        Assert.False(withLines.DefaultForNewCart(false));
        Assert.Equal(SalesChannel.Takeaway, withLines.SalesChannel);

        var cart = CartWithTea();
        cart.AssignOrderCode("ORD-3");
        var tracked = new Cart();
        tracked.LoadBill(OpenBill.Capture("bill-3", cart, 1));
        Assert.False(tracked.DefaultForNewCart(false));

        var seated = new Cart();
        seated.AttachDiningTable(Table);
        Assert.False(seated.DefaultForNewCart(false));
        Assert.Equal(SalesChannel.DineIn, seated.SalesChannel);
        Assert.NotNull(seated.DiningTable);

        var delivery = new Cart();
        delivery.SetSalesChannel(SalesChannel.Delivery);
        Assert.False(delivery.DefaultForNewCart(false));
        Assert.Equal(SalesChannel.Delivery, delivery.SalesChannel);
    }

    [Fact]
    public void An_explicit_choice_on_an_empty_cart_is_not_overridden_and_clear_starts_a_new_cart()
    {
        var cart = new Cart();
        cart.ApplyServiceMode(SalesChannel.Takeaway); // explicit `Mang đi` even though no table exists
        Assert.False(cart.DefaultForNewCart(false));
        Assert.Equal(SalesChannel.Takeaway, cart.SalesChannel);

        cart.Clear(); // a new cart: Clear itself keeps takeaway, the default is re-applied by the caller
        Assert.Equal(SalesChannel.Takeaway, cart.SalesChannel);
        Assert.True(cart.DefaultForNewCart(false));
        Assert.Equal(SalesChannel.DineIn, cart.SalesChannel);
    }

    [Fact]
    public void Clear_and_open_bill_restore_keep_their_own_channel_semantics()
    {
        var cart = CartWithTea();
        cart.ApplyServiceMode(SalesChannel.DineIn);
        cart.AssignOrderCode("ORD-4");
        var bill = OpenBill.Capture("bill-4", cart, 1);
        var restored = bill.RestoreCart();
        Assert.Equal(SalesChannel.DineIn, restored.SalesChannel); // no default re-inferred from the catalog
        Assert.Null(restored.DiningTable);

        cart.Clear();
        Assert.Equal(SalesChannel.Takeaway, cart.SalesChannel);
    }

    [Fact]
    public void Crash_recovery_round_trips_unassigned_dine_in()
    {
        var cart = CartWithTea();
        cart.ApplyServiceMode(SalesChannel.DineIn);
        var json = System.Text.Json.JsonSerializer.Serialize(cart.CaptureRecoverySnapshot());
        var restored = new Cart();
        restored.RestoreRecoverySnapshot(System.Text.Json.JsonSerializer.Deserialize<CartRecoverySnapshot>(json)!);
        Assert.Equal(SalesChannel.DineIn, restored.SalesChannel);
        Assert.Null(restored.DiningTable);
    }

    [Fact]
    public void Payment_snapshot_key_differs_between_takeaway_and_unassigned_dine_in()
    {
        var takeaway = CartWithTea();
        var dineIn = CartWithTea();
        dineIn.ApplyServiceMode(SalesChannel.DineIn);
        Assert.NotEqual(takeaway.PaymentSnapshotKey(), dineIn.PaymentSnapshotKey());
    }

    // ── Split / merge ────────────────────────────────────────────────────────

    [Fact]
    public void Splitting_an_unassigned_dine_in_bill_gives_two_unassigned_dine_in_bills()
    {
        var cart = CartWithTea(3);
        cart.ApplyServiceMode(SalesChannel.DineIn);
        cart.AssignOrderCode("ORD-5");
        var bill = OpenBill.Capture("bill-5", cart, 1);

        var split = BillOperations.Split(bill, new Dictionary<int, int> { [0] = 1 }, "ORD-5B");

        Assert.Equal(SalesChannel.DineIn, split.Source.RestoreCart().SalesChannel);
        Assert.Equal(SalesChannel.DineIn, split.Target.RestoreCart().SalesChannel);
        Assert.Null(split.Target.RestoreCart().DiningTable);
    }

    [Fact]
    public void Splitting_a_table_bill_keeps_the_old_rule_new_bill_is_takeaway()
    {
        var cart = CartWithTea(3);
        cart.ApplyServiceMode(SalesChannel.DineIn, Table);
        cart.AssignOrderCode("ORD-6");
        var split = BillOperations.Split(OpenBill.Capture("bill-6", cart, 1), new Dictionary<int, int> { [0] = 1 }, "ORD-6B");
        Assert.Equal(Table.TableId, split.Source.RestoreCart().DiningTable?.TableId);
        Assert.Equal(SalesChannel.Takeaway, split.Target.RestoreCart().SalesChannel);
    }

    // ── Kitchen ticket / cup label / receipt ─────────────────────────────────

    private static readonly KitchenStation Station = KitchenStation.Create("Bar", isDefault: true);

    [Fact]
    public void Kitchen_ticket_captures_the_mode_at_creation_for_a_cart_that_was_never_saved()
    {
        var cart = CartWithTea();
        cart.ApplyServiceMode(SalesChannel.DineIn);
        var ticket = Assert.Single(KitchenTicket.FromCart(cart, [Station], "ORD-7", "cashier"));
        Assert.Equal("dinein", ticket.ServiceMode);
        Assert.Equal(ServiceModes.DineInLabel, ticket.ServiceLabel);

        var seated = CartWithTea();
        seated.ApplyServiceMode(SalesChannel.DineIn, Table);
        Assert.Equal("Bàn 1", Assert.Single(KitchenTicket.FromCart(seated, [Station], "ORD-8", "cashier")).ServiceLabel);

        var takeaway = Assert.Single(KitchenTicket.FromCart(CartWithTea(), [Station], "ORD-9", "cashier"));
        Assert.Equal("takeaway", takeaway.ServiceMode);
        Assert.Equal(ServiceModes.TakeawayLabel, takeaway.ServiceLabel);
    }

    [Fact]
    public void A_legacy_kitchen_ticket_without_a_mode_reads_exactly_as_before()
    {
        var legacy = new KitchenTicket("t", "ORD", null, "s", "Bar", KitchenTicketKind.New, [], DateTimeOffset.Now, "a");
        Assert.Null(legacy.ServiceMode);
        Assert.Equal("Mang đi", legacy.ServiceLabel);
        Assert.Equal("Bàn 3", (legacy with { TableName = "Bàn 3" }).ServiceLabel);
    }

    [Fact]
    public async Task Kitchen_ticket_mode_persists_and_legacy_rows_read_as_null()
    {
        var path = Path.Combine(Path.GetTempPath(), $"kitchen-mode-{Guid.NewGuid():N}.db");
        var store = new SqliteKitchenTicketStore(path);
        var cart = CartWithTea();
        cart.ApplyServiceMode(SalesChannel.DineIn);
        var ticket = Assert.Single(KitchenTicket.FromCart(cart, [Station], "ORD-10", "cashier"));
        await store.SaveTicketAsync(ticket);
        var legacy = ticket with { Id = "legacy", OrderCode = "ORD-11", ServiceMode = null };
        await store.SaveTicketAsync(legacy);

        var reloaded = new SqliteKitchenTicketStore(path);
        Assert.Equal("dinein", (await reloaded.TicketsByOrderAsync("ORD-10")).Single().ServiceMode);
        var old = (await reloaded.TicketsByOrderAsync("ORD-11")).Single();
        Assert.Null(old.ServiceMode);
        Assert.Equal("Mang đi", old.ServiceLabel);
    }

    [Fact]
    public void Cup_label_prints_the_derived_mode_without_a_table_number()
    {
        var cart = CartWithTea(1);
        cart.ApplyServiceMode(SalesChannel.DineIn);
        var label = Assert.Single(CupLabel.FromCart(cart, "ORD-12", DateTimeOffset.Now));
        Assert.Equal("Tại chỗ", label.DiningTable);
        Assert.Contains("Bàn: Tại chỗ", CupLabelRenderer.Render(label, new LabelPrinterSettings { Enabled = true }));

        var delivery = CartWithTea(1);
        delivery.SetSalesChannel(SalesChannel.Delivery);
        Assert.Equal("Giao hàng", Assert.Single(CupLabel.FromCart(delivery, "ORD-13", DateTimeOffset.Now)).DiningTable);
        Assert.Equal("Mang đi", Assert.Single(CupLabel.FromCart(CartWithTea(1), "ORD-14", DateTimeOffset.Now)).DiningTable);
    }

    [Fact]
    public void Receipt_prints_the_service_mode_for_dine_in_and_delivery_but_keeps_the_takeaway_layout()
    {
        string Render(Cart cart)
        {
            cart.AssignOrderCode("ORD-15");
            var order = Order.From(cart, "ORD-15", DateTimeOffset.Now, PaymentMethod.Cash, 1_000_000m);
            return Receipt.Render(order, "Quán");
        }

        var dineIn = CartWithTea();
        dineIn.ApplyServiceMode(SalesChannel.DineIn);
        Assert.Contains("Phục vụ: Tại chỗ", Render(dineIn));

        var delivery = CartWithTea();
        delivery.SetSalesChannel(SalesChannel.Delivery);
        Assert.Contains("Phục vụ: Giao hàng", Render(delivery));

        Assert.DoesNotContain("Phục vụ:", Render(CartWithTea()));
    }

    // ── Domain safety ────────────────────────────────────────────────────────

    [Fact]
    public async Task Unassigned_dine_in_bill_saved_locally_writes_no_table_state()
    {
        var path = Path.Combine(Path.GetTempPath(), $"dinein-{Guid.NewGuid():N}.db");
        var tables = new SqliteDiningTableStore(path);
        await tables.SaveAreaAsync(new("area", "Trệt"));
        await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        var before = (await tables.TablesAsync()).Single();
        var bills = new SqliteOpenBillStore(path);
        var cart = CartWithTea();
        cart.ApplyServiceMode(SalesChannel.DineIn);
        cart.AssignOrderCode("ORD-16");

        var saved = await bills.SaveAsync(OpenBill.Capture("bill-16", cart, 0), "actor", "shift");

        var after = (await tables.TablesAsync()).Single();
        Assert.Equal(before.Status, after.Status);
        Assert.Equal(before.CurrentOrderCode, after.CurrentOrderCode);
        Assert.Equal(before.UpdatedAt, after.UpdatedAt); // no revision bump
        var restored = saved.RestoreCart();
        Assert.Equal(SalesChannel.DineIn, restored.SalesChannel);
        Assert.Null(restored.DiningTable);
        Assert.Empty(await tables.AuditEventsAsync());
    }
}
