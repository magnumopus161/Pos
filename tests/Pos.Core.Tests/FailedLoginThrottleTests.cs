using Pos.Core;

namespace Pos.Core.Tests;

public sealed class FailedLoginThrottleTests
{
    [Fact]
    public async Task Repeated_failed_attempts_lock_username_with_generic_error_and_no_extra_lookup()
    {
        var users = new MemoryUsers();
        var throttle = new LocalLoginThrottle(threshold: 2, lockoutDuration: TimeSpan.FromMinutes(1));
        var auth = new AuthSession(users, new MemoryShifts(), new TestHasher(), throttle);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");
        users.FindByUsernameCalls = 0;

        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("admin", "wrong-1")).Error);
        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("admin", "wrong-2")).Error);
        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("admin", "admin-password")).Error);

        Assert.False(auth.IsAuthenticated);
        Assert.Equal(2, users.FindByUsernameCalls);
        Assert.True(throttle.GetState(AccessPolicy.NormalizeUsername("admin")).IsLocked);
    }

    [Fact]
    public async Task Successful_login_resets_failed_attempt_state()
    {
        var users = new MemoryUsers();
        var throttle = new LocalLoginThrottle(threshold: 3, lockoutDuration: TimeSpan.FromMinutes(1));
        var auth = new AuthSession(users, new MemoryShifts(), new TestHasher(), throttle);
        await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password");

        Assert.False((await auth.LoginAsync("admin", "wrong-password")).Success);
        Assert.Equal(1, throttle.GetState(AccessPolicy.NormalizeUsername("admin")).FailedAttempts);

        Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);

        var state = throttle.GetState(AccessPolicy.NormalizeUsername("admin"));
        Assert.False(state.IsLocked);
        Assert.Equal(0, state.FailedAttempts);
    }

    [Fact]
    public void Lockout_expires_without_persisting_password_material()
    {
        var now = new DateTimeOffset(2026, 1, 1, 8, 0, 0, TimeSpan.Zero);
        var throttle = new LocalLoginThrottle(threshold: 1, lockoutDuration: TimeSpan.FromSeconds(30), now: () => now);
        var normalized = AccessPolicy.NormalizeUsername(" admin ");

        throttle.RecordFailure(normalized);
        Assert.True(throttle.GetState(normalized).IsLocked);

        now = now.AddSeconds(31);
        var state = throttle.GetState(normalized);

        Assert.False(state.IsLocked);
        Assert.Equal(0, state.FailedAttempts);
    }

    private sealed class TestHasher : IPasswordHasher
    {
        public string Hash(string password) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(password));
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
        public bool NeedsRehash(string encodedHash) => false;
    }

    private sealed class MemoryShifts : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
    }

    private sealed class MemoryUsers : IUserStore
    {
        private readonly List<UserAccount> _values = [];
        public int FindByUsernameCalls { get; set; }
        public Task<int> CountAsync() => Task.FromResult(_values.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_values);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername)
        {
            FindByUsernameCalls++;
            return Task.FromResult(_values.FirstOrDefault(x => x.NormalizedUsername == normalizedUsername));
        }
        public Task<bool> TryCreateFirstAsync(UserAccount user)
        {
            if (_values.Count != 0) return Task.FromResult(false);
            _values.Add(user);
            return Task.FromResult(true);
        }
        public Task SaveAsync(UserAccount user)
        {
            _values.RemoveAll(x => x.Id == user.Id);
            _values.Add(user);
            return Task.CompletedTask;
        }
    }
}
