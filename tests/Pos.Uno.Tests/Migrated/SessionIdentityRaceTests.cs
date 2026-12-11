using System.Text.Json;
using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// Work that started for one actor must never write into the session of whoever is signed in when it
/// finishes. Each case pauses the async store call, changes identity, then releases the old work.
/// </summary>
public sealed class SessionIdentityRaceTests
{
    private const string Password = "secret-password";

    [Fact]
    public async Task Refresh_that_finishes_after_logout_is_discarded_instead_of_throwing()
    {
        var h = await Harness.SignInAsync("alice");
        h.Users.FindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = h.Users.FindGate;
        var refresh = h.Auth.RefreshAsync();

        h.Auth.Logout();
        gate.SetResult(h.Users.Items.Single(x => x.Username == "alice"));
        await refresh;

        Assert.False(h.Auth.IsAuthenticated);
        Assert.Null(h.Auth.User);
        Assert.False(h.Auth.HasPermission(PosPermission.SalesAccess));
    }

    [Fact]
    public async Task Refresh_of_the_previous_actor_cannot_rewrite_the_new_actor_identity()
    {
        var h = await Harness.SignInAsync("alice");
        h.Users.FindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = h.Users.FindGate;
        var refresh = h.Auth.RefreshAsync();

        h.Auth.Logout();
        Assert.True((await h.Auth.LoginAsync("bob", Password)).Success);
        var renamedAlice = h.Users.Items.Single(x => x.Username == "alice") with { DisplayName = "Alice renamed", RoleName = "Renamed role" };
        gate.SetResult(renamedAlice);
        await refresh;

        Assert.Equal("bob", h.Auth.User?.Username);
        Assert.Equal("Bob", h.Auth.User?.DisplayName);
        Assert.NotEqual("Renamed role", h.Auth.User?.RoleName);
        Assert.Contains(h.Auth.Principal.Claims, claim => claim.Type == "account_id" && claim.Value == h.Users.Items.Single(x => x.Username == "bob").Id);
    }

    [Fact]
    public async Task Deactivated_previous_actor_refresh_cannot_log_out_the_new_actor()
    {
        var h = await Harness.SignInAsync("alice");
        h.Users.FindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = h.Users.FindGate;
        var refresh = h.Auth.RefreshAsync();

        h.Auth.Logout();
        Assert.True((await h.Auth.LoginAsync("bob", Password)).Success);
        gate.SetResult(h.Users.Items.Single(x => x.Username == "alice") with { IsActive = false });
        await refresh;

        Assert.True(h.Auth.IsAuthenticated);
        Assert.Equal("bob", h.Auth.User?.Username);
    }

    [Fact]
    public async Task Unchanged_refresh_preserves_the_session_actor_instance_without_identity_notifications()
    {
        var h = await Harness.SignInAsync("alice");
        var signedInActor = h.Auth.User;
        var changed = 0;
        h.Auth.Changed += () => changed++;

        await h.Auth.RefreshAsync();

        Assert.Same(signedInActor, h.Auth.User);
        Assert.Equal(0, changed);
    }

    [Fact]
    public async Task Current_actor_refresh_still_applies_renames_and_logs_out_when_deactivated()
    {
        var h = await Harness.SignInAsync("alice");
        h.Users.FindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = h.Users.FindGate;
        var refresh = h.Auth.RefreshAsync();
        gate.SetResult(h.Users.Items.Single(x => x.Username == "alice") with { DisplayName = "Alice renamed" });
        await refresh;
        Assert.Equal("Alice renamed", h.Auth.User?.DisplayName);

        h.Users.FindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        gate = h.Users.FindGate;
        refresh = h.Auth.RefreshAsync();
        gate.SetResult(h.Users.Items.Single(x => x.Username == "alice") with { IsActive = false });
        await refresh;
        Assert.False(h.Auth.IsAuthenticated);
    }

    [Fact]
    public async Task Cart_recovery_paused_across_logout_and_a_different_actor_never_restores_the_old_draft()
    {
        var h = await Harness.SignInAsync("alice", openShift: true);
        var drafts = new Drafts();
        var aliceShift = h.Auth.WorkSession!.Id;
        drafts.Seed(aliceShift, h.Auth.User!.Id, "Trà của Alice");
        var cart = new Cart();
        using var recovery = new CartRecoveryCoordinator(cart, h.Auth, drafts);
        drafts.FindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = drafts.FindGate;
        var staleDraft = drafts.Peek(aliceShift);
        var recovering = recovery.RecoverAsync();

        cart.Clear();
        h.Auth.Logout();
        h.Shifts.Open("bob");
        Assert.True((await h.Auth.LoginAsync("bob", Password)).Success);
        gate.SetResult(staleDraft);
        await recovering;

        Assert.True(cart.IsEmpty, "The previous actor's draft must not appear in the new actor's cart.");
        Assert.False(recovery.HasRecoveredDraft);

        // The aborted recovery must not mark the new shift as already recovered.
        drafts.Seed(h.Auth.WorkSession!.Id, h.Auth.User!.Id, "Cà phê của Bob");
        await recovery.RecoverAsync();
        Assert.Equal("Cà phê của Bob", Assert.Single(cart.Lines).Product.Name);
    }

