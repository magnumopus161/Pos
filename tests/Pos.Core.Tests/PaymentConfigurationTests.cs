using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class PaymentConfigurationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pos-payment-config-" + Guid.NewGuid().ToString("N"));
    private string DatabasePath => Path.Combine(_root, "pos.db3");

    [Fact]
    public async Task Administrator_password_is_required_and_secrets_use_fixed_protected_references_with_audit()
    {
        Directory.CreateDirectory(_root);
        var users = new SqliteUserStore(DatabasePath);
        var passwords = new Pbkdf2PasswordHasher();
        var auth = new AuthSession(users, new SqliteWorkSessionStore(DatabasePath), passwords);
        Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "StrongPass!1")).Success);
        Assert.True((await auth.LoginAsync("admin", "StrongPass!1")).Success);
        var settings = new SqliteSettingsStore(DatabasePath);
        var credentials = new RecordingCredentialStore();
        var audits = new SqlitePaymentConfigurationAuditStore(DatabasePath);
        var service = new PaymentConfigurationService(settings, credentials, audits, auth);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SaveAsync(
            PayOsSettings(), "api-secret", "checksum-secret", "wrong-password"));
        Assert.Empty(credentials.Values);
        Assert.Empty(await audits.LatestAsync());

        await service.SaveAsync(PayOsSettings(), "api-secret", "checksum-secret", "StrongPass!1");

        var saved = await settings.GetPaymentSettingsAsync();
        Assert.Equal(PayOsCredentialReferences.ApiKey, saved.ProviderApiTokenReference);
        Assert.Equal(PayOsCredentialReferences.ChecksumKey, saved.ProviderMerchantAccountReference);
        Assert.Equal("api-secret", credentials.Values[PayOsCredentialReferences.ApiKey]);
        Assert.Equal("checksum-secret", credentials.Values[PayOsCredentialReferences.ChecksumKey]);
        var entry = Assert.Single(await audits.LatestAsync());
        Assert.Equal(auth.User!.Id, entry.ActorId);
        Assert.Equal("PayOsCredentialsUpdated", entry.Action);
        Assert.True(entry.CredentialsChanged);

        await service.SaveAsync(saved with { AutoOpenCashDrawer = true, SplitCashQrEnabled = true }, "", "", "StrongPass!1");
        Assert.True((await settings.GetPaymentSettingsAsync()).AutoOpenCashDrawer);
        Assert.Equal(2, (await audits.LatestAsync()).Count);

        await service.DeletePayOsCredentialsAsync("StrongPass!1");
        var disabled = await settings.GetPaymentSettingsAsync();
        Assert.False(disabled.QrEnabled);
        Assert.False(disabled.SplitCashQrEnabled);
        Assert.Empty(disabled.ProviderApiTokenReference);
        Assert.Empty(disabled.ProviderMerchantAccountReference);
        Assert.Empty(credentials.Values);
        Assert.Equal(3, (await audits.LatestAsync()).Count);
    }

    [Fact]
    public async Task Settings_manager_cannot_save_or_delete_payos_credentials_even_with_correct_password()
    {
        Directory.CreateDirectory(_root);
        var users = new SqliteUserStore(DatabasePath);
        var passwords = new Pbkdf2PasswordHasher();
        var auth = new AuthSession(users, new SqliteWorkSessionStore(DatabasePath), passwords);
        Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "StrongPass!1")).Success);
        Assert.True((await auth.LoginAsync("admin", "StrongPass!1")).Success);
        var roles = new RoleAdministration(users, auth);
        Assert.True((await roles.SaveAsync(null, "Quản lý cài đặt", "Không phải quản trị viên hệ thống", true,
            new HashSet<PosPermission> { PosPermission.SettingsManage })).Success);
        var role = Assert.Single(await roles.AllAsync(), item => item.Name == "Quản lý cài đặt");
        var administration = new UserAdministration(users, users, passwords, auth);
        Assert.True((await administration.SaveAsync(null, "Quản lý", "manager", "ManagerPass!2", role.Id, true)).Success);
        auth.Logout();
        Assert.True((await auth.LoginAsync("manager", "ManagerPass!2")).Success);

        var credentials = new RecordingCredentialStore();
        var audits = new SqlitePaymentConfigurationAuditStore(DatabasePath);
        var service = new PaymentConfigurationService(new SqliteSettingsStore(DatabasePath), credentials, audits, auth);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SaveAsync(
            PayOsSettings(), "api-secret", "checksum-secret", "ManagerPass!2"));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeletePayOsCredentialsAsync("ManagerPass!2"));
        Assert.Empty(credentials.Values);
        Assert.Empty(await audits.LatestAsync());
    }

    private static PaymentSettings PayOsSettings() => new(
        QrEnabled: true,
        QrProvider: "PayOS",
        ProviderApiBaseUrl: "https://api-merchant.payos.vn",
        ProviderBankAccountId: "client-id");

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class RecordingCredentialStore : IProtectedCredentialStore
    {
        public Dictionary<string, string> Values { get; } = new(StringComparer.Ordinal);
        public bool IsConfigured(string reference) => Values.ContainsKey(reference);
        public Task SaveAsync(string reference, string value, CancellationToken cancellationToken = default)
        {
            Values[reference] = value;
            return Task.CompletedTask;
        }
        public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
        {
            Values.Remove(reference);
            return Task.CompletedTask;
        }
    }
}
