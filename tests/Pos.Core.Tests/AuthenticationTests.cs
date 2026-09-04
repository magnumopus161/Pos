using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class AuthenticationTests
{
    [Fact]
    public void Pbkdf2_hash_does_not_store_plaintext_and_verifies_password()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var encoded = hasher.Hash("mat-khau-bi-mat");

        Assert.DoesNotContain("mat-khau-bi-mat", encoded);
        Assert.True(hasher.Verify("mat-khau-bi-mat", encoded));
        Assert.False(hasher.Verify("sai-mat-khau", encoded));
    }

    [Fact]
    public async Task First_account_is_full_administrator()
    {
        var users = new MemoryUsers();
        var auth = Session(users);

        var result = await auth.SetupAdministratorAsync("Quản trị", "admin", "secret1");

        Assert.True(result.Success);
        var account = Assert.Single(await users.AllAsync());
        Assert.Equal(UserRole.Administrator, account.Role);
        Assert.Equal(Enum.GetValues<PosPermission>().ToHashSet(), account.Permissions);
        Assert.DoesNotContain("secret1", account.PasswordHash);
    }

    [Fact]
    public async Task Login_requires_active_account_and_valid_password()
    {
        var users = new MemoryUsers();
        var auth = Session(users);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "secret1");

        Assert.False((await auth.LoginAsync("admin", "wrong")).Success);
        Assert.True((await auth.LoginAsync(" ADMIN ", "secret1")).Success);
        Assert.True(auth.IsAuthenticated);
        Assert.False(auth.HasOpenShift);
    }

    [Fact]
    public async Task Shift_is_required_and_records_opening_cash()
    {
        var users = new MemoryUsers();
        var shifts = new MemoryShifts();
        var auth = Session(users, shifts);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "secret1");
        await auth.LoginAsync("admin", "secret1");

        Assert.False((await auth.OpenShiftAsync(WorkShift.Morning, -1)).Success);
        Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 1_000_000)).Success);
        Assert.Equal(1_000_000, auth.WorkSession!.OpeningCash);
        Assert.Single(shifts.Values);
    }

    [Fact]
    public async Task Cashier_defaults_to_sales_only()
    {
        var users = new MemoryUsers();
        var auth = Session(users);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "secret1");
        await auth.LoginAsync("admin", "secret1");
        await auth.OpenShiftAsync(WorkShift.Morning, 0);
        var admin = new UserAdministration(users, new TestHasher(), auth);

        var result = await admin.SaveAsync(null, "Thu ngân", "cashier", "secret2",
            UserRole.Cashier, AccessPolicy.Defaults(UserRole.Cashier), true);

        Assert.True(result.Success);
        auth.Logout();
        await auth.LoginAsync("cashier", "secret2");
        Assert.True(auth.HasPermission(PosPermission.SalesAccess));
        Assert.True(auth.HasPermission(PosPermission.SalesCheckout));
        Assert.False(auth.HasPermission(PosPermission.ReportsOrders));
        Assert.False(auth.HasPermission(PosPermission.SettingsManage));
    }

    private static AuthSession Session(MemoryUsers users, MemoryShifts? shifts = null) =>
        new(users, shifts ?? new MemoryShifts(), new TestHasher());

    private sealed class TestHasher : IPasswordHasher
    {
        public string Hash(string password) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(password));
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
    }

    private sealed class MemoryShifts : IWorkSessionStore
    {
        public List<WorkSession> Values { get; } = [];
        public Task SaveAsync(WorkSession session) { Values.Add(session); return Task.CompletedTask; }
    }

    private sealed class MemoryUsers : IUserStore
    {
        private readonly List<UserAccount> _values = [];
        public Task<int> CountAsync() => Task.FromResult(_values.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_values);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) =>
            Task.FromResult(_values.FirstOrDefault(x => x.NormalizedUsername == normalizedUsername));
        public Task SaveAsync(UserAccount user)
        {
            _values.RemoveAll(x => x.Id == user.Id);
            _values.Add(user);
            return Task.CompletedTask;
        }
    }
}
