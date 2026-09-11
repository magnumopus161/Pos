using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class RoleAuthorizationTests
{
    [Fact]
    public async Task Login_materializes_permissions_from_assigned_role_only()
    {
        var context = await Context.CreateAsync();
        var roleResult = await context.Roles.SaveAsync(null, "Quản lý ca", "Theo dõi đơn hàng", true,
            new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.ReportsOrders });
        Assert.True(roleResult.Success, roleResult.Error);
        var role = Assert.Single(await context.Roles.AllAsync(), x => x.Name == "Quản lý ca");

        var userResult = await context.Users.SaveAsync(null, "Quản lý A", "manager", "manager-password", role.Id, true);
        Assert.True(userResult.Success, userResult.Error);
        var storedUser = Assert.Single(await context.Users.AllAsync(), x => x.Username == "manager");
        Assert.Equal(role.Claims, storedUser.Permissions);

        context.Auth.Logout();
        Assert.True((await context.Auth.LoginAsync("manager", "manager-password")).Success);
        Assert.True(context.Auth.HasPermission(PosPermission.SalesAccess));
        Assert.True(context.Auth.HasPermission(PosPermission.ReportsOrders));
        Assert.False(context.Auth.HasPermission(PosPermission.ReportsHistory));
        Assert.Contains(context.Auth.Principal.Claims, x => x.Type == "permission" && x.Value == "Sales.Access");
        Assert.Contains(context.Auth.Principal.Claims, x => x.Type == "permission" && x.Value == "Reports.Orders");
        Assert.Equal(role.Id, context.Auth.Principal.FindFirst("role_id")?.Value);
    }

    [Fact]
    public async Task Permission_migration_grants_new_claim_to_previously_full_administrator()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-permission-migration-{Guid.NewGuid():N}.db3");
        try
        {
            var originalStore = new SqliteUserStore(path);
            var originalAuth = new AuthSession(originalStore, new MemoryWorkSessions(), new Pbkdf2PasswordHasher());
            Assert.True((await originalAuth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);

            var connection = new SQLiteAsyncConnection(path,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            await connection.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?",
                AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(PosPermission.CashDrawerOpen));
            await connection.ExecuteAsync("DELETE FROM authentication_migrations WHERE Id = ?",
                "20260905-add-cash-drawer-open");

            var migratedStore = new SqliteUserStore(path);
            Assert.Equal(1, await migratedStore.CountAsync());
            var administrator = Assert.Single(await migratedStore.AllAsync());
            Assert.Contains(PosPermission.CashDrawerOpen, administrator.Permissions);
            Assert.Equal(PermissionClaimCatalog.EveryPermission, administrator.Permissions);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Permission_migration_grants_receipt_invoice_claims_to_previously_full_administrator()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-receipt-permission-migration-{Guid.NewGuid():N}.db3");
        try
        {
            var originalStore = new SqliteUserStore(path);
            var originalAuth = new AuthSession(originalStore, new MemoryWorkSessions(), new Pbkdf2PasswordHasher());
            Assert.True((await originalAuth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);

            var connection = new SQLiteAsyncConnection(path,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            foreach (var permission in new[] { PosPermission.ReceiptsReprint, PosPermission.InvoicesIssue, PosPermission.InvoicesManage })
            {
                await connection.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?",
                    AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(permission));
            }
            await connection.ExecuteAsync("DELETE FROM authentication_migrations WHERE Id = ?",
                "20260905-add-receipt-invoice-permissions");

            var migratedStore = new SqliteUserStore(path);
            Assert.Equal(1, await migratedStore.CountAsync());
            var administrator = Assert.Single(await migratedStore.AllAsync());
            Assert.Contains(PosPermission.ReceiptsReprint, administrator.Permissions);
            Assert.Contains(PosPermission.InvoicesIssue, administrator.Permissions);
            Assert.Contains(PosPermission.InvoicesManage, administrator.Permissions);
            Assert.Equal(PermissionClaimCatalog.EveryPermission, administrator.Permissions);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Permission_migration_grants_discount_loyalty_claims_to_previously_full_administrator()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-discount-permission-migration-{Guid.NewGuid():N}.db3");
        try
        {
            var originalStore = new SqliteUserStore(path);
            var originalAuth = new AuthSession(originalStore, new MemoryWorkSessions(), new Pbkdf2PasswordHasher());
            Assert.True((await originalAuth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);

            var connection = new SQLiteAsyncConnection(path,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            foreach (var permission in new[] { PosPermission.DiscountApply, PosPermission.DiscountOverrideLimit, PosPermission.PromotionsManage, PosPermission.CustomersLookup, PosPermission.LoyaltyRedeem })
            {
                await connection.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?",
                    AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(permission));
            }
            await connection.ExecuteAsync("DELETE FROM authentication_migrations WHERE Id = ?",
                "20260906-add-discount-loyalty-permissions");

            var migratedStore = new SqliteUserStore(path);
            Assert.Equal(1, await migratedStore.CountAsync());
            var administrator = Assert.Single(await migratedStore.AllAsync());
            Assert.Contains(PosPermission.DiscountApply, administrator.Permissions);
            Assert.Contains(PosPermission.DiscountOverrideLimit, administrator.Permissions);
            Assert.Contains(PosPermission.PromotionsManage, administrator.Permissions);
            Assert.Contains(PosPermission.CustomersLookup, administrator.Permissions);
            Assert.Contains(PosPermission.LoyaltyRedeem, administrator.Permissions);
            Assert.Equal(PermissionClaimCatalog.EveryPermission, administrator.Permissions);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Permission_migration_grants_pricing_claims_to_previously_full_administrator()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-pricing-permission-migration-{Guid.NewGuid():N}.db3");
        try
        {
            var originalStore = new SqliteUserStore(path);
            var originalAuth = new AuthSession(originalStore, new MemoryWorkSessions(), new Pbkdf2PasswordHasher());
            Assert.True((await originalAuth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);

            var connection = new SQLiteAsyncConnection(path,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            foreach (var permission in new[] { PosPermission.PricingManage, PosPermission.PriceOverride })
            {
                await connection.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?",
                    AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(permission));
            }
            await connection.ExecuteAsync("DELETE FROM authentication_migrations WHERE Id = ?",
                "20260908-add-pricing-permissions");

            var migratedStore = new SqliteUserStore(path);
            Assert.Equal(1, await migratedStore.CountAsync());
            var administrator = Assert.Single(await migratedStore.AllAsync());
            Assert.Contains(PosPermission.PricingManage, administrator.Permissions);
            Assert.Contains(PosPermission.PriceOverride, administrator.Permissions);
            Assert.Equal(PermissionClaimCatalog.EveryPermission, administrator.Permissions);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Permission_migration_grants_data_import_to_previously_full_administrator()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-import-permission-migration-{Guid.NewGuid():N}.db3");
        try
        {
            var originalStore = new SqliteUserStore(path);
            var originalAuth = new AuthSession(originalStore, new MemoryWorkSessions(), new Pbkdf2PasswordHasher());
            Assert.True((await originalAuth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);

            var connection = new SQLiteAsyncConnection(path,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            await connection.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?",
                AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(PosPermission.DataImportManage));
            await connection.ExecuteAsync("DELETE FROM authentication_migrations WHERE Id = ?",
                "20260908-add-data-import-permission");

            var migratedStore = new SqliteUserStore(path);
            Assert.Equal(1, await migratedStore.CountAsync());
            var administrator = Assert.Single(await migratedStore.AllAsync());
            Assert.Contains(PosPermission.DataImportManage, administrator.Permissions);
            Assert.Equal(PermissionClaimCatalog.EveryPermission, administrator.Permissions);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Permission_migration_grants_workforce_claims_to_existing_administrator()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-workforce-permission-migration-{Guid.NewGuid():N}.db3");
        try
        {
            var originalStore = new SqliteUserStore(path);
            var originalAuth = new AuthSession(originalStore, new MemoryWorkSessions(), new Pbkdf2PasswordHasher());
            Assert.True((await originalAuth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
            var claims = new[] { PosPermission.AttendanceClock, PosPermission.AttendanceView, PosPermission.AttendanceManage, PosPermission.ScheduleManage, PosPermission.WorkforceExport };
            var connection = new SQLiteAsyncConnection(path, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            foreach (var permission in claims)
                await connection.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?", AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(permission));
            await connection.ExecuteAsync("DELETE FROM authentication_migrations WHERE Id IN (?, ?)", "20260909-add-attendance-clock-permission", "20260909-add-workforce-manager-permissions");

            var migratedStore = new SqliteUserStore(path);
            Assert.Equal(1, await migratedStore.CountAsync());
            var administrator = Assert.Single(await migratedStore.AllAsync());
            foreach (var permission in claims) Assert.Contains(permission, administrator.Permissions);
            Assert.Equal(PermissionClaimCatalog.EveryPermission, administrator.Permissions);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Permission_migration_repairs_seed_administrator_when_marker_already_exists()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-admin-repair-{Guid.NewGuid():N}.db3");
        try
        {
            var originalStore = new SqliteUserStore(path);
            var originalAuth = new AuthSession(originalStore, new MemoryWorkSessions(), new Pbkdf2PasswordHasher());
            Assert.True((await originalAuth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);

            var connection = new SQLiteAsyncConnection(path,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            foreach (var permission in new[] { PosPermission.DiscountApply, PosPermission.DiscountOverrideLimit, PosPermission.PromotionsManage, PosPermission.CustomersLookup, PosPermission.LoyaltyRedeem })
            {
                await connection.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?",
                    AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(permission));
            }
            await connection.ExecuteAsync("INSERT OR REPLACE INTO authentication_migrations (Id, AppliedAt) VALUES (?, ?)",
                "20260906-add-discount-loyalty-permissions", DateTimeOffset.Now.ToString("O"));

            var migratedStore = new SqliteUserStore(path);
            var administrator = Assert.Single(await migratedStore.AllAsync());

            Assert.Equal(PermissionClaimCatalog.EveryPermission, administrator.Permissions);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Editing_current_account_refreshes_display_identity_without_relogin()
    {
        var context = await Context.CreateAsync();
        var current = context.Auth.User!;
        var changed = 0;
        context.Auth.Changed += () => changed++;

        var result = await context.Users.SaveAsync(current.Id, "Quản trị đã đổi", current.Username, null, current.RoleId, true);

        Assert.True(result.Success, result.Error);
        Assert.Equal("Quản trị đã đổi", context.Auth.User!.DisplayName);
        Assert.Equal("Quản trị đã đổi", context.Auth.Principal.Identity!.Name);
        Assert.Equal(1, changed);
        Assert.True(context.Auth.HasPermission(PosPermission.UsersManage));
    }

    [Fact]
    public async Task Role_requires_a_permission_and_enforces_name_length()
    {
        var context = await Context.CreateAsync();

        var empty = await context.Roles.SaveAsync(null, "Không quyền", "", true, new HashSet<PosPermission>());
        var tooLong = await context.Roles.SaveAsync(null, new string('R', AccessPolicy.MaxRoleNameLength + 1), "", true,
            new HashSet<PosPermission> { PosPermission.ReportsHistory });

        Assert.False(empty.Success);
        Assert.Equal("Vui lòng chọn ít nhất một quyền cho vai trò.", empty.Error);
        Assert.False(tooLong.Success);
        Assert.Contains(AccessPolicy.MaxRoleNameLength.ToString(), tooLong.Error);
        Assert.DoesNotContain(await context.Roles.AllAsync(), role => role.Name == "Không quyền");
    }

    [Fact]
    public async Task Assigned_role_cannot_be_deleted_and_inactive_role_blocks_login()
    {
        var context = await Context.CreateAsync();
        var created = await context.Roles.SaveAsync(null, "Kế toán", "Báo cáo", true,
            new HashSet<PosPermission> { PosPermission.ReportsHistory });
        Assert.True(created.Success, created.Error);
        var role = Assert.Single(await context.Roles.AllAsync(), x => x.Name == "Kế toán");
        Assert.True((await context.Users.SaveAsync(null, "Kế toán A", "accountant", "accountant-password", role.Id, true)).Success);

        var deletion = await context.Roles.DeleteAsync(role.Id);
        Assert.False(deletion.Success);
        Assert.Contains("đang được tài khoản sử dụng", deletion.Error);

        var firstAttempt = await context.Roles.SaveAsync(role.Id, role.Name, role.Description, false, role.Claims);
        Assert.False(firstAttempt.Success);
        Assert.Contains("xác nhận", firstAttempt.Error);
        Assert.True((await context.Roles.SaveAsync(role.Id, role.Name, role.Description, false, role.Claims, true)).Success);

        context.Auth.Logout();
        var login = await context.Auth.LoginAsync("accountant", "accountant-password");
        Assert.False(login.Success);
        Assert.Equal(AuthSession.InactiveLoginFailure, login.Error);
    }

    [Fact]
    public async Task Online_order_permission_migration_restores_only_eligible_administrator_roles()
    {
        var path = Path.Combine(Path.GetTempPath(), $"pos-online-permission-{Guid.NewGuid():N}.db3");
        try
        {
            var original = new SqliteUserStore(path);
            var auth = new AuthSession(original, new MemoryWorkSessions(), new Pbkdf2PasswordHasher());
            Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
            var connection = new SQLiteAsyncConnection(path, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            await connection.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?",
                AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(PosPermission.OnlineOrdersManage));
            await connection.ExecuteAsync("DELETE FROM authentication_migrations WHERE Id = ?", "20260909-add-online-orders-permission");

            var migrated = new SqliteUserStore(path);
            var administrator = Assert.Single(await migrated.AllAsync());
            Assert.Contains(PosPermission.OnlineOrdersManage, administrator.Permissions);
            Assert.Equal(PermissionClaimCatalog.EveryPermission, administrator.Permissions);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Final_full_administrator_role_cannot_lose_a_known_claim()
    {
        var context = await Context.CreateAsync();
        var administrator = Assert.Single(await context.Roles.AllAsync(), x => x.Id == AccessPolicy.AdministratorRoleId);
        var reduced = administrator.Claims.Where(x => x != PosPermission.ReportsHistory).ToHashSet();

        var firstAttempt = await context.Roles.SaveAsync(administrator.Id, administrator.Name, administrator.Description, true, reduced);
        Assert.False(firstAttempt.Success);
        var confirmed = await context.Roles.SaveAsync(administrator.Id, administrator.Name, administrator.Description, true, reduced, true);
        Assert.False(confirmed.Success);
        Assert.Contains("ít nhất một quản trị viên đầy đủ", confirmed.Error);

        var stored = Assert.Single(await context.Roles.AllAsync(), x => x.Id == administrator.Id);
        Assert.Contains(PosPermission.ReportsHistory, stored.Claims);
    }

    private sealed class Context : IDisposable
    {
        private readonly string path;
        public AuthSession Auth { get; }
        public UserAdministration Users { get; }
        public RoleAdministration Roles { get; }

        private Context(string path, AuthSession auth, UserAdministration users, RoleAdministration roles)
        { this.path = path; Auth = auth; Users = users; Roles = roles; }

        public static async Task<Context> CreateAsync()
        {
            var path = Path.Combine(Path.GetTempPath(), $"pos-roles-{Guid.NewGuid():N}.db3");
            var identities = new SqliteUserStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var auth = new AuthSession(identities, new MemoryWorkSessions(), hasher);
            Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
            Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
            var users = new UserAdministration(identities, identities, hasher, auth);
            var roles = new RoleAdministration(identities, auth);
            return new(path, auth, users, roles);
        }

        public void Dispose() { try { File.Delete(path); } catch { } }
    }

    private sealed class MemoryWorkSessions : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
    }
}
