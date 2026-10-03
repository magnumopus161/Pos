using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class LocalLoginTests : BunitContext
{
    [Fact]
    public void Login_form_shows_missing_username_below_invalid_input()
    {
        RegisterLocalSession(new LoginUserStore());
        var cut = Render<Login>();

        Assert.Empty(cut.FindAll("#remember-account"));
        Assert.DoesNotContain("Ghi nhớ tên đăng nhập", cut.Markup);
        cut.Find("#password").Change("secret-value");
        cut.Find("form").Submit();

        var input = cut.Find("#username");
        var error = cut.Find("#username-error");
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Equal("username-error", input.GetAttribute("aria-describedby"));
        Assert.Contains("Vui lòng nhập tên đăng nhập.", error.TextContent);
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Equal("secret-value", cut.Find("#password").GetAttribute("value"));
    }

    [Fact]
    public void Login_form_shows_missing_password_below_invalid_input()
    {
        RegisterLocalSession(new LoginUserStore());
        var cut = Render<Login>();

        cut.Find("#username").Change("admin");
        cut.Find("form").Submit();

        var input = cut.Find("#password");
        var error = cut.Find("#password-error");
        Assert.Equal("true", input.GetAttribute("aria-invalid"));
        Assert.Equal("password-error", input.GetAttribute("aria-describedby"));
        Assert.Contains("Vui lòng nhập mật khẩu.", error.TextContent);
        Assert.Equal("alert", error.GetAttribute("role"));
        Assert.Empty(cut.FindAll("[data-slot='alert']"));
    }

    [Fact]
    public void Login_form_shows_generic_error_for_invalid_credentials_and_clears_password()
    {
        RegisterLocalSession(new LoginUserStore(OneUser()));
        var cut = Render<Login>();

        cut.Find("#username").Change("admin");
        cut.Find("#password").Change("wrong-password");
        cut.Find("form").Submit();

        var alert = cut.Find("[role='alert']");
        Assert.Contains(AuthSession.GenericLoginFailure, alert.TextContent);
        Assert.Equal(string.Empty, cut.Find("#password").GetAttribute("value"));
    }

    [Fact]
    public void Login_form_explains_deactivated_account_after_valid_credentials_and_clears_password()
    {
        RegisterLocalSession(new LoginUserStore(OneUser(active: false)));
        var cut = Render<Login>();

        cut.Find("#username").Change("admin");
        cut.Find("#password").Change("admin-password");
        cut.Find("form").Submit();

        var alert = cut.Find("[role='alert']");
        Assert.Contains(AuthSession.InactiveLoginFailure, alert.TextContent);
        Assert.Contains("vô hiệu hóa", alert.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(string.Empty, cut.Find("#password").GetAttribute("value"));
    }

    [Fact]
    public void Lan_login_with_open_server_shift_navigates_home_not_open_shift()
    {
        var client = new LoginLanClient
        {
            ReadResult = LanSessionReadResult.Authenticated(new LanSessionSnapshot("cashier", "Thu ngân",
                AccessPolicy.CashierRoleId, "Thu ngân", [PosPermission.SalesAccess], "shift-1", true,
                DateTimeOffset.UtcNow.AddHours(1)))
        };
        Services.AddSingleton<ILanSessionClient>(client);
        Services.AddSingleton<IPosSession, LanClientPosSession>();
        Services.AddSingleton<IPosAppRuntime>(new LoginLanRuntime());
        Services.AddSingleton<ILanClientEnrollment>(new LoginLanEnrollment());
        var cut = Render<Login>();

        cut.Find("#username").Change("cashier");
        cut.Find("#password").Change("server-password");
        cut.Find("form").Submit();

        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        Assert.Equal("http://localhost/", nav.Uri);
        Assert.False(nav.Uri.EndsWith("/open-shift", StringComparison.Ordinal));
    }

    // The shell depends on the role-neutral session, so every login test must register both the
    // concrete Local-role session and the IPosSession alias production composition provides.
    private void RegisterLocalSession(LoginUserStore users)
    {
        Services.AddSingleton<AuthSession>(Session(users));
        Services.AddSingleton<IPosSession>(sp => sp.GetRequiredService<AuthSession>());
    }

    private static AuthSession Session(LoginUserStore users) =>
        new(users, new LoginWorkSessionStore(), new LoginPasswordHasher());

    private static UserAccount OneUser(bool active = true)
    {
        var now = DateTimeOffset.Now;
        return new UserAccount(
            "admin", "admin", "ADMIN", "Quản trị", UserRole.Administrator,
            "hash:admin-password", AccessPolicy.Defaults(UserRole.Administrator), active, now, now);
    }

    private sealed class LoginUserStore(params UserAccount[] users) : IUserStore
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

    private sealed class LoginLanRuntime : IPosAppRuntime
    {
        public PosAppRole Role => PosAppRole.LanClient;
        public void Start() { }
    }

    private sealed class LoginLanEnrollment : ILanClientEnrollment
    {
        public Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<(bool Success, string? Error)> ConfigureAsync(string endpoint, string certificateSha256,
            CancellationToken cancellationToken = default) => Task.FromResult<(bool, string?)>((true, null));
    }

    private sealed class LoginLanClient : ILanSessionClient, ILanSessionReadClient
    {
        public LanSessionReadResult ReadResult { get; init; } = LanSessionReadResult.Unavailable();
        public Task<bool> HealthAsync(CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<bool> LoginAsync(string username, string password, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task<LanSessionReadResult> ReadSessionAsync(CancellationToken cancellationToken = default) => Task.FromResult(ReadResult);
        public Task<LanSessionSnapshot?> SessionAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ReadResult.Status == LanSessionReadStatus.Authenticated ? ReadResult.Snapshot : null);
        public Task LogoutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class LoginWorkSessionStore : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
    }

    private sealed class LoginPasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hash:{password}";
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
        public bool NeedsRehash(string encodedHash) => false;
    }
}
