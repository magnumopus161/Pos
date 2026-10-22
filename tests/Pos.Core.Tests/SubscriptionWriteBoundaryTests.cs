using Pos.Core;
using Pos.Data;
using Xunit;

namespace Pos.Core.Tests;

public sealed class SubscriptionWriteBoundaryTests
{
    [Fact]
    public async Task Pricing_promotion_coupon_loyalty_and_inventory_writes_are_checked_before_store_calls()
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
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => inventory.SaveIngredientGroupAsync(group));
            // Both automatic sale deduction and refund/reversal must use the same live
            // inventory gate as direct stock edits, before invoking the backing store.
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => inventory.RecordSaleAsync(null!, null!));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => inventory.ReverseSaleAsync("ORD-1", "test", auth.User!.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => pricing.SavePriceBookAsync(null!, auth.User!, "test"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => promotions.SaveAsync(null!));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => coupons.SaveAsync(null!));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => loyalty.AdjustAsync("customer", 1, "test", auth.User!, "shift", "key", now));
            Assert.DoesNotContain(await new SqliteInventoryStore(path).IngredientGroupsAsync(), x => x.Id == group.Id);
            Assert.Empty(await promotions.ActiveAsync(now));
            Assert.Empty(await promotions.AllAsync());
            Assert.Empty(await coupons.AllAsync());
            Assert.Null(await coupons.FindActiveByCodeAsync("SEED"));
            Assert.Equal(0, await loyalty.AvailablePointsAsync("seed-customer"));
            Assert.Equal(0, await loyalty.TotalAvailablePointsAsync());
            Assert.Empty(await loyalty.EntriesAsync("seed-customer"));
            Assert.Equal(0, await loyalty.EarnedPointsAsync("seed-customer", now.AddDays(-1)));

            status = status with { LicensedModules = SubscriptionPlans.ProFnb.Modules };
            Assert.Single(await promotions.AllAsync());
            Assert.Single(await coupons.AllAsync());
            Assert.Equal(10, await loyalty.AvailablePointsAsync("seed-customer"));
            Assert.Single(await loyalty.EntriesAsync("seed-customer"));
            await inventory.SaveIngredientGroupAsync(group);
            Assert.Contains(await new SqliteInventoryStore(path).IngredientGroupsAsync(), x => x.Id == group.Id);
            status = status with { State = LicenseState.Expired };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => inventory.ArchiveIngredientGroupAsync(group.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => inventory.RecordSaleAsync(null!, null!));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => inventory.ReverseSaleAsync("ORD-1", "test", auth.User!.Id));
            Assert.Contains(await new SqliteInventoryStore(path).IngredientGroupsAsync(), x => x.Id == group.Id && !x.IsArchived);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Direct_table_customer_and_kitchen_interface_writes_check_the_current_period_before_sqlite()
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

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tables.SaveAreaAsync(area));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => customers.SaveAsync(customer));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => kitchen.SaveStationAsync(station));
            Assert.Empty(await rawTables.AreasAsync());
            Assert.Empty(await rawCustomers.AllAsync());
            Assert.DoesNotContain(await rawKitchen.StationsAsync(), value => value.Id == station.Id);

            license = license with { LicensedModules = SubscriptionPlans.Lite.Modules };
            await tables.SaveAreaAsync(area);
            await customers.SaveAsync(customer);
            Assert.Equal(customer.Id, (await customers.FindByIdAsync(customer.Id))?.Id);
            license = license with { LicensedModules = SubscriptionPlans.Mini.Modules };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => customers.AllAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => customers.FindByIdAsync(customer.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => customers.SearchAsync("0912"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => customers.SearchByPhoneAsync("0912"));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => kitchen.SaveStationAsync(station));
            license = license with { State = LicenseState.Expired };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tables.ArchiveAreaAsync(area.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => customers.ArchiveAsync(customer.Id));
            Assert.False(Assert.Single(await rawTables.AreasAsync()).IsArchived);
            Assert.Equal(CustomerStatus.Active, Assert.Single(await rawCustomers.AllAsync()).Status);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Expired_entitlements_hide_discount_reads_but_allow_existing_coupon_and_loyalty_recovery()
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

            Assert.Empty(await promotions.ActiveAsync(now));
            Assert.Empty(await promotions.AllAsync());
            Assert.Empty(await coupons.AllAsync());
            Assert.Null(await coupons.FindActiveByCodeAsync("EXPIRY"));
            Assert.Equal(0, await loyalty.AvailablePointsAsync("expiry-customer"));
            Assert.Equal(0, await loyalty.TotalAvailablePointsAsync());
            Assert.Empty(await loyalty.EntriesAsync("expiry-customer"));
            Assert.Equal(0, await loyalty.EarnedPointsAsync("expiry-customer", now.AddDays(-1)));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => promotions.SaveAsync(null!));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => coupons.SaveAsync(null!));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => coupons.ReserveAsync(coupon, "ORD-NEW", "session-new", null,
                actor.Id, "shift", "expiry-new-coupon", now, TimeSpan.FromMinutes(15)));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => loyalty.ReserveRedemptionAsync("expiry-customer", "ORD-NEW", 1,
                policy, actor, "shift", "expiry-new-loyalty", now));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => loyalty.EarnAsync("expiry-customer", "ORD-NEW", 1_000m,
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
