using Pos.Data;

namespace Pos.Core.Tests;

public sealed class LanSessionRegistryTests
{
    [Fact]
    public async Task Sessions_are_per_user_and_recheck_permissions_deactivation_and_open_shift()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-auth-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("manager", "manager", "MANAGER", "manager",
                UserRole.Administrator, hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            await users.SaveAsync(new UserAccount("cashier", "cashier", "CASHIER", "cashier", UserRole.Cashier,
                hasher.Hash("password"), AccessPolicy.CashierDefaults, true, now, now));
            var sessions = new LanSessionRegistry(users, shifts, hasher);
            var cashierToken = Assert.IsType<string>(await sessions.LoginAsync("cashier", "password"));
            var managerToken = Assert.IsType<string>(await sessions.LoginAsync("manager", "password"));
            Assert.NotEqual(cashierToken, managerToken);
            Assert.Null(await sessions.LoginAsync("cashier", "wrong"));
            var preShift = Assert.IsType<LanSessionSnapshot>(await sessions.CurrentAsync(cashierToken));
            Assert.Equal("cashier", preShift.UserId);
            Assert.Equal(AccessPolicy.CashierRoleId, preShift.RoleId);
            Assert.Contains(PosPermission.SalesAccess, preShift.Permissions);
            Assert.False(preShift.HasOpenShift);
            Assert.Null(preShift.WorkSessionId);
            Assert.Null(await sessions.AuthorizeAsync(cashierToken, PosPermission.SalesAccess)); // no shift
            await shifts.SaveAsync(new WorkSession("shift", "cashier", "cashier", UserRole.Cashier,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now));
            var actor = await sessions.AuthorizeAsync(cashierToken, PosPermission.SalesAccess);
            Assert.Equal("cashier", actor?.UserId);
            Assert.Equal("shift", actor?.WorkSessionId);
            var active = Assert.IsType<LanSessionSnapshot>(await sessions.CurrentAsync(cashierToken));
            Assert.True(active.HasOpenShift);
            Assert.Equal("shift", active.WorkSessionId);
            Assert.Equal("manager", (await sessions.AuthorizeAsync(managerToken, PosPermission.ReportsHistory, false))?.UserId);
            Assert.Null(await sessions.AuthorizeAsync(cashierToken, PosPermission.ReportsHistory));
            var cashier = (await ((IUserStore)users).FindByIdAsync("cashier"))!;
            await users.SaveAsync(cashier with { IsActive = false });
            Assert.Null(await sessions.CurrentAsync(cashierToken));
            Assert.Null(await sessions.AuthorizeAsync(cashierToken, PosPermission.SalesAccess));
            sessions.Revoke(managerToken);
            Assert.Null(await sessions.AuthorizeAsync(managerToken, PosPermission.ReportsHistory, false));
        }
        finally { TryDelete(path); }
    }

    [Fact]
    public async Task Invalid_token_and_expired_session_fail_closed_without_reusing_server_identity()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-lan-auth-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            var users = new SqliteUserStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var now = DateTimeOffset.UtcNow;
            Assert.True(await users.TryCreateFirstAsync(new UserAccount("admin", "admin", "ADMIN", "Admin", UserRole.Administrator,
                hasher.Hash("password"), PermissionClaimCatalog.EveryPermission, true, now, now)));
            var sessions = new LanSessionRegistry(users, new SqliteWorkSessionStore(path), hasher, utcNow: () => now);
            var token = Assert.IsType<string>(await sessions.LoginAsync("admin", "password"));
            Assert.Null(await sessions.AuthorizeAsync("not-a-token", PosPermission.SettingsManage, false));
            Assert.Null(await sessions.AuthorizeAsync(token + "x", PosPermission.SettingsManage, false));
            Assert.Equal("admin", (await sessions.AuthorizeAsync(token, PosPermission.SettingsManage, false))?.UserId);
            var admin = (await ((IUserStore)users).FindByIdAsync("admin"))!;
            await users.SaveAsync(admin with { PasswordHash = hasher.Hash("new-password") });
            Assert.Null(await sessions.AuthorizeAsync(token, PosPermission.SettingsManage, false));
            Assert.Null(await sessions.LoginAsync("admin", "password"));
            var renewed = Assert.IsType<string>(await sessions.LoginAsync("admin", "new-password"));
            var restarted = new LanSessionRegistry(users, new SqliteWorkSessionStore(path), hasher, utcNow: () => now);
            Assert.Null(await restarted.AuthorizeAsync(renewed, PosPermission.SettingsManage, false));
            now = now.AddMinutes(30);
            Assert.Null(await sessions.AuthorizeAsync(renewed, PosPermission.SettingsManage, false));
            Assert.Null(await sessions.AuthorizeAsync(renewed, PosPermission.SettingsManage, false));
        }
        finally { TryDelete(path); }
    }

    private static void TryDelete(string path)
    {
        // sqlite-net keeps pooled connections alive briefly on Windows.
        try { File.Delete(path); }
        catch (IOException) { }
    }
}
