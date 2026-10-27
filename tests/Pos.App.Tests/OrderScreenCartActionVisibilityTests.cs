using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class OrderScreenCartActionVisibilityTests : BunitContext
{
    private const string Actions = "aside[aria-label='Current Order Cart'] [data-cart-actions]";
    private const string Footer = "aside[aria-label='Current Order Cart'] [data-slot='card-footer']";
    private readonly Cart _cart = new();
    private readonly ActionSettings _settings = new();

    private async Task Arrange(bool permitted = true, bool licensed = true, bool printer = true, bool services = true, bool managerApproval = false)
    {
        JSInterop.Mode = JSRuntimeMode.Loose;
        Services.AddSingleton(_cart);
        Services.AddSingleton<IProductStore>(new ProductStoreFake());
        Services.AddSingleton<ISettingsStore>(_settings);
        Services.AddSingleton<ICategoryStore>(new CategoryStoreFake());
        Services.AddSingleton<IOptionGroupStore>(new OptionGroupStoreFake());
        Services.AddSingleton<IProductOptionAssignmentStore>(new ProductOptionAssignmentStoreFake());
        Services.AddSingleton<IComboStore>(new ComboStoreFake());
        var orders = new OrderStoreFake();
        Services.AddSingleton<IOrderStore>(orders);
        Services.AddSingleton<ISalesOrderCodeIssuer>(new OrderStoreCodeIssuer(orders));
        var permissions = permitted
            ? new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.CustomersLookup, PosPermission.DiscountApply, PosPermission.LoyaltyRedeem }
            : new HashSet<PosPermission>();
        var users = new ApprovalUserStore([TestUserFactory.Create("cashier", "Thu ngân", permissions)]);
        var auth = new AuthSession(users, new WorkSessionStoreFake(), new PasswordHasherFake());
        Assert.True((await auth.LoginAsync("cashier", "StrongPass!1")).Success);
        Services.AddSingleton<IPosSession>(auth);
        Services.AddSingleton<ILicenseStatusSource>(new ActionLicense(licensed));
        if (printer) Services.AddSingleton<ICupLabelPrinter>(new ActionPrinter());
        if (managerApproval) Services.AddSingleton<IManagerApprovalService>(new ManagerApprovalService(users, new PasswordHasherFake()));
        if (services)
        {
            Services.AddSingleton<ICustomerStore>(new InMemoryCustomerStore([]));
            var ledger = new LoyaltyLedger([]);
            Services.AddSingleton<ILoyaltyBalanceReader>(ledger);
            Services.AddSingleton<ILoyaltyLedgerStore>(ledger);
            Services.AddSingleton<CustomerLookupService>();
            Services.AddSingleton<IKitchenTicketStore>(new ActionKitchen());
        }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Customer_and_label_toggles_control_presence_in_empty_and_populated_cart(bool customers, bool labels)
    {
        _settings.Features = new FeatureToggleSettings(CustomersEnabled: customers);
        _settings.LabelsEnabled = labels;
        await Arrange();
        var cut = Render<OrderScreen>();
        cut.WaitForAssertion(() => Assert.Equal(customers ? 1 : 0, cut.FindAll(Actions + " button[data-target='customer-lookup']").Count));
        Assert.Equal(labels ? 1 : 0, cut.FindAll(Actions + " button[aria-label='In tem ly']").Count);
        Assert.Single(cut.FindAll(Actions + " button[data-target='discounts-promotions']"));
        Assert.Single(cut.FindAll(Actions + " button[aria-label='Gửi bar/bếp']"));
        Assert.Empty(cut.FindAll(Actions + " button[data-target='transfer-table']"));
        foreach (var selector in new[] { "button[data-target='discounts-promotions']", "button[aria-label='Gửi bar/bếp']", "button[aria-label='In tem ly']" })
            Assert.All(cut.FindAll(Actions + " " + selector), button => Assert.True(button.HasAttribute("disabled")));
        await cut.InvokeAsync(() => _cart.Add(new Product("tea", "Trà", 30_000m, "Trà")));
        cut.WaitForAssertion(() => Assert.False(cut.Find(Actions + " button[data-target='discounts-promotions']").HasAttribute("disabled")));
        Assert.Equal(labels ? 1 : 0, cut.FindAll("button[aria-label='In tem Trà']").Count);
        Assert.Equal(labels ? 1 : 0, cut.FindAll("button[aria-label='In lại tem Trà']").Count);
        Assert.All(cut.FindAll(Actions + " button[aria-label='In tem ly'], " + Actions + " button[aria-label='Gửi bar/bếp']"), button => Assert.False(button.HasAttribute("disabled")));
    }

    [Fact]
    public async Task Missing_permissions_hide_optional_controls_instead_of_disabling_placeholders()
    {
        _settings.LabelsEnabled = true;
        await Arrange(permitted: false);
        var cut = Render<OrderScreen>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(Actions + " button"))); // Core bills action remains.
        Assert.Empty(cut.FindAll(Actions + " button[data-target='customer-lookup'], " + Actions + " button[data-target='discounts-promotions'], " + Actions + " button[aria-label='Gửi bar/bếp'], " + Actions + " button[aria-label='In tem ly']"));
        Assert.Contains("Hoàn tất", cut.Find(Footer).TextContent);
        Assert.Contains("Bill đang mở", cut.Find(Footer).TextContent);
    }

    [Fact]
    public async Task Unlicensed_status_still_shows_customer_kitchen_manual_discount_and_printer()
    {
        // Licence enforcement removed (owner decision 2026-10-26): a paid tier that omits customer
        // profiles/kitchen no longer hides those cart actions; only permissions/toggles/services do.
        _settings.LabelsEnabled = true;
        await Arrange(licensed: false);
        var cut = Render<OrderScreen>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(Actions + " button[data-target='discounts-promotions']")));
        Assert.Single(cut.FindAll(Actions + " button[data-target='customer-lookup']"));
        Assert.Single(cut.FindAll(Actions + " button[aria-label='Gửi bar/bếp']"));
        Assert.Single(cut.FindAll(Actions + " button[aria-label='In tem ly']"));
        Assert.Empty(cut.FindAll("#license-sale-blocked"));
    }

    [Fact]
    public async Task Missing_services_hide_actions_and_never_query_unsupported_LAN_printer_settings()
    {
        _settings.ThrowPrinterSettings = true;
        await Arrange(printer: false, services: false);
        var cut = Render<OrderScreen>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(Actions + " button[data-target='discounts-promotions']")));
        Assert.Equal(0, _settings.PrinterReads);
        Assert.Empty(cut.FindAll(Actions + " button[data-target='customer-lookup']"));
        Assert.Empty(cut.FindAll(Actions + " button[aria-label='In tem ly']"));
        Assert.Empty(cut.FindAll(Actions + " button[aria-label='Gửi bar/bếp']"));
        Assert.Contains("Hoàn tất", cut.Find(Footer).TextContent);
    }

    [Fact]
    public async Task Printer_settings_failure_hides_only_print_actions_and_keeps_sales_rendered()
    {
        _settings.ThrowPrinterSettings = true;
        await Arrange();
        var cut = Render<OrderScreen>();
        cut.WaitForAssertion(() => Assert.Equal(1, _settings.PrinterReads));
        Assert.Empty(cut.FindAll(Actions + " button[aria-label='In tem ly']"));
        Assert.Single(cut.FindAll(Actions + " button[data-target='customer-lookup']"));
        Assert.Contains("Hoàn tất", cut.Find(Footer).TextContent);
    }

    [Fact]
    public async Task Promotions_off_does_not_remove_manager_approved_manual_discount()
    {
        _settings.Features = new FeatureToggleSettings(CustomersEnabled: false, PromotionsEnabled: false);
        await Arrange(permitted: false, managerApproval: true);
        var cut = Render<OrderScreen>();
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(Actions + " button[data-target='discounts-promotions']")));
        Assert.Empty(cut.FindAll("#coupon-code"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Loyalty_controls_follow_customer_availability_without_removing_manual_discount(bool customers)
    {
        _settings.Features = new FeatureToggleSettings(CustomersEnabled: customers);
        await Arrange();
        var cut = Render<OrderScreen>();
        cut.WaitForAssertion(() => Assert.Equal(customers ? 1 : 0, cut.FindAll("#loyalty-points").Count));
        Assert.Single(cut.FindAll(Actions + " button[data-target='discounts-promotions']"));
    }

    private sealed class ActionSettings : ISettingsStore
    {
        public FeatureToggleSettings Features { get; set; } = new();
        public bool LabelsEnabled { get; set; }
        public bool ThrowPrinterSettings { get; set; }
        public int PrinterReads { get; private set; }
        public Task<decimal> GetVatRateAsync() => Task.FromResult(Vat.DefaultRate);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() => Task.FromResult(Features);
        public Task<LabelPrinterSettings> GetLabelPrinterSettingsAsync()
        {
            PrinterReads++;
            if (ThrowPrinterSettings) throw new NotSupportedException("Printer settings unavailable on LAN client.");
            return Task.FromResult(new LabelPrinterSettings(Enabled: LabelsEnabled));
        }
    }

    private sealed class ActionLicense(bool licensed) : ILicenseStatusSource
    {
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LicenseStatus(LicenseState.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), 30, "active",
                LicensedModules: licensed ? [LicenseModules.Sales, SubscriptionModules.CustomerProfiles, LicenseModules.Kitchen, LicenseModules.Tables, LicenseModules.Loyalty] : [LicenseModules.Sales],
                LastPaidOrderReference: "TEST-PAID"));
    }

    private sealed class ActionPrinter : ICupLabelPrinter
    {
        public Task PrintAsync(IReadOnlyList<CupLabel> labels, LabelPrinterSettings settings, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class ActionKitchen : IKitchenTicketStore
    {
        public Task<IReadOnlyList<KitchenStation>> StationsAsync(bool includeArchived = false) => Task.FromResult<IReadOnlyList<KitchenStation>>([]);
        public Task SaveStationAsync(KitchenStation station) => Task.CompletedTask;
        public Task ArchiveStationAsync(string stationId) => Task.CompletedTask;
        public Task SaveTicketAsync(KitchenTicket ticket) => Task.CompletedTask;
        public Task SaveTicketsAsync(IReadOnlyList<KitchenTicket> tickets) => Task.CompletedTask;
        public Task SetLineProgressAsync(string ticketId, string lineId, PreparationLineStatus status, string actorId, string? workSessionId = null) => Task.CompletedTask;
        public Task<IReadOnlyList<KitchenLineProgress>> ProgressAsync(string ticketId) => Task.FromResult<IReadOnlyList<KitchenLineProgress>>([]);
        public Task<IReadOnlyList<KitchenTicket>> TicketsByOrderAsync(string orderCode) => Task.FromResult<IReadOnlyList<KitchenTicket>>([]);
        public Task<IReadOnlyList<KitchenTicket>> RecentTicketsAsync(int limit = 100) => Task.FromResult<IReadOnlyList<KitchenTicket>>([]);
    }
}
