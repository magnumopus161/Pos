using System.Security.Cryptography;
using Pos.Core;
using Pos.Data;
using SQLite;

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
    public async Task Setup_rejects_missing_identity_but_accepts_any_non_empty_password()
    {
        var users = new MemoryUsers();
        var auth = Session(users);

        Assert.False((await auth.SetupAdministratorAsync("", "admin", "admin-password")).Success);
        Assert.False((await auth.SetupAdministratorAsync("Quản trị", "ad", "admin-password")).Success);
        Assert.Empty(await users.AllAsync());

        Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "1")).Success);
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
    public async Task Login_distinguishes_inactive_account_only_after_valid_credentials()
    {
        var users = new MemoryUsers();
        var auth = Session(users);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");
        var admin = Assert.Single(await users.AllAsync());
        await users.SaveAsync(admin with { IsActive = false });

        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("missing", "admin-password")).Error);
        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("admin", "wrong-password")).Error);
        Assert.Equal(AuthSession.InactiveLoginFailure, (await auth.LoginAsync("admin", "admin-password")).Error);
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
    public async Task Concurrent_shift_open_and_restart_retry_preserve_account_permissions_and_only_opening_cash()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-shift-idempotency-" + Guid.NewGuid().ToString("N") + ".db3");
        try
        {
            var users = new SqliteUserStore(path);
            var shifts = new SqliteWorkSessionStore(path);
            var hasher = new Pbkdf2PasswordHasher();
            var auth = new AuthSession(users, shifts, hasher);
            Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "1")).Success);
            Assert.True((await auth.LoginAsync("admin", "1")).Success);
            var accountId = auth.User!.Id;
            var permissions = auth.User.Permissions.ToHashSet();

            var results = await Task.WhenAll(
                auth.OpenShiftAsync(WorkShift.Morning, 1_000_000),
                auth.OpenShiftAsync(WorkShift.Morning, 1_000_000));

            Assert.All(results, result => Assert.True(result.Success));
            Assert.Equal(accountId, auth.WorkSession!.UserId);
            Assert.Equal("Quản trị", auth.WorkSession.DisplayName);
            Assert.True(permissions.SetEquals(auth.User.Permissions));
            Assert.True(auth.HasPermission(PosPermission.SettingsManage));
            Assert.True(auth.HasPermission(PosPermission.UsersManage));

            var restarted = new AuthSession(new SqliteUserStore(path), new SqliteWorkSessionStore(path), hasher);
            Assert.True((await restarted.LoginAsync("admin", "1")).Success);
            Assert.Equal(accountId, restarted.User!.Id);
            Assert.Equal(auth.WorkSession.Id, restarted.WorkSession!.Id);
            Assert.True(permissions.SetEquals(restarted.User.Permissions));
            Assert.True((await restarted.OpenShiftAsync(WorkShift.Morning, 1_000_000)).Success);

            var workSessions = await shifts.ByBusinessDateAsync(auth.WorkSession.BusinessDate);
            var savedSession = Assert.Single(workSessions);
            Assert.Equal(accountId, savedSession.UserId);
            Assert.Equal(auth.WorkSession.Id, savedSession.Id);

            var cashMovements = await new SqliteCashLedgerStore(path).BySessionAsync(savedSession.Id);
            var openingCash = Assert.Single(cashMovements);
            Assert.Equal(CashMovementType.OpeningCash, openingCash.Type);
            Assert.Equal(1_000_000m, openingCash.Amount);
            Assert.Equal(accountId, openingCash.ActorId);
            Assert.Equal(savedSession.Id, openingCash.WorkSessionId);

            var orders = new SqliteOrderStore(path);
            Assert.Empty(await orders.ByDateAsync(savedSession.BusinessDate));
            Assert.Equal(0, await orders.CountByDateAsync(savedSession.BusinessDate));
        }
        finally
        {
            try { File.Delete(path); } catch { }
            try { File.Delete(path + "-shm"); } catch { }
            try { File.Delete(path + "-wal"); } catch { }
        }
    }

    [Fact]
    public async Task Configured_shift_opening_persists_an_immutable_template_snapshot()
    {
        var users = new MemoryUsers();
        var shifts = new MemoryShifts();
        var auth = Session(users, shifts);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");
        await auth.LoginAsync("admin", "admin-password");
        var template = new WorkShiftTemplate("lunch-id", WorkShift.Morning, "lunch", "Ca trưa",
            new TimeOnly(10, 0), new TimeOnly(14, 0), Note: "Ca tùy chỉnh");

        Assert.True((await auth.OpenShiftAsync(template, 250_000, new DateOnly(2026, 9, 7))).Success);
        var saved = Assert.Single(shifts.Values);

        Assert.Equal("lunch-id", saved.ShiftTemplateId);
        Assert.Equal("lunch", saved.ShiftCode);
        Assert.Equal("Ca trưa", saved.ShiftDisplayName);
        Assert.Equal(new TimeOnly(10, 0), saved.ShiftStartsAt);
        Assert.Equal(new TimeOnly(14, 0), saved.ShiftEndsAt);
        Assert.Equal(new DateOnly(2026, 9, 7), saved.BusinessDate);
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
            new DateOnly(2026, 9, 5), WorkShift.Afternoon, 1_250_000, openedAt)
        {
            ShiftTemplateId = "lunch-id", ShiftCode = "lunch", ShiftName = "Ca trưa",
            ShiftStartsAt = new TimeOnly(10, 0), ShiftEndsAt = new TimeOnly(14, 0)
        });
        await store.SaveAsync(new WorkSession("shift-2", "user-2", "Thu ngân B", UserRole.Cashier,
            new DateOnly(2026, 9, 6), WorkShift.Morning, 500_000, openedAt.AddDays(1)));

        var reports = await store.ByBusinessDateAsync(new DateOnly(2026, 9, 5));
        var restored = await store.FindAsync("shift-1");

        var report = Assert.Single(reports);
        Assert.Equal("shift-1", report.Id);
        Assert.Equal("Thu ngân A", report.DisplayName);
        Assert.Equal(WorkShift.Afternoon, report.Shift);
        Assert.Equal(1_250_000, report.OpeningCash);
        Assert.Equal(openedAt, report.OpenedAt);
        Assert.Equal("lunch-id", report.ShiftTemplateId);
        Assert.Equal("Ca trưa", report.ShiftDisplayName);
        Assert.Equal(new TimeOnly(10, 0), restored!.ShiftStartsAt);
        Assert.Equal("Ca trưa", restored.ShiftDisplayName);
    }

    [Fact]
    public async Task Renaming_configured_shift_does_not_change_persisted_session_snapshot()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-shift-snapshot-" + Guid.NewGuid().ToString("N") + ".db3");
        var settings = new SqliteSettingsStore(path);
        var sessions = new SqliteWorkSessionStore(path);
        var original = new WorkShiftTemplate("lunch", WorkShift.Morning, "lunch", "Ca trưa",
            new TimeOnly(10, 0), new TimeOnly(14, 0));
        await settings.SetWorkShiftTemplatesAsync([original]);
        await sessions.SaveAsync(new WorkSession("session", "user", "Thu ngân", UserRole.Cashier,
            new DateOnly(2026, 9, 7), original.Shift, 0, DateTimeOffset.Now)
        {
            ShiftTemplateId = original.Id, ShiftCode = original.Code, ShiftName = original.Name,
            ShiftStartsAt = original.StartsAt, ShiftEndsAt = original.EndsAt
        });

        await settings.SetWorkShiftTemplatesAsync([original with { Name = "Ca trưa mới", StartsAt = new TimeOnly(9, 0) }]);
        var restored = await sessions.FindAsync("session");

        Assert.Equal("Ca trưa", restored!.ShiftDisplayName);
        Assert.Equal(new TimeOnly(10, 0), restored.ShiftStartsAt);
    }

    [Fact]
    public async Task Legacy_work_session_rows_remain_readable_after_snapshot_columns_are_added()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-legacy-shift-" + Guid.NewGuid().ToString("N") + ".db3");
        using (var db = new SQLiteConnection(path))
        {
            db.Execute("CREATE TABLE work_sessions (Id TEXT PRIMARY KEY, UserId TEXT, DisplayName TEXT, Role INTEGER, RoleId TEXT, RoleName TEXT, BusinessDate TEXT, Shift INTEGER, OpeningCash INTEGER, OpenedAt TEXT, Status INTEGER, ClosedAt TEXT, ClosedByUserId TEXT)");
            db.Execute("INSERT INTO work_sessions VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)",
                "legacy", "user", "Thu ngân cũ", 0, "cashier", "Thu ngân", "2026-09-05", (int)WorkShift.Afternoon,
                100_000L, "2026-09-05T08:00:00+07:00", (int)WorkSessionStatus.Open, null, "");
        }

        var restored = await new SqliteWorkSessionStore(path).FindAsync("legacy");

        Assert.NotNull(restored);
        Assert.Equal("Ca chiều", restored.ShiftDisplayName);
        Assert.Equal(string.Empty, restored.ShiftTemplateId);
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
