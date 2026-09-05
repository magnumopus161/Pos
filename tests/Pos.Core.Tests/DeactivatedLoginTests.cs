using Pos.Core;

namespace Pos.Core.Tests;

public sealed class DeactivatedLoginTests
{
    [Fact]
    public async Task Inactive_account_with_valid_password_gets_same_generic_failure_and_records_failed_attempt()
    {
        var users = new DeactivatedUserStore(OneUser(active: false));
        var throttle = new CountingThrottle();
        var auth = new AuthSession(users, new DeactivatedWorkSessionStore(), new DeactivatedPasswordHasher(), throttle);

        var result = await auth.LoginAsync("admin", "admin-password");

        Assert.False(result.Success);
        Assert.Equal(AuthSession.GenericLoginFailure, result.Error);
        Assert.False(auth.IsAuthenticated);
        Assert.Equal("ADMIN", throttle.FailedUsernames.Single());
    }

    [Fact]
    public async Task Username_lookup_is_trimmed_unicode_normalized_and_case_insensitive()
    {
        var users = new DeactivatedUserStore(OneUser(active: true));
        var auth = new AuthSession(users, new DeactivatedWorkSessionStore(), new DeactivatedPasswordHasher());

        var result = await auth.LoginAsync("  ａｄｍｉｎ  ", "admin-password");

        Assert.True(result.Success);
        Assert.Equal("ADMIN", users.Lookups.Single());
        Assert.Equal("admin", auth.User?.Username);
    }

    [Fact]
    public async Task Repeated_deactivated_login_attempts_are_locked_without_disclosing_account_state()
    {
        var users = new DeactivatedUserStore(OneUser(active: false));
        var throttle = new LocalLoginThrottle(threshold: 2, lockoutDuration: TimeSpan.FromMinutes(1));
        var auth = new AuthSession(users, new DeactivatedWorkSessionStore(), new DeactivatedPasswordHasher(), throttle);

        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("admin", "admin-password")).Error);
        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("admin", "admin-password")).Error);
        Assert.Equal(AuthSession.GenericLoginFailure, (await auth.LoginAsync("admin", "admin-password")).Error);

        Assert.False(auth.IsAuthenticated);
        Assert.Equal(2, users.Lookups.Count);
        Assert.True(throttle.GetState("ADMIN").IsLocked);
    }

    private static UserAccount OneUser(bool active)
    {
        var now = DateTimeOffset.Now;
        return new UserAccount(
            "admin", "admin", "ADMIN", "Quản trị", UserRole.Administrator,
            new DeactivatedPasswordHasher().Hash("admin-password"), AccessPolicy.Defaults(UserRole.Administrator), active, now, now);
    }

    private sealed class CountingThrottle : ILoginThrottle
    {
        public List<string> FailedUsernames { get; } = [];
        public LoginThrottleState GetState(string normalizedUsername) => new(false, TimeSpan.Zero, FailedUsernames.Count(x => x == normalizedUsername));
        public void RecordFailure(string normalizedUsername) => FailedUsernames.Add(normalizedUsername);
        public void Reset(string normalizedUsername) => FailedUsernames.RemoveAll(x => x == normalizedUsername);
    }

    private sealed class DeactivatedPasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hash:{password}";
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
        public bool NeedsRehash(string encodedHash) => false;
    }

    private sealed class DeactivatedWorkSessionStore : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
    }

    private sealed class DeactivatedUserStore(params UserAccount[] users) : IUserStore
    {
        private readonly List<UserAccount> _values = [.. users];
        public List<string> Lookups { get; } = [];
        public Task<int> CountAsync() => Task.FromResult(_values.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_values);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername)
        {
            Lookups.Add(normalizedUsername);
            return Task.FromResult(_values.FirstOrDefault(user => user.NormalizedUsername == normalizedUsername));
        }
        public Task<bool> TryCreateFirstAsync(UserAccount user)
        {
            if (_values.Count != 0) return Task.FromResult(false);
            _values.Add(user);
            return Task.FromResult(true);
        }
        public Task SaveAsync(UserAccount user)
        {
            _values.RemoveAll(value => value.Id == user.Id);
            _values.Add(user);
            return Task.CompletedTask;
        }
    }
}
