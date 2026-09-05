using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class RoleAuthorizationTests
{
    [Fact]
    public async Task Login_materializes_effective_permission_claims_and_deny_wins()
    {
        var context = await Context.CreateAsync();
        var roleResult = await context.Roles.SaveAsync(null, "Quản lý ca", "Theo dõi đơn hàng", true,
            new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.ReportsOrders });
        Assert.True(roleResult.Success, roleResult.Error);
        var role = Assert.Single(await context.Roles.AllAsync(), x => x.Name == "Quản lý ca");

        var userResult = await context.Users.SaveAsync(null, "Quản lý A", "manager", "manager-password", role.Id,
            new HashSet<PosPermission> { PosPermission.ReportsHistory },
            new HashSet<PosPermission> { PosPermission.ReportsOrders }, true);
        Assert.True(userResult.Success, userResult.Error);
        var storedUser = Assert.Single(await context.Users.AllAsync(), x => x.Username == "manager");
        Assert.Contains(PosPermission.ReportsHistory, storedUser.AllowedClaims);

        context.Auth.Logout();
        Assert.True((await context.Auth.LoginAsync("manager", "manager-password")).Success);
        Assert.True(context.Auth.HasPermission(PosPermission.SalesAccess));
        Assert.True(context.Auth.HasPermission(PosPermission.ReportsHistory));
        Assert.False(context.Auth.HasPermission(PosPermission.ReportsOrders));
        Assert.Contains(context.Auth.Principal.Claims, x => x.Type == "permission" && x.Value == "Sales.Access");
        Assert.DoesNotContain(context.Auth.Principal.Claims, x => x.Type == "permission" && x.Value == "Reports.Orders");
        Assert.Equal(role.Id, context.Auth.Principal.FindFirst("role_id")?.Value);
    }

    [Fact]
    public async Task Assigned_role_cannot_be_deleted_and_inactive_role_blocks_login()
    {
        var context = await Context.CreateAsync();
        var created = await context.Roles.SaveAsync(null, "Kế toán", "Báo cáo", true,
            new HashSet<PosPermission> { PosPermission.ReportsHistory });
        Assert.True(created.Success, created.Error);
        var role = Assert.Single(await context.Roles.AllAsync(), x => x.Name == "Kế toán");
        Assert.True((await context.Users.SaveAsync(null, "Kế toán A", "accountant", "accountant-password", role.Id, new HashSet<PosPermission>(), new HashSet<PosPermission>(), true)).Success);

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
        Assert.Equal(AuthSession.GenericLoginFailure, login.Error);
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