    [Fact]
    public async Task Cart_recovery_paused_across_logout_and_the_same_actor_relogin_does_not_resurrect_a_cleared_draft()
    {
        var h = await Harness.SignInAsync("alice", openShift: true);
        var drafts = new Drafts();
        var shiftId = h.Auth.WorkSession!.Id;
        drafts.Seed(shiftId, h.Auth.User!.Id, "Trà đã bị xóa khi đăng xuất");
        var cart = new Cart();
        using var recovery = new CartRecoveryCoordinator(cart, h.Auth, drafts);
        drafts.FindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = drafts.FindGate;
        var staleDraft = drafts.Peek(shiftId);
        var recovering = recovery.RecoverAsync();

        drafts.Delete(shiftId);
        h.Auth.Logout();
        Assert.True((await h.Auth.LoginAsync("alice", Password)).Success);
        gate.SetResult(staleDraft);
        await recovering;

        Assert.True(cart.IsEmpty);
        Assert.False(recovery.HasRecoveredDraft);
    }

    [Fact]
    public async Task Login_whose_shift_lookup_finishes_after_logout_does_not_sign_the_user_back_in()
    {
        var h = await Harness.SignInAsync("alice");
        h.Auth.Logout();
        h.Shifts.Open("bob");
        h.Shifts.FindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = h.Shifts.FindGate;
        var login = h.Auth.LoginAsync("bob", Password);

        h.Auth.Logout();
        gate.SetResult(h.Shifts.Current("bob"));
        var result = await login;

        Assert.False(result.Success);
        Assert.False(h.Auth.IsAuthenticated);
        Assert.False(h.Auth.HasOpenShift);
        Assert.Null(h.Auth.User);
    }

    [Fact]
    public async Task Login_whose_shift_lookup_finishes_after_another_actor_signed_in_cannot_replace_that_actors_shift()
    {
        var h = await Harness.SignInAsync("alice");
        h.Auth.Logout();
        h.Shifts.Open("alice");
        h.Shifts.Open("bob");
        h.Shifts.FindGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate = h.Shifts.FindGate;
        var slowBob = h.Auth.LoginAsync("bob", Password);

        Assert.True((await h.Auth.LoginAsync("alice", Password)).Success);
        var aliceShift = h.Auth.WorkSession!.Id;
        gate.SetResult(h.Shifts.Current("bob"));
        Assert.False((await slowBob).Success);

        Assert.Equal("alice", h.Auth.User?.Username);
        Assert.Equal(aliceShift, h.Auth.WorkSession?.Id);
    }

