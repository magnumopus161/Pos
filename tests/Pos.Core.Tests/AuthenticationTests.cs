using System.Security.Cryptography;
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
    public void Pbkdf2_marks_lower_iteration_hashes_for_upgrade_after_verification()
    {
        var hasher = new Pbkdf2PasswordHasher();
        var salt = RandomNumberGenerator.GetBytes(16);
        var hash = Rfc2898DeriveBytes.Pbkdf2("mat-khau-bi-mat", salt, 100_000, HashAlgorithmName.SHA256, 32);
        var oldPayload = $"pbkdf2-sha256$100000${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}";

        Assert.True(hasher.Verify("mat-khau-bi-mat", oldPayload));
        Assert.True(hasher.NeedsRehash(oldPayload));
        Assert.False(hasher.NeedsRehash(hasher.Hash("mat-khau-bi-mat")));
    }

    [Fact]
    public async Task First_account_is_full_administrator()
    {
        var users = new MemoryUsers();
        var auth = Session(users);

        var result = await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");

        Assert.True(result.Success);
        var account = Assert.Single(await users.AllAsync());
        Assert.Equal(UserRole.Administrator, account.Role);
        Assert.Equal(Enum.GetValues<PosPermission>().ToHashSet(), account.Permissions);
        Assert.DoesNotContain("admin-password", account.PasswordHash);
    }

    [Fact]
    public async Task Setup_rejects_invalid_and_common_credentials()
    {
        var users = new MemoryUsers();
        var auth = Session(users);

        Assert.False((await auth.SetupAdministratorAsync("", "admin", "admin-password")).Success);
        Assert.False((await auth.SetupAdministratorAsync("Quản trị", "ad", "admin-password")).Success);
        Assert.False((await auth.SetupAdministratorAsync("Quản trị", "admin", "short")).Success);
        Assert.False((await auth.SetupAdministratorAsync("Quản trị", "admin", "12345678")).Success);
        Assert.Empty(await users.AllAsync());
    }

    [Fact]
    public async Task Setup_normalizes_username_and_prevents_second_first_admin()
    {
        var users = new MemoryUsers();
        var auth = Session(users);

        Assert.True((await auth.SetupAdministratorAsync("Quản trị", "  admìn  ", "admin-password")).Success);
        Assert.False((await auth.SetupAdministratorAsync("Quản trị 2", "admin2", "admin-password-2")).Success);

        var account = Assert.Single(await users.AllAsync());
        Assert.Equal("ADMÌN", account.NormalizedUsername);
        Assert.Equal("admìn", account.Username);
    }

    [Fact]
    public async Task Concurrent_first_run_setup_creates_only_one_admin()
    {
        var users = new MemoryUsers();
        var first = Session(users);
        var second = Session(users);

        var results = await Task.WhenAll(
            first.SetupAdministratorAsync("Quản trị 1", "admin1", "admin-password-1"),
            second.SetupAdministratorAsync("Quản trị 2", "admin2", "admin-password-2"));

        Assert.Single(results, result => result.Success);
        Assert.Single(await users.AllAsync());
    }

    [Fact]
    public async Task Login_validates_empty_or_malformed_input_before_lookup()
    {
        var users = new MemoryUsers();
        var auth = Session(users);

        Assert.Equal("Vui lòng nhập tên đăng nhập.", (await auth.LoginAsync("", "admin-password")).Error);
        Assert.Equal("Tên đăng nhập phải có ít nhất 3 ký tự.", (await auth.LoginAsync("ad", "admin-password")).Error);
        Assert.Equal("Vui lòng nhập mật khẩu.", (await auth.LoginAsync("admin", "")).Error);
        Assert.Equal(0, users.FindByUsernameCalls);
    }

    [Fact]
    public async Task Login_uses_generic_failure_for_unknown_bad_password_and_inactive_accounts()
    {
        var users = new MemoryUsers();
        var auth = Session(users);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");
        var admin = Assert.Single(await users.AllAsync());
        await users.SaveAsync(admin with { IsActive = false });

        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("missing", "admin-password")).Error);
        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("admin", "wrong-password")).Error);
        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("admin", "admin-password")).Error);
        Assert.False(auth.IsAuthenticated);
    }

    [Fact]
    public async Task Login_rehashes_outdated_password_payload_after_successful_verification()
    {
        var users = new MemoryUsers();
        var auth = Session(users);
        var now = DateTimeOffset.Now;
        var oldHash = $"old:{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("admin-password"))}";
        await users.SaveAsync(new UserAccount(
            "admin", "admin", "ADMIN", "Quản trị", UserRole.Administrator,
            oldHash, AccessPolicy.Defaults(UserRole.Administrator), true, now, now));

        var result = await auth.LoginAsync("admin", "admin-password");

        Assert.True(result.Success);
        var account = Assert.Single(await users.AllAsync());
        Assert.NotEqual(oldHash, account.PasswordHash);
        Assert.False(account.PasswordHash.StartsWith("old:", StringComparison.Ordinal));
        Assert.DoesNotContain("admin-password", account.PasswordHash);
    }

    [Fact]
    public async Task Login_requires_active_account_and_valid_password()
    {
        var users = new MemoryUsers();
        var auth = Session(users);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");

        Assert.False((await auth.LoginAsync("admin", "wrong")).Success);
        Assert.True((await auth.LoginAsync(" ADMIN ", "admin-password")).Success);
        Assert.True(auth.IsAuthenticated);
        Assert.False(auth.HasOpenShift);
    }

    [Fact]
    public async Task Shift_is_required_and_records_opening_cash()
    {
        var users = new MemoryUsers();
        var shifts = new MemoryShifts();
        var auth = Session(users, shifts);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");
        await auth.LoginAsync("admin", "admin-password");

        Assert.False((await auth.OpenShiftAsync(WorkShift.Morning, -1)).Success);
        Assert.False((await auth.OpenShiftAsync(WorkShift.Morning, AuthSession.MaxOpeningCash + 1)).Success);
        Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 1_000_000)).Success);
        Assert.Equal(1_000_000, auth.WorkSession!.OpeningCash);
        Assert.Single(shifts.Values);
    }

    [Fact]
    public async Task Shift_opening_accepts_documented_maximum_cash_exactly()
    {
        var users = new MemoryUsers();
        var shifts = new MemoryShifts();
        var auth = Session(users, shifts);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");
        await auth.LoginAsync("admin", "admin-password");

        Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, AuthSession.MaxOpeningCash)).Success);
        Assert.Equal(AuthSession.MaxOpeningCash, auth.WorkSession!.OpeningCash);
        var saved = Assert.Single(shifts.Values);
        Assert.Equal(AuthSession.MaxOpeningCash, saved.OpeningCash);
    }

    [Fact]
    public async Task Sqlite_work_session_reports_roundtrip_by_business_date()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-work-sessions-" + Guid.NewGuid().ToString("N") + ".db3");
        var store = new SqliteWorkSessionStore(path);
        var openedAt = new DateTimeOffset(2026, 9, 5, 8, 15, 0, TimeSpan.FromHours(7));
        await store.SaveAsync(new WorkSession("shift-1", "user-1", "Thu ngân A", UserRole.Cashier,
            new DateOnly(2026, 9, 5), WorkShift.Afternoon, 1_250_000, openedAt));
        await store.SaveAsync(new WorkSession("shift-2", "user-2", "Thu ngân B", UserRole.Cashier,
            new DateOnly(2026, 9, 6), WorkShift.Morning, 500_000, openedAt.AddDays(1)));

        var reports = await store.ByBusinessDateAsync(new DateOnly(2026, 9, 5));

        var report = Assert.Single(reports);
        Assert.Equal("shift-1", report.Id);
        Assert.Equal("Thu ngân A", report.DisplayName);
        Assert.Equal(WorkShift.Afternoon, report.Shift);
        Assert.Equal(1_250_000, report.OpeningCash);
        Assert.Equal(openedAt, report.OpenedAt);
    }

    [Fact]
    public async Task Work_session_reports_require_reporting_permission()
    {
        var users = new MemoryUsers();
        var auth = Session(users);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");
        await auth.LoginAsync("admin", "admin-password");
        var inner = new MemoryShiftReports();
        var reports = new AuthorizedWorkSessionReportStore(inner, auth);

        var sessions = await reports.ByBusinessDateAsync(DateOnly.FromDateTime(DateTime.Today));

        Assert.Same(inner.Values, sessions);
        auth.Logout();
        await users.SaveAsync(new UserAccount("cashier", "cashier", "CASHIER", "Thu ngân", UserRole.Cashier,
            new TestHasher().Hash("cashier-password"), AccessPolicy.Defaults(UserRole.Cashier), true, DateTimeOffset.Now, DateTimeOffset.Now));
        await auth.LoginAsync("cashier", "cashier-password");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => reports.ByBusinessDateAsync(DateOnly.FromDateTime(DateTime.Today)));
    }

    [Fact]
    public async Task Cashier_defaults_to_sales_only()
    {
        var users = new MemoryUsers();
        var auth = Session(users);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");
        await auth.LoginAsync("admin", "admin-password");
        await auth.OpenShiftAsync(WorkShift.Morning, 0);
        var now = DateTimeOffset.Now;
        await users.SaveAsync(new UserAccount("cashier", "cashier", "CASHIER", "Thu ngân", UserRole.Cashier,
            new TestHasher().Hash("cashier-password"), AccessPolicy.CashierDefaults, true, now, now));
        auth.Logout();
        await auth.LoginAsync("cashier", "cashier-password");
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
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password) || encodedHash == $"old:{Hash(password)}";
        public bool NeedsRehash(string encodedHash) => encodedHash.StartsWith("old:", StringComparison.Ordinal);
    }

    private sealed class MemoryShifts : IWorkSessionStore
    {
        public List<WorkSession> Values { get; } = [];
        public Task SaveAsync(WorkSession session) { Values.Add(session); return Task.CompletedTask; }
    }

    private sealed class MemoryShiftReports : IWorkSessionReportStore
    {
        public IReadOnlyList<WorkSessionReport> Values { get; } =
        [
            new("shift-1", "admin", "Quản trị", UserRole.Administrator,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 1_000_000, DateTimeOffset.Now)
        ];

        public Task<IReadOnlyList<WorkSessionReport>> ByBusinessDateAsync(DateOnly businessDate) => Task.FromResult(Values);
    }

    private sealed class MemoryUsers : IUserStore
    {
        private readonly List<UserAccount> _values = [];
        public int FindByUsernameCalls { get; private set; }
        public Task<int> CountAsync() => Task.FromResult(_values.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_values);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername)
        {
            FindByUsernameCalls++;
            return Task.FromResult(_values.FirstOrDefault(x => x.NormalizedUsername == normalizedUsername));
        }
        public Task<bool> TryCreateFirstAsync(UserAccount user)
        {
            lock (_values)
            {
                if (_values.Count != 0) return Task.FromResult(false);
                _values.Add(user);
                return Task.FromResult(true);
            }
        }
        public Task SaveAsync(UserAccount user)
        {
            _values.RemoveAll(x => x.Id == user.Id);
            _values.Add(user);
            return Task.CompletedTask;
        }
    }
}
