using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class SelfOrderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pos-self-order-" + Guid.NewGuid().ToString("N"));
    private string Database => Path.Combine(_dir, "pos.db3");
    private static readonly DateTimeOffset Now = new(2026, 9, 8, 10, 0, 0, TimeSpan.Zero);

    public SelfOrderTests() => Directory.CreateDirectory(_dir);

    [Fact]
    public async Task Rotated_revoked_and_unknown_shop_tokens_fail_closed_but_do_not_auto_expire()
    {
        var context = await CreateAsync();
        var first = await context.Service.IssueAsync("table", TimeSpan.FromHours(1), SelfOrderRoutingMode.StaffApproval, "http://127.0.0.1:8787/");
        var second = await context.Service.IssueAsync("table", TimeSpan.FromHours(1), SelfOrderRoutingMode.StaffApproval, "http://127.0.0.1:8787/");

        Assert.NotEqual(first.Token, second.Token);
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.MenuAsync(first.Token, "Shop"));
        Assert.Equal("Chọn bàn", (await context.Service.MenuAsync(second.Token, "Shop")).TableName);
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.MenuAsync("forged", "Shop"));
        context.Clock.Advance(TimeSpan.FromDays(365));
        Assert.Equal("Chọn bàn", (await context.Service.MenuAsync(second.Token, "Shop")).TableName);
        await context.Service.RevokeAsync(second.Session.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.MenuAsync(second.Token, "Shop"));
    }

    [Fact]
    public async Task Public_submission_uses_current_pos_price_options_promotions_and_tax_and_is_idempotent()
    {
        var context = await CreateAsync(priceBooks: [Book(40_000m)], serviceCharges: [Charge(10m)]);
        var issue = await context.Service.IssueAsync("table", TimeSpan.FromHours(1), SelfOrderRoutingMode.StaffApproval, "http://127.0.0.1:8787/");
        var input = new SelfOrderSubmission("device-intent-1", [new("product", 2, ["large"], "ít đá")], "table");

        var first = await context.Service.SubmitAsync(issue.Token, input);
        var repeated = await context.Service.SubmitAsync(issue.Token, input);

        Assert.Equal(first.Id, repeated.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.SubmitAsync(issue.Token,
            new("device-intent-1", [new("product", 3, ["large"], "ít đá")], "table")));
        Assert.Equal(90_000m, first.Subtotal); // 2 × (server price 40k + selected option 5k)
        Assert.Equal(9_000m, first.ServiceChargeTotal);
        Assert.Equal(7_920m, first.Tax);
        Assert.Equal(106_920m, first.Total);
        Assert.Equal(SelfOrderRequestStatus.Pending, first.Status);
        Assert.DoesNotContain(issue.Token, first.CartJson, StringComparison.Ordinal);
        var accepted = await context.Service.AcceptAsync(first.Id, "staff", "shift");
        Assert.Equal(SelfOrderRequestStatus.Accepted, accepted.Status);
        var bill = Assert.Single(await context.OpenBills.ActiveAsync());
        Assert.Equal(OrderSource.Qr, bill.RestoreCart().Source);
    }

    [Fact]
    public async Task Expired_license_accepts_new_public_submission_and_preserves_idempotent_retry()
    {
        // Licence enforcement removed (owner decision 2026-10-26).
        var license = new SwitchableDistributionService();
        var context = await CreateAsync(distribution: license);
        var issue = await context.Service.IssueAsync("table", TimeSpan.FromHours(1), SelfOrderRoutingMode.StaffApproval, "http://127.0.0.1:8787/");
        var input = new SelfOrderSubmission("retry-before-expiry", [new("product", 1, ["large"])], "table");
        var acceptedBeforeExpiry = await context.Service.SubmitAsync(issue.Token, input);
        license.CanStartSale = false;

        Assert.Equal(acceptedBeforeExpiry.Id, (await context.Service.SubmitAsync(issue.Token, input)).Id);
        var afterExpiry = await context.Service.SubmitAsync(issue.Token,
            new("after-expiry-sale", [new("product", 1, ["large"])], "table"));
        Assert.Equal(SelfOrderRequestStatus.Pending, afterExpiry.Status);
        Assert.NotEqual(acceptedBeforeExpiry.Id, afterExpiry.Id);
        Assert.Equal(2, (await context.Store.RequestsAsync()).Count);
    }

    [Fact]
    public async Task Paid_mini_accepts_new_guest_request_like_every_other_tier()
    {
        // Licence enforcement removed (owner decision 2026-10-26): a tier without self-order no longer blocks.
        var licence = new SwitchableDistributionService
        {
            StatusOverride = new LicenseStatus(LicenseState.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), 30,
                "", LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB-TEST")
        };
        var context = await CreateAsync(distribution: licence);
        var issue = await context.Service.IssueAsync("table", TimeSpan.FromHours(1), SelfOrderRoutingMode.StaffApproval, "http://127.0.0.1:8787/");
        var mini = await context.Service.SubmitAsync(issue.Token,
            new("mini-allowed", [new("product", 1, ["large"])], "table"));
        Assert.Equal(SelfOrderRequestStatus.Pending, mini.Status);
        Assert.Single(await context.Store.RequestsAsync());
        // Token revocation still fails closed regardless of licence.
        await context.Service.RevokeAsync(issue.Session.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.SubmitAsync(issue.Token,
            new("after-revoke", [new("product", 1, ["large"])], "table")));
        Assert.Single(await context.Store.RequestsAsync());
    }

    [Fact]
    public async Task Invalid_or_unassigned_option_is_rejected()
    {
        var context = await CreateAsync();
        var issue = await context.Service.IssueAsync("table", TimeSpan.FromHours(1), SelfOrderRoutingMode.StaffApproval, "http://127.0.0.1:8787/");

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.SubmitAsync(issue.Token,
            new("bad-option", [new("product", 1, ["forged-option"])], "table")));
    }

    [Fact]
    public async Task Guest_menu_uses_same_assigned_available_options_and_required_rules_as_sales_screen()
    {
        var context = await CreateAsync();
        var groups = new SqliteOptionGroupStore(Database);
        await groups.SaveAsync(new MenuOptionGroup("ice", "Lượng đá", OptionSelectionMode.Single, 1, 1, 1,
            Values: [new MenuOptionValue("less-ice", "Ít đá", 0m, 0)]));
        await groups.SaveAsync(new MenuOptionGroup("topping", "Topping", OptionSelectionMode.Multiple, 1, 3, 2, true, false,
        [
            new MenuOptionValue("pearl", "Trân châu", 5_000m, 0),
            new MenuOptionValue("jelly", "Thạch", 4_000m, 1),
            new MenuOptionValue("cream", "Kem cheese", 7_000m, 2),
            new MenuOptionValue("hidden", "Ẩn", 9_000m, 3, IsAvailable: false)
        ]));
        var assignments = new SqliteProductOptionAssignmentStore(Database);
        await assignments.SaveForProductAsync("product",
        [
            new("product", "size", 0),
            new("product", "ice", 1),
            new("product", "topping", 2, IsRequired: true)
        ]);
        var issue = await context.Service.IssueAsync("table", TimeSpan.FromHours(1),
            SelfOrderRoutingMode.StaffApproval, "http://127.0.0.1:8787/");
        var menu = await context.Service.MenuAsync(issue.Token, "Shop");

        var item = menu.Items.Single(item => item.Id == "product");
        Assert.Equal(["size", "ice", "topping"], item.Options.Select(option => option.GroupId).ToArray());
        Assert.Equal(0, item.Options.Single(option => option.GroupId == "ice").Minimum);
        var topping = item.Options.Single(option => option.GroupId == "topping");
        Assert.Equal(1, topping.Minimum);
        Assert.Equal(3, topping.Maximum);
        Assert.Equal(["pearl", "jelly", "cream"], topping.Values.Select(value => value.Id).ToArray());

        var submitted = await context.Service.SubmitAsync(issue.Token,
            new("optional-group-may-be-empty", [new("product", 1, ["pearl"])], "table"));
        Assert.Equal(SelfOrderRequestStatus.Pending, submitted.Status);
    }

    [Fact]
    public async Task Configured_auto_routing_creates_table_bill_and_kitchen_ticket_once()
    {
        var context = await CreateAsync();
        await context.KitchenStore.SaveStationAsync(KitchenStation.Create("Bar", isDefault: true));
        var issue = await context.Service.IssueAsync("table", TimeSpan.FromHours(1), SelfOrderRoutingMode.AutoSendToKitchen, "http://127.0.0.1:8787/");
        var accepted = await context.Service.SubmitAsync(issue.Token, new("accept-once", [new("product", 1, ["large"])], "table"));
        var repeated = await context.Service.SubmitAsync(issue.Token, new("accept-once", [new("product", 1, ["large"])], "table"));

        Assert.Equal(SelfOrderRequestStatus.SentToKitchen, accepted.Status);
        Assert.Equal(accepted.Id, repeated.Id);
        Assert.Single(await context.OpenBills.ActiveAsync());
        Assert.Single(await context.KitchenStore.TicketsByOrderAsync(accepted.OrderCode));
        var table = Assert.Single(await context.Tables.TablesAsync());
        Assert.Equal(DiningTableStatus.Occupied, table.Status);
        Assert.Equal(accepted.OrderCode, table.CurrentOrderCode);
        Assert.Contains(await context.Store.AuditAsync(accepted.Id), item => item.Action == "SentToKitchen" && item.ActorId == "self-order");
    }

    private async Task<Context> CreateAsync(IReadOnlyList<PriceBook>? priceBooks = null, IReadOnlyList<ServiceChargeRule>? serviceCharges = null,
        IDistributionService? distribution = null)
    {
        var tables = new SqliteDiningTableStore(Database);
        await tables.SaveAreaAsync(new DiningArea("area", "Tầng 1"));
        await tables.SaveTableAsync(new DiningTable("table", "area", "Bàn 1"));
        var products = new SqliteProductStore(Database);
        await products.SaveAsync(new Product("product", "Trà", 50_000m, "Nước", categoryId: "category"));
        var groups = new SqliteOptionGroupStore(Database);
        await groups.SaveAsync(new MenuOptionGroup("size", "Kích cỡ", OptionSelectionMode.Single, 0, 1, 0,
            Values: [new MenuOptionValue("large", "Lớn", 5_000m, 0)]));
        var assignments = new SqliteProductOptionAssignmentStore(Database);
        await assignments.SaveForProductAsync("product", [new("product", "size", 0)]);
        var settings = new SqliteSettingsStore(Database);
        await settings.SetVatRateAsync(0.08m);
        var store = new SqliteSelfOrderStore(Database);
        var openBills = new SqliteOpenBillStore(Database);
        var kitchenStore = new SqliteKitchenTicketStore(Database);
        var clock = new AdjustableClock(Now);
        var service = new SelfOrderService(store, tables, products, groups, assignments, settings,
            new PricingStore(priceBooks ?? [], serviceCharges ?? []), openBills,
            new KitchenTicketDispatchService(kitchenStore), clock: clock, distribution: distribution);
        return new(service, store, tables, openBills, kitchenStore, clock);
    }

    private static PriceBook Book(decimal price) => new("book", "QR", "QR price", [SalesChannel.DineIn],
        [new ProductPrice("product", price)], Now.AddDays(-1), Now.AddDays(1), "UTC",
        Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59), Priority: 10, Status: PricingRuleStatus.Published);
    private static ServiceChargeRule Charge(decimal percent) => new("charge", "SERVICE", "Service", [SalesChannel.DineIn],
        ServiceChargeKind.Percentage, percent, ServiceChargeVatTreatment.Taxable,
        Now.AddDays(-1), Now.AddDays(1), "UTC", Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59),
        Priority: 1, Status: PricingRuleStatus.Published);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
    private sealed record Context(SelfOrderService Service, SqliteSelfOrderStore Store, SqliteDiningTableStore Tables,
        SqliteOpenBillStore OpenBills, SqliteKitchenTicketStore KitchenStore, AdjustableClock Clock);
    private sealed class AdjustableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }
    private sealed class PricingStore(IReadOnlyList<PriceBook> books, IReadOnlyList<ServiceChargeRule> charges) : IPricingStore
    {
        public Task<IReadOnlyList<PriceBook>> PriceBooksAsync(CancellationToken cancellationToken = default) => Task.FromResult(books);
        public Task<IReadOnlyList<ServiceChargeRule>> ServiceChargesAsync(CancellationToken cancellationToken = default) => Task.FromResult(charges);
        public Task SavePriceBookAsync(PriceBook rule, UserAccount actor, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task SaveServiceChargeAsync(ServiceChargeRule rule, UserAccount actor, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AppendAuditAsync(PricingAuditEvent auditEvent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<PricingAuditEvent>> AuditAsync(int limit = 100, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PricingAuditEvent>>([]);
    }
}