    [Fact]
    public async Task Cart_recovery_for_the_current_actor_and_shift_still_restores_the_draft()
    {
        var h = await Harness.SignInAsync("alice", openShift: true);
        var drafts = new Drafts();
        drafts.Seed(h.Auth.WorkSession!.Id, h.Auth.User!.Id, "Trà");
        var cart = new Cart();
        using var recovery = new CartRecoveryCoordinator(cart, h.Auth, drafts);

        await recovery.RecoverAsync();

        Assert.True(recovery.HasRecoveredDraft);
        Assert.Equal("Trà", Assert.Single(cart.Lines).Product.Name);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Early_login_reply_cannot_authenticate_after_logout_or_replace_a_new_actor(bool rehash, bool newActor)
    {
        var h = await Harness.SignInAsync("alice", openShift: true);
        h.Auth.Logout();
        Task slowLogin;
        TaskCompletionSource<UserAccount?>? lookup = null;
        TaskCompletionSource? save = null;
        Task<(bool Success, string? Error)> attempt;
        if (rehash)
        {
            h.Hasher.Rehash = true;
            h.Users.SaveGate = save = new(TaskCreationOptions.RunContinuationsAsynchronously);
            attempt = h.Auth.LoginAsync("alice", Password);
            h.Hasher.Rehash = false;
        }
        else
        {
            h.Users.LoginLookupGate = lookup = new(TaskCreationOptions.RunContinuationsAsynchronously);
            attempt = h.Auth.LoginAsync("alice", Password);
        }
        slowLogin = attempt;
        Assert.False(slowLogin.IsCompleted);
        h.Auth.Logout();
        if (newActor)
        {
            h.Shifts.Open("bob");
            Assert.True((await h.Auth.LoginAsync("bob", Password)).Success);
        }
        lookup?.SetResult(h.Users.Items.Single(x => x.Username == "alice"));
        save?.SetResult();
        Assert.False((await attempt).Success);
        Assert.Equal(newActor ? "bob" : null, h.Auth.User?.Username);
        Assert.Equal(newActor, h.Auth.Principal.Identity?.IsAuthenticated);
        Assert.Equal(newActor ? h.Shifts.Current("bob")?.Id : null, h.Auth.WorkSession?.Id);
    }

    private sealed class Harness
    {
        public required AuthSession Auth { get; init; }
        public required Users Users { get; init; }
        public required Shifts Shifts { get; init; }
        public required Hasher Hasher { get; init; }

        public static async Task<Harness> SignInAsync(string username, bool openShift = false)
        {
            var hasher = new Hasher();
            var users = new Users(Account("alice", "Alice", hasher), Account("bob", "Bob", hasher));
            var shifts = new Shifts(users);
            if (openShift) shifts.Open(username);
            var auth = new AuthSession(users, shifts, hasher);
            Assert.True((await auth.LoginAsync(username, Password)).Success);
            return new Harness { Auth = auth, Users = users, Shifts = shifts, Hasher = hasher };
        }

        private static UserAccount Account(string username, string displayName, Hasher hasher)
        {
            var now = DateTimeOffset.Now;
            return new UserAccount(Guid.NewGuid().ToString("N"), username, AccessPolicy.NormalizeUsername(username), displayName,
                UserRole.Administrator, hasher.Hash(Password), AccessPolicy.Defaults(UserRole.Administrator), true, now, now);
        }
    }

    private sealed class Hasher : IPasswordHasher
    {
        public string Hash(string password) => "hash:" + password;
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
        public bool Rehash { get; set; }
        public bool NeedsRehash(string encodedHash) => Rehash;
    }

    private sealed class Users(params UserAccount[] accounts) : IUserStore
    {
        public List<UserAccount> Items { get; } = [.. accounts];
        public TaskCompletionSource<UserAccount?>? FindGate { get; set; }
        public TaskCompletionSource<UserAccount?>? LoginLookupGate { get; set; }
        public TaskCompletionSource? SaveGate { get; set; }
        public Task<int> CountAsync() => Task.FromResult(Items.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(Items);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername)
        {
            if (LoginLookupGate is { } gate) { LoginLookupGate = null; return gate.Task; }
            return Task.FromResult(Items.FirstOrDefault(x => x.NormalizedUsername == normalizedUsername));
        }
        public Task<UserAccount?> FindByIdAsync(string id)
        {
            if (FindGate is { } gate) { FindGate = null; return gate.Task; }
            return Task.FromResult(Items.FirstOrDefault(x => x.Id == id));
        }
        public Task<bool> TryCreateFirstAsync(UserAccount user) => Task.FromResult(false);
        public Task SaveAsync(UserAccount user)
        {
            if (SaveGate is { } gate) { SaveGate = null; return gate.Task; }
            return Task.CompletedTask;
        }
    }

    private sealed class Shifts(Users users) : IWorkSessionStore
    {
        private readonly Dictionary<string, WorkSession> _open = [];
        public TaskCompletionSource<WorkSession?>? FindGate { get; set; }
        public WorkSession? Current(string username) => _open.GetValueOrDefault(users.Items.Single(x => x.Username == username).Id);
        public void Open(string username)
        {
            var user = users.Items.Single(x => x.Username == username);
            _open[user.Id] = new WorkSession(Guid.NewGuid().ToString("N"), user.Id, user.DisplayName, user.RoleId, user.RoleName,
                DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, DateTimeOffset.Now);
        }
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
        public Task<WorkSession?> FindOpenForUserAsync(string userId)
        {
            if (FindGate is { } gate) { FindGate = null; return gate.Task; }
            return Task.FromResult(_open.TryGetValue(userId, out var session) ? session : null);
        }
    }

    private sealed class Drafts : ICartRecoveryStore
    {
        private readonly Dictionary<string, CartRecoveryDraft> _drafts = [];
        public TaskCompletionSource<CartRecoveryDraft?>? FindGate { get; set; }

        public void Seed(string shiftId, string userId, string productName)
        {
            var cart = new Cart();
            cart.Add(new Product("p-" + productName, productName, 35_000m, "Nước"));
            var now = DateTimeOffset.Now;
            _drafts[shiftId] = new CartRecoveryDraft(shiftId, userId, JsonSerializer.Serialize(cart.CaptureRecoverySnapshot()), now, now.AddHours(24));
        }
        public CartRecoveryDraft Peek(string shiftId) => _drafts[shiftId];
        public void Delete(string shiftId) => _drafts.Remove(shiftId);

        public void SaveImmediate(CartRecoveryDraft draft) => _drafts[draft.WorkSessionId] = draft;
        public void DeleteImmediate(string workSessionId) => _drafts.Remove(workSessionId);
        public Task SaveAsync(CartRecoveryDraft draft, CancellationToken cancellationToken = default) { SaveImmediate(draft); return Task.CompletedTask; }
        public Task<CartRecoveryDraft?> FindAsync(string workSessionId, string userId, CancellationToken cancellationToken = default)
        {
            if (FindGate is { } gate) { FindGate = null; return gate.Task; }
            return Task.FromResult(_drafts.TryGetValue(workSessionId, out var draft) && draft.UserId == userId ? draft : null);
        }
        public Task DeleteAsync(string workSessionId, CancellationToken cancellationToken = default) { DeleteImmediate(workSessionId); return Task.CompletedTask; }
        public Task DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}