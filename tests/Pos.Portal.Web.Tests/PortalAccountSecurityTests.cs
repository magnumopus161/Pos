using Pos.Portal.Web;

namespace Pos.Portal.Web.Tests;

public sealed class PortalAccountSecurityTests
{
    [Fact]
    public async Task Verification_is_single_use_and_unverified_accounts_cannot_log_in()
    {
        using var host = new PortalTestHost();
        var (account, token) = await host.Accounts.RegisterAsync("  Owner@Example.Com ", "a-long-test-password");
        Assert.Null(await host.Accounts.AuthenticateAsync("owner@example.com", "a-long-test-password"));
        Assert.True(await host.Accounts.VerifyAsync(account.Id, token));
        Assert.False(await host.Accounts.VerifyAsync(account.Id, token));
        Assert.NotNull(await host.Accounts.AuthenticateAsync("owner@example.com", "a-long-test-password"));
        Assert.Null(await host.Accounts.AuthenticateAsync("owner@example.com", "wrong-password"));
    }

    [Fact]
    public async Task Five_failed_logins_lock_the_account_without_leaking_a_password()
    {
        using var host = new PortalTestHost();
        var (account, token) = await host.Accounts.RegisterAsync("owner@example.com", "a-long-test-password");
        Assert.True(await host.Accounts.VerifyAsync(account.Id, token));
        for (var i = 0; i < 5; i++) Assert.Null(await host.Accounts.AuthenticateAsync(account.Email, "wrong-password"));
        Assert.Null(await host.Accounts.AuthenticateAsync(account.Email, "a-long-test-password"));
    }

    [Fact]
    public async Task Passwordless_link_creates_owner_once_and_requires_one_use_and_cooldown()
    {
        using var host = new PortalTestHost();
        var requested = await host.Accounts.RequestMagicLinkAsync(" OWNER@EXAMPLE.COM ", allowCreate: true);
        Assert.NotNull(requested);
        Assert.Equal("owner@example.com", requested.Value.Account.Email);
        Assert.Null(await host.Accounts.FindVerifiedAsync(requested.Value.Account.Id));
        Assert.Null(await host.Accounts.RequestMagicLinkAsync("owner@example.com", allowCreate: true));
        Assert.Null(await host.Accounts.ConsumeMagicLinkAsync(requested.Value.Account.Id, "invalid"));
        var owner = await host.Accounts.ConsumeMagicLinkAsync(requested.Value.Account.Id, requested.Value.Token);
        Assert.NotNull(owner);
        Assert.Null(await host.Accounts.ConsumeMagicLinkAsync(requested.Value.Account.Id, requested.Value.Token));
        Assert.Null(await host.Accounts.RequestMagicLinkAsync("new@example.com", allowCreate: false));
        Assert.Null(await host.Accounts.RequestMagicLinkAsync("invalid-email", allowCreate: true));
    }

    [Fact]
    public async Task Existing_password_account_can_enter_using_passwordless_link()
    {
        using var host = new PortalTestHost();
        var (old, token) = await host.Accounts.RegisterAsync("legacy@example.com", "long-legacy-password");
        Assert.True(await host.Accounts.VerifyAsync(old.Id, token));
        var requested = await host.Accounts.RequestMagicLinkAsync(old.Email, allowCreate: false);
        Assert.NotNull(requested);
        Assert.Equal(old.Id, requested.Value.Account.Id);
        Assert.NotNull(await host.Accounts.ConsumeMagicLinkAsync(old.Id, requested.Value.Token));
    }

    [Fact]
    public void Registration_does_not_open_without_tls_mail_and_public_https()
    {
        var options = new PortalOptions { SmtpHost = "smtp.example", SmtpPort = 587, SmtpUser = "user",
            SmtpPassword = "test", SmtpFrom = "no-reply@example.com", PublicBaseUrl = "http://localhost" };
        Assert.False(options.CanEmail);
        Assert.True((options with { PublicBaseUrl = "https://portal.example" }).CanEmail);
    }
}
