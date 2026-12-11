using Pos.Core;
using Pos.Data;
using Xunit;

namespace Pos.Core.Tests;

public sealed class SubscriptionWriteBoundaryTests
{
    // Licence enforcement removed (owner decision 2026-10-26): the subscription wrappers remain in the
    // DI chain but must pass every read/write straight through regardless of tier or licence state.
    // Staff permission checks in the Authorized* stores are unchanged.
    private static async Task AssertNotLicenceDenied(Func<Task> action)
    {
        var error = await Record.ExceptionAsync(action);
        Assert.False(error is UnauthorizedAccessException, $"Licence/permission denial was not expected: {error}");
    }

    [Fact]
    public async Task Pricing_promotion_coupon_loyalty_and_inventory_wrappers_never_block_on_licence_tier_or_expiry()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-sub-modules-{Guid.NewGuid():N}.db3");
        try
        {
            var users = new SqliteUserStore(path);
            var auth = new AuthSession(users, new SqliteWorkSessionStore(path), new Pbkdf2PasswordHasher());
            Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
            Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
            var now = DateTimeOffset.UtcNow;
            var status = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "",
                LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB-BOUNDARY");
            var rawPromotions = new SqlitePromotionStore(path);
            var rawCoupons = new SqliteCouponStore(path);
            var rawLoyalty = new SqliteLoyaltyLedger(path);
            await rawPromotions.SaveAsync(new PromotionRule("seed-promo", "Seed promotion", PriceAdjustmentKind.Percentage,
                5m, now.AddDays(-1), now.AddDays(1), IsActive: true));
            await rawCoupons.SaveAsync(new Coupon("seed-coupon", "SEED", "Seed coupon", PriceAdjustmentKind.FixedAmount,
                1_000m, now.AddDays(-1), now.AddDays(1), IsActive: true));
            await rawLoyalty.AdjustAsync("seed-customer", 10, "seed", auth.User!, "shift", "seed-loyalty", now);
            var access = new SubscriptionWriteAccess(_ => Task.FromResult(status));
            var pricing = new SubscriptionPricingStore(new SqlitePricingStore(path), access);
            var promotions = new SubscriptionPromotionStore(rawPromotions, access);
            var coupons = new SubscriptionCouponStore(rawCoupons, access);
            var loyalty = new SubscriptionLoyaltyStore(rawLoyalty, access);
            var inventory = new AuthorizedInventoryStore(new SqliteInventoryStore(path), auth, access);
            var group = new IngredientGroup("sub-group", "Test");
            // A paid Mini period (which never listed inventory/pricing/promotions/loyalty) no longer
            // hides reads or blocks writes: every call reaches the backing store.
            await inventory.SaveIngredientGroupAsync(group);
            Assert.Contains(await new SqliteInventoryStore(path).IngredientGroupsAsync(), x => x.Id == group.Id);
            // Null payloads prove only that the wrapper delegated to the backing store (which then
            // rejects the argument); a licence denial would surface as UnauthorizedAccessException.
            await AssertNotLicenceDenied(() => inventory.RecordSaleAsync(null!, null!));
            await AssertNotLicenceDenied(() => pricing.SavePriceBookAsync(null!, auth.User!, "test"));
            await AssertNotLicenceDenied(() => promotions.SaveAsync(null!));
            await AssertNotLicenceDenied(() => coupons.SaveAsync(null!));
            Assert.Single(await promotions.ActiveAsync(now));
            Assert.Single(await promotions.AllAsync());
            Assert.Single(await coupons.AllAsync());
            Assert.NotNull(await coupons.FindActiveByCodeAsync("SEED"));
            Assert.Equal(10, await loyalty.AvailablePointsAsync("seed-customer"));
            Assert.Equal(10, await loyalty.TotalAvailablePointsAsync());
            Assert.Single(await loyalty.EntriesAsync("seed-customer"));
            await loyalty.AdjustAsync("seed-customer", 1, "test", auth.User!, "shift", "mini-adjust", now);
            Assert.Equal(11, await loyalty.AvailablePointsAsync("seed-customer"));

            status = status with { State = LicenseState.Expired, ValidUntil = now.AddDays(-1), DaysRemaining = 0 };
            await inventory.ArchiveIngredientGroupAsync(group.Id);
            Assert.Contains(await new SqliteInventoryStore(path).IngredientGroupsAsync(true), x => x.Id == group.Id && x.IsArchived);
            await AssertNotLicenceDenied(() => inventory.RecordSaleAsync(null!, null!));
            await AssertNotLicenceDenied(() => inventory.ReverseSaleAsync("ORD-1", "test", auth.User!.Id));
            Assert.Single(await promotions.AllAsync());
            Assert.Single(await coupons.AllAsync());
            Assert.Equal(11, await loyalty.AvailablePointsAsync("seed-customer"));
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Direct_table_customer_and_kitchen_interface_writes_reach_sqlite_for_any_tier_or_expired_period()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-sub-writes-{Guid.NewGuid():N}.db3");
        try
        {
            var users = new SqliteUserStore(path);
            var auth = new AuthSession(users, new SqliteWorkSessionStore(path), new Pbkdf2PasswordHasher());
            Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
            Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
            var now = DateTimeOffset.UtcNow;
            var license = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "",
                LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB-1");
            var access = new SubscriptionWriteAccess(_ => Task.FromResult(license));
            var rawTables = new SqliteDiningTableStore(path);
            var rawCustomers = new SqliteCustomerStore(path);
            var rawKitchen = new SqliteKitchenTicketStore(path);
            var tables = new AuthorizedDiningTableStore(rawTables, auth, access);
            var customers = new AuthorizedCustomerStore(rawCustomers, auth, access);
            var kitchen = new AuthorizedKitchenTicketStore(rawKitchen, auth, access);
            var area = new DiningArea("area-sub", "Quầy");
            var customer = new Customer("customer-sub", "0912345678", "Khách thử", "Thành viên");
            var station = KitchenStation.Create("Bar", ["Trà"], isDefault: true);

            // Licence enforcement removed (owner decision 2026-10-26): a Mini paid period that never
            // listed tables/customers/kitchen no longer blocks these writes or reads.
            await tables.SaveAreaAsync(area);
            await customers.SaveAsync(customer);
            await kitchen.SaveStationAsync(station);
            Assert.Single(await rawTables.AreasAsync());
            Assert.Single(await rawCustomers.AllAsync());
            Assert.Contains(await rawKitchen.StationsAsync(), value => value.Id == station.Id);
            Assert.Equal(customer.Id, (await customers.FindByIdAsync(customer.Id))?.Id);
            Assert.Single(await customers.AllAsync());
            Assert.Single(await customers.SearchAsync("0912"));
            Assert.Single(await customers.SearchByPhoneAsync("0912"));

            license = license with { State = LicenseState.Expired, ValidUntil = now.AddDays(-1), DaysRemaining = 0 };
            await tables.ArchiveAreaAsync(area.Id);
            await customers.ArchiveAsync(customer.Id);
            Assert.True(Assert.Single(await rawTables.AreasAsync(includeArchived: true)).IsArchived);
            Assert.NotEqual(CustomerStatus.Active, Assert.Single(await rawCustomers.AllAsync()).Status);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Expired_entitlements_keep_discount_reads_new_reservations_and_existing_coupon_and_loyalty_recovery()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-sub-expiry-recovery-{Guid.NewGuid():N}.db3");
        try
        {
            var users = new SqliteUserStore(path);
            var auth = new AuthSession(users, new SqliteWorkSessionStore(path), new Pbkdf2PasswordHasher());
            Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
            Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
            var actor = auth.User!;
            var now = DateTimeOffset.UtcNow;
            var rawPromotions = new SqlitePromotionStore(path);
            var rawCoupons = new SqliteCouponStore(path);
            var rawLoyalty = new SqliteLoyaltyLedger(path);
            var coupon = new Coupon("expiry-coupon", "EXPIRY", "Expiry test", PriceAdjustmentKind.FixedAmount, 1_000m,
                now.AddDays(-1), now.AddDays(1), IsActive: true);
            await rawPromotions.SaveAsync(new PromotionRule("expiry-promo", "Expiry promotion", PriceAdjustmentKind.Percentage,
                5m, now.AddDays(-1), now.AddDays(1)));
            await rawCoupons.SaveAsync(coupon);
            await rawLoyalty.AdjustAsync("expiry-customer", 10, "seed", actor, "shift", "expiry-seed", now);
            var policy = new LoyaltyPolicy(RedemptionVndPerPoint: 1_000m);
            var loyaltyReservationToCommit = await rawLoyalty.ReserveRedemptionAsync("expiry-customer", "ORD-COMMIT", 1,
                policy, actor, "shift", "expiry-reserve-commit", now);
            var loyaltyReservationToRelease = await rawLoyalty.ReserveRedemptionAsync("expiry-customer", "ORD-RELEASE", 1,
                policy, actor, "shift", "expiry-reserve-release", now);
            var couponReservationToConsume = await rawCoupons.ReserveAsync(coupon, "ORD-COUPON-1", "session-1", null,
                actor.Id, "shift", "expiry-coupon-consume", now, TimeSpan.FromMinutes(15));
            var couponReservationToRelease = await rawCoupons.ReserveAsync(coupon, "ORD-COUPON-2", "session-2", null,
                actor.Id, "shift", "expiry-coupon-release", now, TimeSpan.FromMinutes(15));

            var status = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "",
                LicensedModules: SubscriptionPlans.ProFnb.Modules, LastPaidOrderReference: "SUB-EXPIRY-RECOVERY");
            var access = new SubscriptionWriteAccess(_ => Task.FromResult(status));
            var promotions = new SubscriptionPromotionStore(rawPromotions, access);
            var coupons = new SubscriptionCouponStore(rawCoupons, access);
            var loyalty = new SubscriptionLoyaltyStore(rawLoyalty, access);
            status = status with { State = LicenseState.Expired, ValidUntil = now.AddDays(-1), DaysRemaining = 0 };

            // Licence enforcement removed (owner decision 2026-10-26): an expired paid period no
            // longer hides discount/loyalty reads nor blocks new reservations or earning.
            Assert.Single(await promotions.ActiveAsync(now));
            Assert.Single(await promotions.AllAsync());
            Assert.Single(await coupons.AllAsync());
            Assert.NotNull(await coupons.FindActiveByCodeAsync("EXPIRY"));
            Assert.True(await loyalty.AvailablePointsAsync("expiry-customer") > 0);
            Assert.True(await loyalty.TotalAvailablePointsAsync() > 0);
            Assert.NotEmpty(await loyalty.EntriesAsync("expiry-customer"));
            await AssertNotLicenceDenied(() => promotions.SaveAsync(null!));
            await AssertNotLicenceDenied(() => coupons.SaveAsync(null!));
            Assert.Equal("ORD-NEW", (await coupons.ReserveAsync(coupon, "ORD-NEW", "session-new", null,
                actor.Id, "shift", "expiry-new-coupon", now, TimeSpan.FromMinutes(15))).OrderCode);
            Assert.Equal(LoyaltyLedgerEntryType.Reserve, (await loyalty.ReserveRedemptionAsync("expiry-customer", "ORD-NEW", 1,
                policy, actor, "shift", "expiry-new-loyalty", now)).Type);
            await AssertNotLicenceDenied(() => loyalty.EarnAsync("expiry-customer", "ORD-NEW", 1_000m,
                policy, actor.Id, "shift", "expiry-new-earn", now));

            Assert.Equal("ORD-COUPON-1", (await coupons.ConsumeAsync(couponReservationToConsume.Id,
                "ORD-COUPON-1", "expiry-consume", now)).OrderCode);
            Assert.Equal(CouponReservationStatus.Released,
                (await coupons.ReleaseAsync(couponReservationToRelease.Id, now)).Status);
            Assert.Equal(LoyaltyLedgerEntryType.Redeem,
                (await loyalty.CommitRedemptionAsync(loyaltyReservationToCommit, "expiry-loyalty-commit", now)).Type);
            Assert.Equal(LoyaltyLedgerEntryType.Release,
                (await loyalty.ReleaseRedemptionAsync(loyaltyReservationToRelease, "expiry-loyalty-release", now)).Type);
        }
        finally { try { File.Delete(path); } catch { } }
    }
}
