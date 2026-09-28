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
            var access = new SubscriptionWriteAccess(_ => Task.FromResult(status));
            var pricing = new SubscriptionPricingStore(new SqlitePricingStore(path), access);
            var promotions = new SubscriptionPromotionStore(new SqlitePromotionStore(path), access);
            var coupons = new SubscriptionCouponStore(new SqliteCouponStore(path), access);
            var loyalty = new SubscriptionLoyaltyStore(new SqliteLoyaltyLedger(path), access);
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
            Assert.Null(await coupons.FindActiveByCodeAsync("CODE"));

            status = status with { LicensedModules = SubscriptionPlans.ProFnb.Modules };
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
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => kitchen.SaveStationAsync(station));
            license = license with { State = LicenseState.Expired };
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => tables.ArchiveAreaAsync(area.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => customers.ArchiveAsync(customer.Id));
            Assert.False(Assert.Single(await rawTables.AreasAsync()).IsArchived);
            Assert.Equal(CustomerStatus.Active, Assert.Single(await rawCustomers.AllAsync()).Status);
        }
        finally { try { File.Delete(path); } catch { } }
    }
}
