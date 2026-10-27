using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class WaiterOrderingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pos-waiter-" + Guid.NewGuid().ToString("N"));
    private string Database => Path.Combine(_dir, "pos.db3");
    private static readonly DateTimeOffset Now = new(2026, 9, 9, 8, 0, 0, TimeSpan.Zero);
    public WaiterOrderingTests() => Directory.CreateDirectory(_dir);

    [Fact]
    public async Task Pairing_is_one_time_hashed_non_expiring_and_immediately_revocable()
    {
        var c = await CreateAsync();
        var pairing = await c.Service.IssuePairingAsync(c.Manager);
        c.Clock.Advance(TimeSpan.FromDays(365));
        var session = await c.Service.PairAsync(pairing.Code, c.Waiter.Username, Password, "Máy bàn 1");
        Assert.NotEqual(WaiterOrderingService.Hash(pairing.Code), pairing.Code);
        Assert.Equal(WaiterOrderingService.Hash(session.Token), session.Device.TokenHash);
        Assert.NotEqual(session.Token, session.Device.TokenHash);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => c.Service.PairAsync(pairing.Code, c.Waiter.Username, Password, "Máy khác"));
        c.Clock.Advance(TimeSpan.FromDays(365));
        Assert.Single((await c.Service.OverviewAsync(session.Token)).Tables);
        await c.Service.RevokeAsync(c.Manager, session.Device.Id);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => c.Service.OverviewAsync(session.Token));
        Assert.Contains(await c.Service.AuditAsync(c.Manager), x => x.Action == "Pair" && x.ActorId == c.Waiter.Id);
        Assert.Contains(await c.Service.AuditAsync(c.Manager), x => x.Action == "Revoke" && x.ActorId == c.Manager.Id);
        var unauthorized = c.Waiter with { RoleClaims = new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.WaiterAccess } };
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => c.Service.DevicesAsync(unauthorized));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => c.Service.AuditAsync(unauthorized));
    }

    [Fact]
    public async Task Server_reprices_and_rejects_invalid_options_stale_revisions_and_payment_locks()
    {
        var c = await CreateAsync(price: 40_000m);
        var token = await PairAsync(c);
        var first = await c.Service.SaveBillAsync(token, new("one", "table", null, 0,
            [new("product", 2, ["large"], "ít đá")]));
        Assert.Equal(90_000m, first.Total);
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Service.SaveBillAsync(token,
            new("bad-option", "table", first.BillId, first.Revision, [new("product", 1, ["forged"])])));
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Service.SaveBillAsync(token,
            new("stale", "table", first.BillId, 0, [new("product", 1, ["large"])])));
        var open = (await c.Bills.FindAsync(first.BillId))!;
        await c.Bills.TransitionAsync(open.Id, open.Revision, OpenBillState.PaymentInProgress, c.Waiter.Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Service.SaveBillAsync(token,
            new("locked", "table", first.BillId, first.Revision + 1, [new("product", 1, ["large"])])));
    }

    [Fact]
    public async Task Waiter_edit_keeps_the_vat_policy_the_bill_captured_when_settings_change_later()
    {
        var c = await CreateAsync(price: 40_000m);
        var token = await PairAsync(c);
        var settings = new SqliteSettingsStore(Database);
        var inclusive = await settings.SetVatPolicyAsync(0.10m, VatPricingMode.TaxInclusive);
        var first = await c.Service.SaveBillAsync(token, new("one", "table", null, 0, [new("product", 2, ["large"], "")]));
        Assert.Equal(90_000m, first.Total); // tax-inclusive: VAT is extracted, never added on top

        await settings.SetVatPolicyAsync(0.08m, VatPricingMode.TaxExclusive); // owner flips the policy afterwards
        var edited = await c.Service.SaveBillAsync(token, new("two", "table", first.BillId, first.Revision, [new("product", 3, ["large"], "")]));

        var cart = (await c.Bills.FindAsync(edited.BillId))!.RestoreCart();
        Assert.Equal(VatPricingMode.TaxInclusive, cart.VatMode);
        Assert.Equal(0.10m, cart.VatRate);
        Assert.Equal(inclusive.Revision, cart.VatPolicyRevision);
        Assert.Equal(135_000m, edited.Total); // still no tax added after the edit
    }

    [Fact]
    public async Task Reassigned_table_rejects_waiter_edit_without_bill_audit_receipt_or_journal_event()
    {
        var c = await CreateAsync();
        var token = await PairAsync(c);
        var first = await c.Service.SaveBillAsync(token,
            new("first", "table", null, 0, [new("product", 1, ["large"])]));
        var journal = new SqliteLanBillEventJournal(Database);
        var before = await journal.ReadAsync(null, 0);
        using (var db = new SQLiteConnection(Database))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ? WHERE Id = ?", "OTHER", "table");

        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Service.SaveBillAsync(token,
            new("stale-owner", "table", first.BillId, first.Revision, [new("product", 2, ["large"])])));
        Assert.Equal(first.Revision, (await c.Bills.FindAsync(first.BillId))!.Revision);
        Assert.Single(await c.Bills.AuditAsync(first.BillId));
        Assert.Equal(before.HighWatermark, (await journal.ReadAsync(before.Epoch, before.HighWatermark)).HighWatermark);
        using (var db = new SQLiteConnection(Database))
            db.Execute("UPDATE dining_tables SET CurrentOrderCode = ? WHERE Id = ?", first.OrderCode, "table");
        var retried = await c.Service.SaveBillAsync(token,
            new("stale-owner", "table", first.BillId, first.Revision, [new("product", 2, ["large"])]));
        Assert.True(retried.Revision > first.Revision);
    }

    [Fact]
    public async Task Expired_license_allows_new_bill_and_edits_to_an_existing_bill()
    {
        // Licence enforcement removed (owner decision 2026-10-26).
        var c = await CreateAsync();
        var token = await PairAsync(c);
        var existing = await c.Service.SaveBillAsync(token, new("existing", "table", null, 0, [new("product", 1, ["large"])]));
        await new SqliteDiningTableStore(Database).SaveTableAsync(new("table-2", "area", "Bàn 2"));
        var expiredService = await CreateServiceAsync(c.Clock, distribution: new ExpiredDistributionService());

        var created = await expiredService.SaveBillAsync(token,
            new("new-allowed", "table-2", null, 0, [new("product", 1, ["large"])]));
        Assert.NotEqual(existing.BillId, created.BillId);
        var edited = await expiredService.SaveBillAsync(token,
            new("edit-allowed", "table", existing.BillId, existing.Revision, [new("product", 2, ["large"])]));
        Assert.True(edited.Revision > existing.Revision);
    }

    [Fact]
    public async Task Paid_mini_can_create_and_edit_waiter_bill_with_valid_device_token()
    {
        // Licence enforcement removed (owner decision 2026-10-26): a tier without waiter-lan no longer
        // blocks; the device token/permission checks remain the only gate.
        var c = await CreateAsync();
        var token = await PairAsync(c);
        var existing = await c.Service.SaveBillAsync(token, new("existing", "table", null, 0, [new("product", 1, ["large"])]));
        await new SqliteDiningTableStore(Database).SaveTableAsync(new("table-2", "area", "Bàn 2"));
        var mini = new SwitchableDistributionService
        {
            StatusOverride = new LicenseStatus(LicenseState.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), 30,
                "", LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB-TEST")
        };
        var service = await CreateServiceAsync(c.Clock, distribution: mini);
        var created = await service.SaveBillAsync(token,
            new("new-allowed", "table-2", null, 0, [new("product", 1, ["large"])]));
        Assert.NotEqual(existing.BillId, created.BillId);
        var allowed = await service.SaveBillAsync(token,
            new("edit-allowed", "table", existing.BillId, existing.Revision, [new("product", 2, ["large"])]));
        Assert.True(allowed.Revision > existing.Revision);
        Assert.Equal(allowed.Revision, (await c.Bills.FindAsync(existing.BillId))!.Revision);
        // A revoked device token is still refused regardless of licence.
        await c.Service.RevokeAsync(c.Manager, (await c.Service.DevicesAsync(c.Manager)).Single().Id);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SaveBillAsync(token,
            new("after-revoke", "table", existing.BillId, allowed.Revision, [new("product", 3, ["large"])])));
    }

    [Fact]
    public async Task Unknown_outcome_retry_is_exactly_once_and_kitchen_delta_is_not_duplicated()
    {
        var c = await CreateAsync();
        await c.Kitchen.SaveStationAsync(KitchenStation.Create("Bar", isDefault: true));
        var token = await PairAsync(c);
        var input = new WaiterBillSubmission("retry-key", "table", null, 0, [new("product", 1, ["large"])], true);
        var first = await c.Service.SaveBillAsync(token, input);
        var repeated = await c.Service.SaveBillAsync(token, input);
        Assert.Equal(first, repeated);
        Assert.Single(await c.Bills.ActiveAsync());
        Assert.Single(await c.Kitchen.TicketsByOrderAsync(first.OrderCode), x => x.Kind == KitchenTicketKind.New);
        Assert.Single(await c.Service.AuditAsync(c.Manager), x => x.Action == "BillCreate");
        await Assert.ThrowsAsync<InvalidOperationException>(() => c.Service.SaveBillAsync(token,
            input with { Lines = [new("product", 2, ["large"])] }));
    }

    [Fact]
    public async Task Restart_preserves_session_and_bill_while_role_deactivation_fails_closed()
    {
        var c = await CreateAsync();
        var token = await PairAsync(c);
        var saved = await c.Service.SaveBillAsync(token, new("persist", "table", null, 0, [new("product", 1, ["large"])]));
        var restarted = await CreateServiceAsync(c.Clock);
        Assert.Equal(saved.OrderCode, (await restarted.OverviewAsync(token)).Tables.Single().OrderCode);
        await c.Users.SaveAsync(c.Waiter with { IsActive = false });
        await Assert.ThrowsAsync<WaiterForbiddenException>(() => restarted.OverviewAsync(token));
    }

    private async Task<string> PairAsync(Context context)
    {
        var code = await context.Service.IssuePairingAsync(context.Manager);
        return (await context.Service.PairAsync(code.Code, context.Waiter.Username, Password, "Điện thoại A")).Token;
    }

    private const string Password = "Waiter-secure-123!";
    private async Task<Context> CreateAsync(decimal price = 50_000m)
    {
        var users = new SqliteUserStore(Database);
        var hasher = new Pbkdf2PasswordHasher();
        var waiter = new UserAccount("waiter", "waiter", "WAITER", "Nhân viên bàn", AccessPolicy.AdministratorRoleId,
            "Quản trị viên", true, hasher.Hash(Password), PermissionClaimCatalog.EveryPermission, true, Now, Now);
        var manager = new UserAccount("manager", "manager", "MANAGER", "Quản lý", AccessPolicy.AdministratorRoleId,
            "Quản trị viên", true, hasher.Hash(Password), PermissionClaimCatalog.EveryPermission, true, Now, Now);
        Assert.True(await users.TryCreateFirstAsync(manager));
        await users.SaveAsync(waiter);
        var clock = new AdjustableClock(Now);
        var service = await CreateServiceAsync(clock, price, users, hasher);
        return new(service, users, waiter, manager, new SqliteOpenBillStore(Database), new SqliteKitchenTicketStore(Database), clock);
    }

    private async Task<WaiterOrderingService> CreateServiceAsync(AdjustableClock clock, decimal price = 50_000m,
        SqliteUserStore? users = null, IPasswordHasher? hasher = null, IDistributionService? distribution = null)
    {
        users ??= new SqliteUserStore(Database); hasher ??= new Pbkdf2PasswordHasher();
        var tables = new SqliteDiningTableStore(Database);
        if (!(await tables.AreasAsync(true)).Any()) await tables.SaveAreaAsync(new("area", "Tầng 1"));
        if (!(await tables.TablesAsync(true)).Any()) await tables.SaveTableAsync(new("table", "area", "Bàn 1"));
        var products = new SqliteProductStore(Database);
        await products.SaveAsync(new("product", "Trà", price, "Nước", categoryId: "category"));
        var groups = new SqliteOptionGroupStore(Database);
        await groups.SaveAsync(new("size", "Kích cỡ", OptionSelectionMode.Single, 0, 1, 0,
            Values: [new MenuOptionValue("large", "Lớn", 5_000m, 0)]));
        var assignments = new SqliteProductOptionAssignmentStore(Database);
        await assignments.SaveForProductAsync("product", [new("product", "size", 0)]);
        var settings = new SqliteSettingsStore(Database); await settings.SetVatRateAsync(0);
        var bills = new SqliteOpenBillStore(Database);
        var kitchen = new SqliteKitchenTicketStore(Database);
        var pricing = new PricingStore([new("book", "LAN", "LAN", [SalesChannel.DineIn], [new("product", price)],
            Now.AddDays(-1), Now.AddDays(1), "UTC", Enum.GetValues<DayOfWeek>(), new(0, 0), new(23, 59),
            Priority: 10, Status: PricingRuleStatus.Published)]);
        var cartBuilder = new SelfOrderService(new SqliteSelfOrderStore(Database), tables, products, groups, assignments,
            settings, pricing, bills, new KitchenTicketDispatchService(kitchen), clock: clock);
        return new(new SqliteWaiterStore(Database), users, new SqliteWorkSessionStore(Database), hasher, tables, bills,
            new SqliteOrderStore(Database), cartBuilder, new KitchenTicketDispatchService(kitchen), clock: clock,
            distribution: distribution);
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
    private sealed record Context(WaiterOrderingService Service, SqliteUserStore Users, UserAccount Waiter,
        UserAccount Manager, SqliteOpenBillStore Bills, SqliteKitchenTicketStore Kitchen, AdjustableClock Clock);
    private sealed class AdjustableClock(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan duration) => _now = _now.Add(duration);
    }
    private sealed class PricingStore(IReadOnlyList<PriceBook> books) : IPricingStore
    {
        public Task<IReadOnlyList<PriceBook>> PriceBooksAsync(CancellationToken cancellationToken = default) => Task.FromResult(books);
        public Task<IReadOnlyList<ServiceChargeRule>> ServiceChargesAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<ServiceChargeRule>>([]);
        public Task SavePriceBookAsync(PriceBook rule, UserAccount actor, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task SaveServiceChargeAsync(ServiceChargeRule rule, UserAccount actor, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task AppendAuditAsync(PricingAuditEvent auditEvent, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<PricingAuditEvent>> AuditAsync(int limit = 100, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<PricingAuditEvent>>([]);
    }
}
