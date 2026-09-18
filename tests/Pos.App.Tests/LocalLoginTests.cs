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
        Services.AddSingleton<AuthSession>(Session(new LoginUserStore()));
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
        Services.AddSingleton<AuthSession>(Session(new LoginUserStore()));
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
        Services.AddSingleton<AuthSession>(Session(new LoginUserStore(OneUser())));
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
        Services.AddSingleton<AuthSession>(Session(new LoginUserStore(OneUser(active: false))));
        var cut = Render<Login>();

        cut.Find("#username").Change("admin");
        cut.Find("#password").Change("admin-password");
        cut.Find("form").Submit();

        var alert = cut.Find("[role='alert']");
        Assert.Contains(AuthSession.InactiveLoginFailure, alert.TextContent);
        Assert.Contains("vô hiệu hóa", alert.TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(string.Empty, cut.Find("#password").GetAttribute("value"));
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
