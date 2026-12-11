using Pos.Core;
using Pos.Uno.Services;

namespace Pos.Uno.Tests.Migrated;

public sealed class LanSessionGenerationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Refresh_started_before_logout_cannot_restore_identity(bool typed)
    {
        var client = Client(typed);
        using var session = new LanClientPosSession(client);
        Assert.True((await session.LoginAsync("old", "password")).Success);
        var reply = client.GateRead();
        var refresh = session.RefreshAsync();
        session.RememberRequestedPath("/history");
        session.Logout();
        Assert.False(session.IsAuthenticated);
        Assert.Null(session.RequestedPath);
        reply.SetResult(LanSessionReadResult.Authenticated(Snapshot("old")));
        await refresh;
        Assert.False(session.IsAuthenticated);
        Assert.False(session.HasOpenShift);
        Assert.False(session.HasPermission(PosPermission.SalesAccess));
        Assert.Null(session.User);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Old_refresh_cannot_replace_or_clear_new_actor(bool typed, bool denied)
    {
        var client = Client(typed);
        using var session = new LanClientPosSession(client);
        Assert.True((await session.LoginAsync("old", "password")).Success);
        var reply = client.GateRead();
        var refresh = session.RefreshAsync();
        session.Logout();
        Assert.True((await session.LoginAsync("new", "password")).Success);
        reply.SetResult(denied ? LanSessionReadResult.Unauthorized() : LanSessionReadResult.Authenticated(Snapshot("old")));
        await refresh;
        Assert.Equal("new", session.User?.Id);
        Assert.Equal("shift-new", session.WorkSession?.Id);
        Assert.True(session.HasPermission(PosPermission.SalesAccess));
    }

    [Fact]
    public async Task Anonymous_refresh_does_not_read_transport_while_logout_is_pending()
    {
        var client = new TypedClient();
        using var session = new LanClientPosSession(client);
        await session.LoginAsync("old", "password");
        client.LogoutReply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Logout();
        var reads = client.Reads;
        await session.RefreshAsync();
        Assert.Equal(reads, client.Reads);
        Assert.False(session.IsAuthenticated);
        client.LogoutReply.SetResult();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task New_login_waits_for_old_logout_even_if_revocation_fails(bool fail)
    {
        var client = new TypedClient();
        using var session = new LanClientPosSession(client);
        await session.LoginAsync("old", "password");
        client.LogoutReply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        session.Logout();
        var login = session.LoginAsync("new", "password");
        Assert.False(login.IsCompleted);
        Assert.Equal(1, client.Logins);
        Assert.False(session.IsAuthenticated);
        if (fail) client.LogoutReply.SetException(new IOException("offline"));
        else client.LogoutReply.SetResult();
        Assert.True((await login).Success);
        Assert.Equal("new", session.User?.Id);
        Assert.Equal("new", client.Actor);
        Assert.Equal(1, client.Logouts);
    }

    [Fact]
    public async Task Login_reply_after_logout_is_discarded_and_revoked_before_next_login()
    {
        var client = new TypedClient { LoginReply = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        using var session = new LanClientPosSession(client);
        var staleLogin = session.LoginAsync("old", "password");
        session.Logout();
        client.LoginReply.SetResult(true);
        Assert.False((await staleLogin).Success);
        Assert.False(session.IsAuthenticated);
        client.LoginReply = null;
        Assert.True((await session.LoginAsync("new", "password")).Success);
        Assert.Equal("new", session.User?.Id);
        Assert.Equal("new", client.Actor);
        Assert.Equal(1, client.Logouts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Login_session_read_after_logout_cannot_admit_old_actor(bool typed)
    {
        var client = Client(typed);
        using var session = new LanClientPosSession(client);
        var reply = client.GateRead();
        var login = session.LoginAsync("old", "password");
        session.Logout();
        reply.SetResult(LanSessionReadResult.Authenticated(Snapshot("old")));
        Assert.False((await login).Success);
        Assert.False(session.IsAuthenticated);
        Assert.True((await session.LoginAsync("new", "password")).Success);
        Assert.Equal("new", session.User?.Id);
        Assert.Equal(1, client.Logouts);
    }

    private static LegacyClient Client(bool typed) => typed ? new TypedClient() : new LegacyClient();
    private static LanSessionSnapshot Snapshot(string actor) => new(actor, actor, AccessPolicy.CashierRoleId,
        "Cashier", [PosPermission.SalesAccess], "shift-" + actor, true, DateTimeOffset.UtcNow.AddHours(1));

    private class LegacyClient : ILanSessionClient
    {
        private TaskCompletionSource<LanSessionReadResult>? _readReply;
        public TaskCompletionSource<bool>? LoginReply { get; set; }
        public TaskCompletionSource? LogoutReply { get; set; }
        public string? Actor { get; private set; }
        public int Logins { get; private set; }
        public int Logouts { get; private set; }
        public int Reads { get; private set; }
        public Task<bool> HealthAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public async Task<bool> LoginAsync(string username, string password, CancellationToken cancellationToken = default)
        {
            Logins++;
            var success = LoginReply is null || await LoginReply.Task;
            if (success) Actor = username;
            return success;
        }
        public TaskCompletionSource<LanSessionReadResult> GateRead() => _readReply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected Task<LanSessionReadResult> Read()
        {
            Reads++;
            if (_readReply is { } gate)
            {
                _readReply = null;
                return gate.Task;
            }
            return Task.FromResult(Actor is null ? LanSessionReadResult.Unauthorized() : LanSessionReadResult.Authenticated(Snapshot(Actor)));
        }
        public async Task<LanSessionSnapshot?> SessionAsync(CancellationToken cancellationToken = default)
        {
            var read = await Read();
            return read.Status == LanSessionReadStatus.Authenticated ? read.Snapshot : null;
        }
        public async Task LogoutAsync(CancellationToken cancellationToken = default)
        {
            Logouts++;
            try { if (LogoutReply is not null) await LogoutReply.Task; }
            finally { Actor = null; }
        }
    }
    private sealed class TypedClient : LegacyClient, ILanSessionReadClient
    {
        public Task<LanSessionReadResult> ReadSessionAsync(CancellationToken cancellationToken = default) => Read();
    }
}