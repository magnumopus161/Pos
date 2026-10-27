using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class OnlineOrderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pos-online-orders-" + Guid.NewGuid().ToString("N"));
    private string Database => Path.Combine(_dir, "pos.db3");
    private static readonly DateTimeOffset Now = new(2026, 9, 9, 10, 0, 0, TimeSpan.Zero);

    public OnlineOrderTests() => Directory.CreateDirectory(_dir);

    [Fact]
    public async Task Catalog_mapping_requires_online_order_management_permission()
    {
        var context = await CreateAsync();
        var cashier = new UserAccount("cashier", "cashier", "Cashier", "Thu ngân", UserRole.Cashier,
            "hash", new HashSet<PosPermission> { PosPermission.SalesAccess }, true, Now, Now);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => context.Service.SaveMappingAsync(
            new("", "delivery", CatalogMappingKind.Product, "tea", "product"), cashier));
    }

    [Fact]
    public async Task Import_is_idempotent_and_mapping_exceptions_are_reprocessed_safely()
    {
        var context = await CreateAsync();
        var submission = Submission("external-1", 54_000m);

        var attention = await context.Service.ImportAsync(submission);
        Assert.Equal(OnlineOrderStatus.NeedsAttention, attention.Status);
        Assert.Contains(attention.Issues, x => x.Code == "PRODUCT_MAPPING_MISSING");
        Assert.Equal(attention.Id, (await context.Service.ImportAsync(submission)).Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.ImportAsync(submission with
        {
            Lines = [new OnlineOrderLineInput("tea", 2)]
        }));

        await context.Service.SaveMappingAsync(new("", "delivery", CatalogMappingKind.Product, "tea", "product"), context.Manager);
        var ready = await context.Service.ReprocessAsync(attention.Id, context.Manager);

        Assert.Equal(OnlineOrderStatus.Received, ready.Status);
        Assert.Empty(ready.Issues);
        Assert.Equal(54_000m, ready.PosTotal);
    }

    [Fact]
    public async Task Provider_paid_delivery_moves_through_kitchen_and_persists_channel_separation()
    {
        var context = await CreateAsync();
        await context.Service.SaveMappingAsync(new("", "delivery", CatalogMappingKind.Product, "tea", "product"), context.Manager);
        var received = await context.Service.ImportAsync(Submission("external-2", 54_000m));
        var preparing = await context.Service.StartPreparingAsync(received.Id, context.Manager, context.Session.Id);
        var completed = await context.Service.CompleteAsync(preparing.Id, context.Manager, context.Session);

        Assert.Equal(OnlineOrderStatus.Completed, completed.Status);
        Assert.Single(await context.Kitchen.TicketsByOrderAsync(received.OrderCode));
        var order = Assert.Single(await context.Orders.ByDateAsync(DateOnly.FromDateTime(Now.Date)));
        Assert.Equal(OrderSource.Delivery, order.Source);
        Assert.Equal("DELIVERY", order.OnlineChannelCode);
        Assert.Equal("external-2", order.ExternalOrderId);
        Assert.Equal(PaymentMethod.ExternalOnline, order.Method);
        Assert.Equal("provider-ref", Assert.Single(order.Payments).Reference);
        Assert.Equal(completed.Id, (await context.Service.CompleteAsync(completed.Id, context.Manager, context.Session)).Id);
    }

    [Fact]
    public async Task Recipe_out_of_stock_is_held_in_exception_queue_even_without_counter_hard_block()
    {
        var context = await CreateAsync();
        await context.Service.SaveMappingAsync(new("", "delivery", CatalogMappingKind.Product, "tea", "product"), context.Manager);
        var settings = new SqliteSettingsStore(Database);
        await settings.SetFeatureToggleSettingsAsync(new(InventoryEnabled: true, RecipeEnabled: true,
            StockAlertsEnabled: false, HardBlockOutOfStock: false));
        var inventory = new SqliteInventoryStore(Database);
        await inventory.SaveIngredientAsync(new("ingredient", "Trà", "g", "Nguyên liệu", 0m));
        await inventory.SaveRecipeAsync(new("recipe", RecipeTargetType.Product, "product", "ingredient", 10m));

        var order = await context.Service.ImportAsync(Submission("external-stock", 54_000m));

        Assert.Equal(OnlineOrderStatus.NeedsAttention, order.Status);
        Assert.Contains(order.Issues, x => x.Code == "OUT_OF_STOCK");
    }

    [Fact]
    public async Task Payment_mismatch_stays_in_exception_queue_and_cannot_prepare()
    {
        var context = await CreateAsync();
        await context.Service.SaveMappingAsync(new("", "delivery", CatalogMappingKind.Product, "tea", "product"), context.Manager);
        var order = await context.Service.ImportAsync(Submission("external-3", 50_000m));

        Assert.Equal(OnlineOrderStatus.NeedsAttention, order.Status);
        Assert.Contains(order.Issues, x => x.Code == "PAYMENT_MISMATCH");
        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.StartPreparingAsync(order.Id, context.Manager, context.Session.Id));
    }

    [Fact]
    public async Task Subscription_expiry_does_not_block_online_intake_or_completion()
    {
        // Licence enforcement removed (owner decision 2026-10-26): Mini/expired periods never block;
        // completion still stays idempotent (exactly one financial order).
        var licence = new SwitchableDistributionService
        {
            StatusOverride = new LicenseStatus(LicenseState.Active, Now, Now.AddDays(30), 30, "",
                LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB-TEST")
        };
        var context = await CreateAsync(licence);
        await context.Service.SaveMappingAsync(new("", "delivery", CatalogMappingKind.Product, "tea", "product"), context.Manager);
        var received = await context.Service.ImportAsync(Submission("accepted-before-expiry", 54_000m));
        var preparing = await context.Service.StartPreparingAsync(received.Id, context.Manager, context.Session.Id);
        licence.StatusOverride = licence.StatusOverride with { State = LicenseState.Expired };
        var afterExpiry = await context.Service.ImportAsync(Submission("after-expiry", 54_000m));
        Assert.Equal(OnlineOrderStatus.Received, afterExpiry.Status);
        Assert.Equal(2, (await context.Store.OrdersAsync()).Count);
        Assert.Equal(OnlineOrderStatus.Completed,
            (await context.Service.CompleteAsync(preparing.Id, context.Manager, context.Session)).Status);
        Assert.Single(await context.Orders.ByDateAsync(DateOnly.FromDateTime(Now.Date)));
        Assert.Equal(OnlineOrderStatus.Completed,
            (await context.Service.CompleteAsync(preparing.Id, context.Manager, context.Session)).Status);
        Assert.Single(await context.Orders.ByDateAsync(DateOnly.FromDateTime(Now.Date)));
    }

    private async Task<Context> CreateAsync(IDistributionService? distribution = null)
    {
        var products = new SqliteProductStore(Database);
        await products.SaveAsync(new Product("product", "Trà", 50_000m, "Nước", categoryId: "category"));
        var groups = new SqliteOptionGroupStore(Database);
        var assignments = new SqliteProductOptionAssignmentStore(Database);
        var settings = new SqliteSettingsStore(Database);
        await settings.SetVatRateAsync(0.08m);
        var online = new SqliteOnlineOrderStore(Database);
        var inventory = new SqliteInventoryStore(Database);
        var orders = new SqliteOrderStore(Database);
        var kitchen = new SqliteKitchenTicketStore(Database);
        await kitchen.SaveStationAsync(KitchenStation.Create("Bar", isDefault: true));
        var manager = new UserAccount("manager", "manager", "Manager", "Quản lý", UserRole.Administrator,
            "hash", new HashSet<PosPermission> { PosPermission.OnlineOrdersManage, PosPermission.SalesAccess }, true, Now, Now);
        var session = new WorkSession("shift", manager.Id, manager.DisplayName, UserRole.Administrator, DateOnly.FromDateTime(Now.Date),
            WorkShift.Morning, 0L, Now);
        var service = new OnlineOrderService(online, products, groups, assignments, settings,
            new SqlitePricingStore(Database), inventory, orders, new KitchenTicketDispatchService(kitchen), new FixedClock(Now), distribution);
        return new(service, online, orders, kitchen, manager, session);
    }

    private static OnlineOrderSubmission Submission(string externalId, decimal amount) => new("delivery", externalId,
        [new OnlineOrderLineInput("tea", 1)], new(OnlinePaymentStatus.ProviderPaid, amount, "Partner", "provider-ref"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
    private sealed record Context(OnlineOrderService Service, SqliteOnlineOrderStore Store, SqliteOrderStore Orders,
        SqliteKitchenTicketStore Kitchen, UserAccount Manager, WorkSession Session);
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
}
