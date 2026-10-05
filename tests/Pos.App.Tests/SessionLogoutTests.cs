using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class SessionLogoutTests : BunitContext
{
    public SessionLogoutTests()
    {
        Services.AddSingleton<ISettingsStore>(new LogoutSettingsStore());
        Services.AddSingleton<IPosSession>(sp => sp.GetRequiredService<AuthSession>());
    }

    private sealed class LogoutSettingsStore : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
    }

    [Fact]
    public async Task Authenticated_logout_route_clears_cart_identity_work_session_and_returns_to_login()
    {
        var users = new SessionUserStore(OneAdministrator());
        var auth = new AuthSession(users, new SessionWorkSessionStore(), new SessionPasswordHasher());
        Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
        Assert.True((await auth.OpenShiftAsync(WorkShift.Morning, 100_000)).Success);
        var cart = new Cart();
        cart.Add(new Product("coffee", "Cà phê", 35_000m, "Cà phê"));
        Services.AddSingleton(auth);
        Services.AddSingleton(cart);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/logout");

        Render<AppRouteView>(parameters => parameters.Add(
            component => component.RouteData,
            new RouteData(typeof(Logout), new Dictionary<string, object?>())));

        Assert.EndsWith("/login", nav.Uri);
        Assert.True(cart.IsEmpty);
        Assert.False(auth.IsAuthenticated);
        Assert.False(auth.HasOpenShift);
        Assert.Null(auth.User);
    }

    [Fact]
    public async Task Logout_is_allowed_before_shift_opening_and_clears_pre_shift_cart()
    {
        var users = new SessionUserStore(OneAdministrator());
        var auth = new AuthSession(users, new SessionWorkSessionStore(), new SessionPasswordHasher());
        Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
        var cart = new Cart();
        cart.Add(new Product("tea", "Trà", 25_000m, "Trà"));
        Services.AddSingleton(auth);
        Services.AddSingleton(cart);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/logout");

        Render<AppRouteView>(parameters => parameters.Add(
            component => component.RouteData,
            new RouteData(typeof(Logout), new Dictionary<string, object?>())));

        Assert.EndsWith("/login", nav.Uri);
        Assert.True(cart.IsEmpty);
        Assert.False(auth.IsAuthenticated);
    }

    [Fact]
    public async Task Identity_and_permission_snapshot_survive_blazor_navigation_in_current_session_only()
    {
        var users = new SessionUserStore(OneAdministrator());
        var auth = new AuthSession(users, new SessionWorkSessionStore(), new SessionPasswordHasher());
        Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
        var signedInUser = auth.User;

        auth.RememberRequestedPath("/history");
        Assert.Equal("/history", auth.TakeDestination());

        Assert.Same(signedInUser, auth.User);
        Assert.True(auth.HasPermission(PosPermission.UsersManage));

        var reopenedSession = new AuthSession(users, new SessionWorkSessionStore(), new SessionPasswordHasher());
        Assert.False(reopenedSession.IsAuthenticated);
        Assert.Null(reopenedSession.User);
    }

    [Fact]
    public async Task Lan_session_refresh_unavailable_keeps_identity()
    {
        var client = new TypedSessionClient();
        var auth = new LanClientPosSession(client);
        client.ReadResult = LanSessionReadResult.Authenticated(SessionSnapshot());
        Assert.True((await auth.LoginAsync("cashier", "password")).Success);
        Assert.True(auth.IsAuthenticated);
        Assert.True(auth.HasOpenShift);

        client.ReadResult = LanSessionReadResult.Unavailable();
        await auth.RefreshAsync();

        Assert.True(auth.IsAuthenticated);
        Assert.True(auth.HasOpenShift);
        Assert.NotNull(auth.User);
    }

    [Fact]
    public async Task Lan_session_refresh_unauthorized_clears_identity()
    {
        var client = new TypedSessionClient();
        var auth = new LanClientPosSession(client);
        client.ReadResult = LanSessionReadResult.Authenticated(SessionSnapshot());
        Assert.True((await auth.LoginAsync("cashier", "password")).Success);

        client.ReadResult = LanSessionReadResult.Unauthorized();
        await auth.RefreshAsync();

        Assert.False(auth.IsAuthenticated);
        Assert.False(auth.HasOpenShift);
        Assert.Null(auth.User);
    }

    private static LanSessionSnapshot SessionSnapshot() => new("cashier", "Thu ngân", AccessPolicy.CashierRoleId,
        "Thu ngân", [PosPermission.SalesAccess], "shift-1", true, DateTimeOffset.UtcNow.AddHours(1));

    private static UserAccount OneAdministrator()
    {
        var now = DateTimeOffset.Now;
        return new UserAccount(
            "admin", "admin", "ADMIN", "Quản trị", UserRole.Administrator,
            new SessionPasswordHasher().Hash("admin-password"), AccessPolicy.Defaults(UserRole.Administrator), true, now, now);
    }

    private sealed class SessionPasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hash:{password}";
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
        public bool NeedsRehash(string encodedHash) => false;
    }

    private sealed class TypedSessionClient : ILanSessionClient, ILanSessionReadClient
    {
        public LanSessionReadResult ReadResult { get; set; } = LanSessionReadResult.Unavailable();
        public Task<bool> HealthAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> LoginAsync(string username, string password, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<LanSessionReadResult> ReadSessionAsync(CancellationToken cancellationToken = default) => Task.FromResult(ReadResult);
        public Task<LanSessionSnapshot?> SessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ReadResult.Status == LanSessionReadStatus.Authenticated ? ReadResult.Snapshot : null);
        public Task LogoutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class SessionWorkSessionStore : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
    }

    private sealed class SessionUserStore(params UserAccount[] users) : IUserStore
    {
        private readonly List<UserAccount> _values = [.. users];
        public Task<int> CountAsync() => Task.FromResult(_values.Count);
        public Task<IReadOnlyList<UserAccount>> AllAsync() => Task.FromResult<IReadOnlyList<UserAccount>>(_values);
        public Task<UserAccount?> FindByUsernameAsync(string normalizedUsername) =>
            Task.FromResult(_values.FirstOrDefault(user => user.NormalizedUsername == normalizedUsername));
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
