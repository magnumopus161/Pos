using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.E2E.Tests;

/// <summary>
/// A bill whose ROUTING/IDENTITY metadata is not the default - an order source, sales channel or branch that a
/// waiter / self-order / online flow (or any branch-configured shop) produces - must be openable and payable from
/// another register. The Server used to refuse to hydrate such a bill at all, so a LAN Client could not even show it,
/// which is the gate this scenario locks down. The allowed cases exercise Server-authoritative projection and settlement:
/// applied prices/service charges are re-evaluated against the current Server rules; customer and routing metadata carry
/// no client pricing authority. Combos, price/inventory overrides and kitchen-sent lines remain refused.
/// </summary>
public sealed partial class WebViewLanTwoDeviceTests
{
    [Test]
    [Category("LanBillOps")]
    public async Task Windows_client_opens_and_pays_a_bill_whose_routing_metadata_is_not_the_default()
    {
        await using var f = await PairFixture.CreateAsync();
        var cart = new Cart();
        cart.AssignOrderCode("LAN-ROUTED-E2E");
        cart.SetVatRate(0.08m);
        cart.AddConfigured(new Product(CoffeeId, CoffeeName, 30_000m, "Lan drinks", categoryId: "lan-cat"), [], "", 1);
        cart.SetSource(OrderSource.Qr);
        cart.ConfigurePricing([], [], "BRANCH-E2E");
        await new SqliteOpenBillStore(f.Database).SaveAsync(OpenBill.Capture("routed-bill", cart), "seed", "seed-shift");
        Assert.That(await f.Api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);

        var client = await f.StartClientAsync();
        try
        {
            // 1. The Server hydrates the bill and carries the metadata EXACTLY: the projection must reproduce the
            // Server's own payment snapshot key, otherwise no later settlement could describe the same money.
            var hydrated = await f.Api.SalesBillSnapshotAsync("routed-bill");
            Assert.That(hydrated, Is.Not.Null, "the Server must hydrate a bill whose routing metadata is not the default");
            Assert.That(hydrated!.Source, Is.EqualTo(OrderSource.Qr));
            Assert.That(hydrated.BranchId, Is.EqualTo("BRANCH-E2E"));
            Assert.That(hydrated.SalesChannel, Is.EqualTo(cart.SalesChannel));
            Assert.That(hydrated.RestoreBill().RestoreCart().PaymentSnapshotKey(), Is.EqualTo(cart.PaymentSnapshotKey()),
                "the projection must reproduce the Server's own snapshot key");

            // 2. The shared page opens that bill's checkout and pays it in cash, exactly as a cashier would.
            await PairFixture.ReopenSalesPageAsync(client);
            await OpenBillCheckoutFromBillsAsync(client, "LAN-ROUTED-E2E");
            var cash = client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiền mặt", Exact = true });
            if (await cash.CountAsync() > 0) await cash.ClickAsync();
            await client.Page.Locator("[data-checkout-stage='ready'] button.rounded-full").First.ClickAsync();
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true })
                .ClickAsync(new() { Timeout = 30_000 });
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert).First)
                .ToContainTextAsync("Đã thanh toán đơn", new() { Timeout = 30_000 });

            var orders = await new SqliteOrderStore(f.Database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
            Assert.That(orders, Has.Count.EqualTo(1), "paying the routed bill must commit exactly one order");
            Assert.That(orders[0].Payments.Sum(payment => payment.Amount), Is.EqualTo(orders[0].Total));
            Assert.That(f.Count("cash_movements", "Type=?", (int)CashMovementType.CashSale), Is.EqualTo(1));
        }
        catch
        {
            await client.CaptureAsync("lan-routed-bill-failure");
            throw;
        }
    }

    /// <summary>
    /// A bill the SERVER priced with its own price book and service charge is payable from another register, but only
    /// when the Server's current rules reproduce the exact stored money. The Client owns no pricing rules: it carries
    /// the Server's applied snapshots exactly and never computes them itself.
    /// </summary>
    [Test]
    [Category("LanBillOps")]
    public async Task Windows_client_pays_a_bill_repriced_exactly_by_the_server()
    {
        await using var f = await PairFixture.CreateAsync();
        var now = DateTimeOffset.Now;
        var pricing = new SqlitePricingStore(f.Database);
        var pricingAdmin = new UserAccount("pricing-seed", "pricing-seed", "PRICING-SEED", "Pricing seed",
            UserRole.Administrator, "hash", new HashSet<PosPermission> { PosPermission.PricingManage }, true, now, now);
        var book = new PriceBook("e2e-book", "E2EBOOK", "Giá theo quy tắc", [SalesChannel.Takeaway],
            [new ProductPrice(CoffeeId, 22_000m)], now.AddDays(-1), now.AddDays(1), TimeZoneInfo.Local.Id,
            Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59), 10, Status: PricingRuleStatus.Draft);
        await pricing.SavePriceBookAsync(book, pricingAdmin, "Create E2E price book");
        await pricing.SavePriceBookAsync(book with { Status = PricingRuleStatus.Published }, pricingAdmin, "Publish E2E price book");
        var charge = new ServiceChargeRule("e2e-charge", "E2ECHARGE", "Phụ thu E2E", [SalesChannel.Takeaway],
            ServiceChargeKind.FixedAmount, 1_000m, ServiceChargeVatTreatment.Taxable,
            now.AddDays(-1), now.AddDays(1), TimeZoneInfo.Local.Id, Enum.GetValues<DayOfWeek>(),
            new(0, 0), new(23, 59), Status: PricingRuleStatus.Draft);
        await pricing.SaveServiceChargeAsync(charge, pricingAdmin, "Create E2E service charge");
        await pricing.SaveServiceChargeAsync(charge with { Status = PricingRuleStatus.Published }, pricingAdmin, "Publish E2E service charge");
        var currentBooks = await pricing.PriceBooksAsync();
        var currentCharges = await pricing.ServiceChargesAsync();
        var cart = new Cart();
        cart.AssignOrderCode("LAN-PRICED-E2E");
        cart.AddConfigured(new Product(CoffeeId, CoffeeName, 30_000m, "Lan drinks", categoryId: "lan-cat"), [], "", 1);
        cart.ConfigurePricing(currentBooks, currentCharges, "*");
        Assert.That(cart.AppliedPrices, Is.Not.Empty, "the seeded bill must actually carry a Server-priced rule");
        Assert.That(cart.AppliedServiceCharges, Is.Not.Empty);
        await new SqliteOpenBillStore(f.Database).SaveAsync(OpenBill.Capture("priced-bill", cart), "seed", "seed-shift");
        Assert.That(await f.Api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);

        var client = await f.StartClientAsync();
        try
        {
            var hydrated = await f.Api.SalesBillSnapshotAsync("priced-bill");
            Assert.That(hydrated, Is.Not.Null, "the Server must hydrate a bill it priced with its own rules");
            Assert.That(hydrated!.AppliedServiceCharges, Is.Not.Empty);
            var restored = hydrated.RestoreBill().RestoreCart();
            Assert.That(restored.PaymentSnapshotKey(), Is.EqualTo(cart.PaymentSnapshotKey()),
                "the projection must reproduce the Server's own snapshot key for a rule-priced bill");
            Assert.That(restored.Total, Is.EqualTo(cart.Total));
            Assert.That(restored.ServiceChargeTotal, Is.EqualTo(cart.ServiceChargeTotal));

            await PairFixture.ReopenSalesPageAsync(client);
            await OpenBillCheckoutFromBillsAsync(client, "LAN-PRICED-E2E");
            var cash = client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiền mặt", Exact = true });
            if (await cash.CountAsync() > 0) await cash.ClickAsync();
            await client.Page.Locator("[data-checkout-stage='ready'] button.rounded-full").First.ClickAsync();
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true })
                .ClickAsync(new() { Timeout = 30_000 });
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert).First)
                .ToContainTextAsync("Đã thanh toán đơn", new() { Timeout = 30_000 });
            var orders = await new SqliteOrderStore(f.Database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
            Assert.That(orders, Has.Count.EqualTo(1), "a repriced bill must commit exactly one order");
            Assert.That(orders[0].Total, Is.EqualTo(cart.Total), "the Server's current rules must reproduce the stored total");
            Assert.That(orders[0].ServiceChargeTotal, Is.EqualTo(cart.ServiceChargeTotal));
            Assert.That(orders[0].Payments.Sum(payment => payment.Amount), Is.EqualTo(orders[0].Total));
        }
        catch
        {
            await client.CaptureAsync("lan-priced-bill-failure");
            throw;
        }
    }

    [Test]
    [Category("LanCheckoutPreparation")]
    public async Task Windows_server_refuses_coupon_adjustments_before_preparing_checkout()
    {
        await using var f = await PairFixture.CreateAsync();
        var now = DateTimeOffset.Now;
        var cart = new Cart();
        cart.AssignOrderCode("LAN-COUPON-REFUSED-E2E");
        cart.AddConfigured(new Product(CoffeeId, CoffeeName, 30_000m, "Lan drinks", categoryId: "lan-cat"), [], "", 1);
        var cashier = new UserAccount(f.Actor.UserId, "admin-e2e", "ADMIN-E2E", "Quản trị E2E",
            UserRole.Administrator, "E2E-hash", PermissionClaimCatalog.EveryPermission, true, now, now);
        cart.ApplyAdjustment(DiscountCalculator.ManualFixed(cart, 1_000m, "coupon adjustment E2E", cashier) with
            { Source = PriceAdjustmentSource.Coupon });
        var saved = await new SqliteOpenBillStore(f.Database).SaveAsync(OpenBill.Capture("coupon-bill", cart),
            f.Actor.UserId, f.Actor.WorkSessionId);
        Assert.That(await f.Api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);
        var before = CouponPreparationState(f.Database, saved.Id);

        var result = await f.Api.PrepareCheckoutAsync(new(Guid.NewGuid(), saved.Id, saved.Revision));

        Assert.That(result.Outcome, Is.EqualTo(LanCheckoutPreparationOutcome.Invalid));
        Assert.That(CouponPreparationState(f.Database, saved.Id), Is.EqualTo(before),
            "Unsupported adjustment must not open a payment session or create an order.");
    }

    [Test]
    [Category("LanBillOps")]
    public async Task Windows_client_pays_a_server_approved_manual_discount_bill()
    {
        await using var f = await PairFixture.CreateAsync();
        var now = DateTimeOffset.Now;
        var cart = new Cart();
        cart.AssignOrderCode("LAN-MANUAL-DISCOUNT-E2E");
        cart.AddConfigured(new Product(CoffeeId, CoffeeName, 30_000m, "Lan drinks", categoryId: "lan-cat"), [], "", 1);
        var cashier = new UserAccount(f.Actor.UserId, "admin-e2e", "ADMIN-E2E", "Quản trị E2E",
            UserRole.Administrator, "E2E-hash", PermissionClaimCatalog.EveryPermission, true, now, now);
        cart.ApplyAdjustment(DiscountCalculator.ManualPercentage(cart, 10m, "manual discount E2E", cashier));
        await new SqliteOpenBillStore(f.Database).SaveAsync(OpenBill.Capture("manual-discount-bill", cart), f.Actor.UserId, f.Actor.WorkSessionId);
        Assert.That(await f.Api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);

        var client = await f.StartClientAsync();
        try
        {
            var hydrated = await f.Api.SalesBillSnapshotAsync("manual-discount-bill");
            Assert.That(hydrated, Is.Not.Null);
            Assert.That(hydrated!.Adjustments, Has.Count.EqualTo(1));
            Assert.That(hydrated.RestoreBill().RestoreCart().PaymentSnapshotKey(), Is.EqualTo(cart.PaymentSnapshotKey()));

            await PairFixture.ReopenSalesPageAsync(client);
            await OpenBillCheckoutFromBillsAsync(client, "LAN-MANUAL-DISCOUNT-E2E");
            var cash = client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiền mặt", Exact = true });
            if (await cash.CountAsync() > 0) await cash.ClickAsync();
            await client.Page.Locator("[data-checkout-stage='ready'] button.rounded-full").First.ClickAsync();
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true })
                .ClickAsync(new() { Timeout = 30_000 });
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert).First)
                .ToContainTextAsync("Đã thanh toán đơn", new() { Timeout = 30_000 });

            var orders = await new SqliteOrderStore(f.Database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
            Assert.That(orders, Has.Count.EqualTo(1));
            var order = orders.Single();
            Assert.That(order.Total, Is.EqualTo(cart.Total));
            Assert.That(order.DiscountTotal, Is.EqualTo(cart.DiscountTotal));
            Assert.That(order.Adjustments.Single().Reason, Is.EqualTo("manual discount E2E"));
        }
        catch
        {
            await client.CaptureAsync("lan-manual-discount-bill-failure");
            throw;
        }
    }

    /// <summary>
    /// A bill attached to a CUSTOMER, with no rule pricing, must be payable from another register. The settlement policy
    /// has no customer gate - a customer record is display/identity only and the Server keeps the real one - so the only
    /// thing that used to block this was the projection refusing to hydrate it. The customer travels as the masked
    /// snapshot and the committed order must carry the Server's own total.
    /// </summary>
    [Test]
    [Category("LanBillOps")]
    public async Task Windows_client_pays_a_customer_bill_created_on_another_register()
    {
        await using var f = await PairFixture.CreateAsync();
        var cart = new Cart();
        cart.AssignOrderCode("LAN-CUSTOMER-E2E");
        cart.AddConfigured(new Product(CoffeeId, CoffeeName, 30_000m, "Lan drinks", categoryId: "lan-cat"), [], "", 1);
        cart.AttachCustomer(new CustomerSnapshot("e2e-customer", "Khách E2E", "0900***123", "Bạc"));
        await new SqliteOpenBillStore(f.Database).SaveAsync(OpenBill.Capture("customer-bill", cart), "seed", "seed-shift");
        Assert.That(await f.Api.LoginAsync("admin-e2e", "E2e-secure-123!"), Is.True);

        var client = await f.StartClientAsync();
        try
        {
            var hydrated = await f.Api.SalesBillSnapshotAsync("customer-bill");
            Assert.That(hydrated, Is.Not.Null, "the Server must hydrate a customer bill for a LAN Client");
            Assert.That(hydrated!.Customer, Is.EqualTo(cart.CustomerSnapshot));
            Assert.That(hydrated.RestoreBill().RestoreCart().PaymentSnapshotKey(), Is.EqualTo(cart.PaymentSnapshotKey()));

            await PairFixture.ReopenSalesPageAsync(client);
            await OpenBillCheckoutFromBillsAsync(client, "LAN-CUSTOMER-E2E");
            var cash = client.Page.GetByRole(AriaRole.Button, new() { Name = "Tiền mặt", Exact = true });
            if (await cash.CountAsync() > 0) await cash.ClickAsync();
            await client.Page.Locator("[data-checkout-stage='ready'] button.rounded-full").First.ClickAsync();
            await client.Page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận thanh toán", Exact = true })
                .ClickAsync(new() { Timeout = 30_000 });
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert).First)
                .ToContainTextAsync("Đã thanh toán đơn", new() { Timeout = 30_000 });

            var orders = await new SqliteOrderStore(f.Database).ByDateAsync(DateOnly.FromDateTime(DateTime.Today));
            Assert.That(orders, Has.Count.EqualTo(1), "paying the customer bill must commit exactly one order");
            Assert.That(orders[0].Total, Is.EqualTo(cart.Total));
            Assert.That(orders[0].Payments.Sum(payment => payment.Amount), Is.EqualTo(orders[0].Total));
            Assert.That(f.Count("cash_movements", "Type=?", (int)CashMovementType.CashSale), Is.EqualTo(1));
        }
        catch
        {
            await client.CaptureAsync("lan-customer-bill-failure");
            throw;
        }
    }

    private static string CouponPreparationState(string database, string billId)
    {
        using var db = new SQLiteConnection(database, SQLiteOpenFlags.ReadOnly);
        var bill = db.ExecuteScalar<string>("SELECT State || ':' || Revision FROM open_bills WHERE Id=?", billId);
        var sessions = db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='payment_sessions'") == 0
            ? 0 : db.ExecuteScalar<int>("SELECT COUNT(*) FROM payment_sessions");
        var orders = db.ExecuteScalar<int>("SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='orders'") == 0
            ? 0 : db.ExecuteScalar<int>("SELECT COUNT(*) FROM orders");
        return $"{bill};sessions:{sessions};orders:{orders}";
    }
}
