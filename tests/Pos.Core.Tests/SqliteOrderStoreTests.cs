using System.Text;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class SqliteOrderStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pos-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _databasePath;
    private readonly SqliteOrderStore _store;

    public SqliteOrderStoreTests()
    {
        Directory.CreateDirectory(_dir);
        _databasePath = Path.Combine(_dir, "test.db3");
        _store = new SqliteOrderStore(_databasePath);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static UserAccount Cashier(params PosPermission[] extraPermissions)
    {
        var permissions = AccessPolicy.CashierDefaults.Concat(extraPermissions).ToHashSet();
        return new UserAccount("cashier", "cashier", "CASHIER", "Thu ngân", UserRole.Cashier, "hash",
            permissions, true, DateTimeOffset.Now, DateTimeOffset.Now);
    }

    private static Order Make(string code, DateTimeOffset at, decimal price = 35_000m, int qty = 3)
    {
        var cart = new Cart();
        for (var i = 0; i < qty; i++) cart.Add(new Product("Cà Phê Sữa Đá", price, "Cà phê"));
        return Order.From(cart, code, at, PaymentMethod.Cash, 500_000m, "0901234567", "ít đá");
    }

    [Fact]
    public async Task Customer_history_and_summary_include_more_than_one_hundred_orders()
    {
        var customer = new CustomerSnapshot("customer-1", "Khách thân thiết", "***4567", "Gold");
        var at = new DateTimeOffset(2026, 8, 29, 8, 0, 0, TimeSpan.FromHours(7));
        for (var i = 0; i < 105; i++)
        {
            var cart = new Cart();
            cart.Add(new Product("coffee", "Cà phê", 10_000m, "Cafe"));
            cart.AttachCustomer(customer);
            await _store.SaveAsync(Order.From(cart, $"ORD-CUSTOMER-{i:D3}", at.AddMinutes(i), PaymentMethod.Cash, 10_000m));
        }

        Assert.Equal(105, (await _store.ByCustomerAsync(customer.Id, 1000)).Count);
        var summary = await _store.CustomerSummaryAsync(customer.Id);
        Assert.Equal(105, summary.OrderCount);
        Assert.Equal(1_134_000m, summary.TotalSpend);
        Assert.Equal(at.AddMinutes(104), summary.LastPurchasedAt);
    }

    [Fact]
    public async Task Saved_order_comes_back_byte_for_byte()
    {
        var at = new DateTimeOffset(2026, 8, 29, 14, 30, 0, TimeSpan.FromHours(7));
        var original = Make("ORD-260829-001", at);

        await _store.SaveAsync(original);
        var back = (await _store.ByDateAsync(DateOnly.FromDateTime(at.Date))).Single();

        Assert.Equal(original.Code, back.Code);
        Assert.Equal(original.PlacedAt, back.PlacedAt);
        Assert.Equal(original.Method, back.Method);
        Assert.Equal(original.Status, back.Status);
        Assert.Equal(original.Customer, back.Customer);
        Assert.Equal(original.Note, back.Note);
        Assert.Equal(original.Items.Count, back.Items.Count);
        Assert.Equal(original.Items[0].Name, back.Items[0].Name);
        Assert.Equal(original.Items[0].Quantity, back.Items[0].Quantity);
    }

    [Fact]
    public async Task Configured_item_snapshots_survive_round_trip()
    {
        var at = new DateTimeOffset(2026, 8, 29, 14, 30, 0, TimeSpan.FromHours(7));
        var cart = new Cart();
        cart.AddConfigured(new Product("tea", "Trà sữa", 50_000m, "Trà sữa"), [
            new CartSelectedOption("size", "Size", "l", "L", 10_000m),
            new CartSelectedOption("sugar", "Đường", "50", "50%", 0m),
        ], "ít đá");
        var original = Order.From(cart, "ORD-SNAPSHOT", at, PaymentMethod.Cash, 100_000m);

        await _store.SaveAsync(original);
        var back = (await _store.ByDateAsync(DateOnly.FromDateTime(at.Date))).Single();

        var item = Assert.Single(back.Items);
        Assert.Equal("tea", item.ProductId);
        Assert.Equal(50_000m, item.BasePrice);
        Assert.Equal(60_000m, item.UnitPrice);
        Assert.Equal("ít đá", item.Note);
        Assert.Equal(["L", "50%"], item.Options.Select(option => option.ValueLabel).ToList());
    }

    [Fact]
    public async Task Customer_purchase_history_returns_only_paid_snapshot_matches_and_reconciles_summary()
    {
        static Order Purchase(string code, string customerId, decimal price, DateTimeOffset at)
        {
            var cart = new Cart();
            cart.Add(new Product("tea", "Trà", price, "Trà"));
            cart.AttachCustomer(new CustomerSnapshot(customerId, "Khách " + customerId, "***678", "Thành viên"));
            return Order.From(cart, code, at, PaymentMethod.Cash, price);
        }

        var now = new DateTimeOffset(2026, 9, 6, 12, 0, 0, TimeSpan.FromHours(7));
        await _store.SaveAsync(Purchase("ORD-C1-1", "c1", 20_000m, now.AddDays(-1)));
        await _store.SaveAsync(Purchase("ORD-C1-2", "c1", 30_000m, now));
        await _store.SaveAsync(Purchase("ORD-C2", "c2", 99_000m, now));
        await _store.SaveAsync(Purchase("ORD-CANCEL", "c1", 70_000m, now) with { Status = OrderStatus.Cancelled });

        // Simulate the pre-US-6 orders schema: the snapshot exists but the indexed CustomerId column does not.
        var legacy = new SQLite.SQLiteAsyncConnection(_databasePath,
            SQLite.SQLiteOpenFlags.ReadWrite | SQLite.SQLiteOpenFlags.Create | SQLite.SQLiteOpenFlags.SharedCache);
        await legacy.ExecuteAsync("DROP INDEX IF EXISTS IX_orders_CustomerId");
        await legacy.ExecuteAsync("DROP INDEX IF EXISTS orders_CustomerId");
        await legacy.ExecuteAsync("ALTER TABLE orders DROP COLUMN CustomerId");

        var history = await new CustomerPurchaseHistoryService(new SqliteOrderStore(_databasePath)).LoadAsync("c1");

        Assert.Equal(["ORD-C1-2", "ORD-C1-1"], history.Orders.Select(order => order.Code));
        Assert.Equal(2, history.Summary.OrderCount);
        Assert.Equal(54_000m, history.Summary.TotalSpend);
        Assert.Equal(now, history.Summary.LastPurchasedAt);
    }

    [Fact]
    public async Task Money_survives_the_round_trip_without_losing_a_dong()
    {
        // sqlite-net has no real decimal type - if it degrades to double, these
        // numbers are where the drift shows up first.
        var at = DateTimeOffset.Now;
        var original = Make("ORD-MONEY-1", at, price: 33_333m, qty: 7);

        await _store.SaveAsync(original);
        var back = (await _store.ByDateAsync(DateOnly.FromDateTime(at.Date))).Single();

        Assert.Equal(original.Subtotal, back.Subtotal);
        Assert.Equal(original.Tax, back.Tax);
        Assert.Equal(original.Total, back.Total);
        Assert.Equal(original.Tendered, back.Tendered);
        Assert.Equal(original.Change, back.Change);
        Assert.Equal(original.Items[0].UnitPrice, back.Items[0].UnitPrice);

        // And the total read back still matches the original arithmetic, not just itself.
        Assert.Equal(233_331m, back.Subtotal);
        Assert.Equal(Vat.On(233_331m), back.Tax);
    }

    [Fact]
    public async Task Order_codes_run_in_sequence_within_a_day()
    {
        var first = await _store.NextCodeAsync();
        await _store.SaveAsync(Make(first, DateTimeOffset.Now));

        var second = await _store.NextCodeAsync();
        await _store.SaveAsync(Make(second, DateTimeOffset.Now));

        Assert.EndsWith("-001", first);
        Assert.EndsWith("-002", second);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public async Task Payment_session_survives_restart_state_and_rejects_stale_updates()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        var draft = PaymentSession.Create("PAY-RECOVERY", 145_000m, "cashier", "Thu ngân", "shift", at);
        await _store.SavePaymentSessionAsync(draft);

        var recovered = await _store.FindPaymentSessionAsync("PAY-RECOVERY");
        Assert.NotNull(recovered);
        Assert.Equal(PaymentSessionStatus.AwaitingPayment, recovered.Status);
        Assert.Equal(145_000m, recovered.Remaining);

        var first = draft.AddSucceededCash(145_000m, 200_000m, at.AddMinutes(1));
        var staleAlternative = draft.AddSucceededCash(145_000m, 150_000m, at.AddMinutes(1));
        await _store.SavePaymentSessionAsync(first);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.SavePaymentSessionAsync(staleAlternative));
    }

    [Fact]
    public async Task Payment_attempt_idempotency_key_is_unique()
    {
        var at = DateTimeOffset.Parse("2026-09-05T10:00:00+07:00");
        static PaymentSession Session(string code, string id, string lineId, DateTimeOffset at) => new(
            id, code, 100_000m, PaymentSessionStatus.PartiallyPaid,
            [new PaymentLine(lineId, PaymentMethod.QrTransfer, 50_000m, 0m, 0m, PaymentLineStatus.Pending,
                PaymentConfirmationSource.Provider, at, "cashier", Attempts:
                [new PaymentAttempt($"attempt-{id}", lineId, "same-key", PaymentAttemptStatus.Pending)])],
            at, at, "cashier", "Thu ngân", "shift");

        await _store.SavePaymentSessionAsync(Session("PAY-A", "session-a", "line-a", at));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _store.SavePaymentSessionAsync(Session("PAY-B", "session-b", "line-b", at)));
    }

    [Fact]
    public async Task Save_paid_consumes_reserved_coupon_and_blocks_reuse_atomically()
    {
        var at = DateTimeOffset.Now;
        var couponStore = new SqliteCouponStore(_databasePath);
        var coupon = new Coupon("cp-save", "SAVE10", "Giảm test", PriceAdjustmentKind.FixedAmount, 10_000m,
            at.AddHours(-1), at.AddHours(1), UsageLimit: 1);
        await couponStore.SaveAsync(coupon);
        var cashier = Cashier();
        var cart = new Cart();
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        cart.ApplyAdjustment(DiscountCalculator.Coupon(cart, coupon, at));
        var session = PaymentSession.Create("ORD-COUPON", cart.Total, cashier.Id, cashier.DisplayName, "shift", at, cart.PaymentSnapshotKey())
            .AddSucceededCash(cart.Total, cart.Total, at);
        await couponStore.ReserveAsync(coupon, "ORD-COUPON", session.Id, null, cashier.Id, "shift", "reserve-save", at, TimeSpan.FromMinutes(15));
        var order = Order.FromPaymentSession(cart, "ORD-COUPON", at, session, cashier: cashier);

        await _store.SavePaidAsync(order, session);

        await Assert.ThrowsAsync<InvalidOperationException>(() => couponStore.ReserveAsync(coupon, "ORD-OTHER", "pay-other", null,
            cashier.Id, "shift", "reserve-other", at.AddMinutes(1), TimeSpan.FromMinutes(15)));
        var audit = Assert.Single(await new SqliteDiscountAuditStore(_databasePath).ByOrderAsync("ORD-COUPON"));
        Assert.Equal("CouponConsume", audit.Action);
        Assert.Equal(PriceAdjustmentSource.Coupon, audit.Source);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Save_paid_commits_only_active_loyalty_reservations(bool released)
    {
        var at = DateTimeOffset.Now;
        var ledger = new SqliteLoyaltyLedger(_databasePath);
        var cashier = Cashier(PosPermission.LoyaltyRedeem);
        var customer = new CustomerSnapshot("customer-1", "An Nguyễn", "***789", "Bạc");
        await ledger.AddEntryAsync(new LoyaltyLedgerEntry("seed", customer.Id, "seed", LoyaltyLedgerEntryType.Adjust,
            200, 0m, "seed-points", cashier.Id, "shift", "Nạp điểm test", at.AddMinutes(-10)));
        var cart = new Cart();
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        cart.AttachCustomer(customer);
        var reservation = await ledger.ReserveRedemptionAsync(customer.Id, "ORD-LOYALTY", 10, new LoyaltyPolicy(), cashier,
            "shift", "reserve-points", at);
        cart.ApplyAdjustment(DiscountCalculator.LoyaltyRedemption(cart, 10, new LoyaltyPolicy(), customer.Id, cashier));
        var session = PaymentSession.Create("ORD-LOYALTY", cart.Total, cashier.Id, cashier.DisplayName, "shift", at, cart.PaymentSnapshotKey())
            .AddSucceededCash(cart.Total, cart.Total, at);
        var order = Order.FromPaymentSession(cart, "ORD-LOYALTY", at, session, cashier: cashier);

        if (released)
        {
            await ledger.ReleaseRedemptionAsync(reservation, "release", at);
            await Assert.ThrowsAsync<InvalidOperationException>(() => _store.SavePaidAsync(order, session));
            Assert.Empty(await _store.ByDateAsync(DateOnly.FromDateTime(at.Date)));
            Assert.Null(await _store.FindPaymentSessionAsync(order.Code));
            Assert.Equal(200, await ledger.AvailablePointsAsync(customer.Id));
            return;
        }

        await _store.SavePaidAsync(order, session);
        await Assert.ThrowsAsync<InvalidOperationException>(() => ledger.ReleaseRedemptionAsync(reservation, "late-release", at));

        var entries = await ledger.EntriesAsync(customer.Id);
        Assert.Contains(entries, entry => entry.Type == LoyaltyLedgerEntryType.Reserve && entry.Id == reservation.Id);
        Assert.Contains(entries, entry => entry.Type == LoyaltyLedgerEntryType.Redeem && entry.IdempotencyKey.StartsWith("loyalty-commit:ORD-LOYALTY:", StringComparison.Ordinal));
        Assert.Contains(entries, entry => entry.Type == LoyaltyLedgerEntryType.Earn && entry.IdempotencyKey == "loyalty-earn:ORD-LOYALTY:customer-1");
        Assert.Equal(1090, await ledger.AvailablePointsAsync(customer.Id));
    }

    [Fact]
    public async Task Save_paid_can_earn_loyalty_by_item_count()
    {
        var at = DateTimeOffset.Now;
        var cashier = Cashier();
        var customer = new CustomerSnapshot("customer-items", "Khách theo món", "***789", "Thành viên");
        await new SqliteSettingsStore(_databasePath).SetLoyaltyPolicyAsync(
            new LoyaltyPolicy(EarnBasis: LoyaltyEarnBasis.ItemCount, EarnPointsPerItem: 7));
        var cart = new Cart();
        var product = new Product("p-items", "Trà", 20_000m, "Đồ uống");
        cart.Add(product);
        cart.Add(product);
        cart.Add(product);
        cart.AttachCustomer(customer);
        var session = PaymentSession.Create("ORD-ITEM-POINTS", cart.Total, cashier.Id, cashier.DisplayName, "shift", at, cart.PaymentSnapshotKey())
            .AddSucceededCash(cart.Total, cart.Total, at);
        var order = Order.FromPaymentSession(cart, "ORD-ITEM-POINTS", at, session, cashier: cashier);

        await _store.SavePaidAsync(order, session);

        var entries = await new SqliteLoyaltyLedger(_databasePath).EntriesAsync(customer.Id);
        var earn = Assert.Single(entries, entry => entry.Type == LoyaltyLedgerEntryType.Earn);
        Assert.Equal(21, earn.Points);
        Assert.Equal(21, await new SqliteLoyaltyLedger(_databasePath).AvailablePointsAsync(customer.Id));
    }

    [Fact]
    public async Task Save_paid_rolls_back_order_and_payment_when_coupon_reservation_is_missing()
    {
        var at = DateTimeOffset.Now;
        var cashier = Cashier();
        var cart = new Cart();
        cart.Add(new Product("p1", "Cà phê", 100_000m, "Đồ uống"));
        var coupon = new Coupon("cp-missing", "MISS", "Thiếu reserve", PriceAdjustmentKind.FixedAmount, 10_000m,
            at.AddHours(-1), at.AddHours(1), UsageLimit: 1);
        cart.ApplyAdjustment(DiscountCalculator.Coupon(cart, coupon, at));
        var session = PaymentSession.Create("ORD-ROLLBACK", cart.Total, cashier.Id, cashier.DisplayName, "shift", at, cart.PaymentSnapshotKey())
            .AddSucceededCash(cart.Total, cart.Total, at);
        var order = Order.FromPaymentSession(cart, "ORD-ROLLBACK", at, session, cashier: cashier);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.SavePaidAsync(order, session));

        Assert.Empty(await _store.ByDateAsync(DateOnly.FromDateTime(at.Date)));
        Assert.Null(await _store.FindPaymentSessionAsync("ORD-ROLLBACK"));
    }

    [Fact]
    public async Task Save_paid_rolls_back_financial_and_inventory_effects_when_stock_is_insufficient()
    {
        var at = DateTimeOffset.Now;
        var settings = new SqliteSettingsStore(_databasePath);
        await settings.SetFeatureToggleSettingsAsync(new FeatureToggleSettings(InventoryEnabled: true, RecipeEnabled: true));
        var inventory = new SqliteInventoryStore(_databasePath);
        await inventory.SaveIngredientAsync(new Ingredient("milk", "Sữa", "ml", "Sữa", 0m));
        await inventory.AddMovementAsync(new InventoryMovement("", "milk", InventoryMovementType.Receive, 5m, 100m, "Nhập", "R", null, "admin", null, "receive", at));
        await inventory.SaveRecipeAsync(new RecipeItem("", RecipeTargetType.Product, "latte", "milk", 10m));
        var cashier = Cashier();
        var cart = new Cart();
        cart.Add(new Product("latte", "Latte", 50_000m, "Cafe"));
        var session = PaymentSession.Create("ORD-STOCK-ROLLBACK", cart.Total, cashier.Id, cashier.DisplayName, "shift", at, cart.PaymentSnapshotKey())
            .AddSucceededCash(cart.Total, cart.Total, at);
        var order = Order.FromPaymentSession(cart, session.OrderCode, at, session, cashier: cashier);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _store.SavePaidAsync(order, session));

        Assert.Empty(await _store.ByDateAsync(DateOnly.FromDateTime(at.Date)));
        Assert.Null(await _store.FindPaymentSessionAsync(order.Code));
        Assert.Equal(5m, Assert.Single(await inventory.StockAsync()).OnHand);
        Assert.DoesNotContain(await inventory.MovementsAsync(), movement => movement.Type == InventoryMovementType.Sale);
    }

    [Fact]
    public async Task Only_the_requested_day_comes_back_newest_first()
    {
        var today = DateTimeOffset.Now.Date;
        var morning = new DateTimeOffset(today.AddHours(8), DateTimeOffset.Now.Offset);
        var evening = new DateTimeOffset(today.AddHours(20), DateTimeOffset.Now.Offset);
        var yesterday = new DateTimeOffset(today.AddDays(-1).AddHours(12), DateTimeOffset.Now.Offset);

        await _store.SaveAsync(Make("A-morning", morning));
        await _store.SaveAsync(Make("B-evening", evening));
        await _store.SaveAsync(Make("C-yesterday", yesterday));

        var todays = await _store.ByDateAsync(DateOnly.FromDateTime(today));

        Assert.Equal(2, todays.Count);
        Assert.Equal("B-evening", todays[0].Code);   // mới nhất trước
        Assert.Equal("A-morning", todays[1].Code);
        Assert.Equal(1, await _store.CountByDateAsync(DateOnly.FromDateTime(today.AddDays(-1))));
    }
}

public sealed class FilePreviewReceiptPrinterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pos-print-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public async Task Printing_writes_a_readable_slip_and_the_raw_escpos_stream()
    {
        var cart = new Cart();
        cart.Add(new Product("Cà Phê Sữa Đá", 35_000m, "Cà phê"));
        cart.Add(new Product("Trà Đào Cam Sả", 45_000m, "Cà phê"));
        var order = Order.From(cart, "ORD-260829-007", DateTimeOffset.Now, PaymentMethod.Cash, 100_000m);

        var printer = new FilePreviewReceiptPrinter(_dir, "Beans & Bills");
        await printer.PrintAsync(order);

        var txt = Path.Combine(_dir, "ORD-260829-007.txt");
        var bin = Path.Combine(_dir, "ORD-260829-007.bin");

        Assert.True(File.Exists(txt));
        Assert.True(File.Exists(bin));

        var bytes = await File.ReadAllBytesAsync(bin);
        Assert.Equal(EscPos.Init, bytes.Take(2));
        // Printing the receipt and opening the drawer are two separate adapters; preview must not kick the drawer.
        Assert.Equal(EscPos.PartialCut, bytes.TakeLast(EscPos.PartialCut.Length));
        Assert.False(bytes.TakeLast(EscPos.OpenDrawer.Length).SequenceEqual(EscPos.OpenDrawer));

        // Orders printed on a real device used to come out as "Cà Phê S?a Đá". Reading back with
        // the file's own code page must show the letters, with no question mark left.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var slip = Encoding.GetEncoding(1258)
                           .GetString(await File.ReadAllBytesAsync(txt))
                           .Normalize(NormalizationForm.FormC);

        Assert.DoesNotContain('?', slip);
        Assert.Contains("Cà Phê Sữa Đá", slip);
        Assert.Contains("Trà Đào Cam Sả", slip);
    }
}
