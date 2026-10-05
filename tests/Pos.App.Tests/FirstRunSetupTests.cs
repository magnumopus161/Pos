using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Pos.App.Components;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class FirstRunSetupTests : BunitContext
{
    public FirstRunSetupTests()
    {
        Services.AddSingleton<ISettingsStore>(new SetupSettingsStore());
        Services.AddSingleton<IDataOnboardingService>(new SetupDataOnboardingService());
        Services.AddSingleton<IPosSession>(sp => sp.GetRequiredService<AuthSession>());
    }

    [Fact]
    public void Fresh_database_routes_protected_pages_to_setup()
    {
        Services.AddSingleton<AuthSession>(Session(new SetupUserStore()));
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/history");

        Render<AppRouteView>(parameters => parameters.Add(
            component => component.RouteData,
            new RouteData(typeof(TransactionHistory), new Dictionary<string, object?>())));

        Assert.EndsWith("/setup", nav.Uri);
    }

    [Fact]
    public void Completed_setup_cannot_revisit_setup_page()
    {
        Services.AddSingleton<AuthSession>(Session(new SetupUserStore(OneAdministrator())));
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/setup");

        Render<AppRouteView>(parameters => parameters.Add(
            component => component.RouteData,
            new RouteData(typeof(Setup), new Dictionary<string, object?>())));

        Assert.EndsWith("/login", nav.Uri);
    }

    [Fact]
    public void Setup_form_shows_accessible_vietnamese_confirmation_error_and_clears_passwords()
    {
        Services.AddSingleton<AuthSession>(Session(new SetupUserStore()));
        var cut = Render<Setup>();

        cut.Find("#display-name").Change("Quản trị");
        cut.Find("#username").Change("admin");
        cut.Find("#password").Change("admin-password");
        cut.Find("#confirm-password").Change("different-password");
        cut.Find("form").Submit();

        var alert = cut.Find("[role='alert']");
        Assert.Contains("Mật khẩu nhập lại không khớp.", alert.TextContent);
        Assert.Equal("assertive", alert.GetAttribute("aria-live"));
        Assert.Equal(string.Empty, cut.Find("#password").GetAttribute("value"));
        Assert.Equal(string.Empty, cut.Find("#confirm-password").GetAttribute("value"));
    }

    private static AuthSession Session(SetupUserStore users) =>
        new(users, new SetupWorkSessionStore(), new SetupPasswordHasher());

    private static UserAccount OneAdministrator()
    {
        var now = DateTimeOffset.Now;
        return new UserAccount(
            "admin", "admin", "ADMIN", "Quản trị", UserRole.Administrator,
            "hash", AccessPolicy.Defaults(UserRole.Administrator), true, now, now);
    }

    private sealed class SetupDataOnboardingService : IDataOnboardingService
    {
        public string Template(DataImportModule module) => DataImportCsv.Template(module);
        public Task<DataImportPreview> PreviewAsync(DataImportModule module, ImportDuplicatePolicy duplicatePolicy, string csv, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<DataImportBatch> CommitAsync(DataImportModule module, ImportDuplicatePolicy duplicatePolicy, string fileName, string csv, string expectedFingerprint, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<DataImportBatch>> BatchesAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<DataImportBatch>>([]);
        public Task<ImportRollbackResult> RollbackAsync(string batchId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<OnboardingChecklist> ChecklistAsync(CancellationToken cancellationToken = default) => Task.FromResult(new OnboardingChecklist([]));
        public Task<OnboardingChecklist> ConfirmGoLiveAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task BeginFirstRunAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> FirstRunPendingAsync(CancellationToken cancellationToken = default) => Task.FromResult(false);
        public Task<OnboardingProgress> ProgressAsync(CancellationToken cancellationToken = default) => Task.FromResult(new OnboardingProgress("seller-vat"));
        public Task<OnboardingProgress> SetCurrentStepAsync(string stepCode, CancellationToken cancellationToken = default) => Task.FromResult(new OnboardingProgress(stepCode));
    }

    private sealed class SetupUserStore(params UserAccount[] users) : IUserStore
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

    private sealed class SetupWorkSessionStore : IWorkSessionStore
    {
        public Task SaveAsync(WorkSession session) => Task.CompletedTask;
    }

    private sealed class SetupPasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => $"hash:{password}";
        public bool Verify(string password, string encodedHash) => encodedHash == Hash(password);
        public bool NeedsRehash(string encodedHash) => false;
    }

    private sealed class SetupSettingsStore : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
    }
}
