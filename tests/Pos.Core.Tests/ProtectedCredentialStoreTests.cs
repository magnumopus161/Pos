using Pos.Data;

namespace Pos.Core.Tests;

public sealed class ProtectedCredentialStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pos-protected-credentials-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Dpapi_store_roundtrips_updates_and_deletes_without_plaintext_or_reference_on_disk()
    {
        if (!OperatingSystem.IsWindows()) return;
        var store = new WindowsProtectedCredentialStore(_root);
        const string reference = "SEPAY_EINVOICE_CLIENT_SECRET";
        const string first = "sensitive-secret-value-1";
        const string updated = "sensitive-secret-value-2";

        Assert.False(store.IsConfigured(reference));
        await store.SaveAsync(reference, first);

        Assert.True(store.IsConfigured(reference));
        Assert.Equal(first, store.Resolve(reference));
        var credentialFiles = Directory.GetFiles(_root, "*", SearchOption.AllDirectories);
        Assert.Single(credentialFiles);
        var bytes = await File.ReadAllBytesAsync(credentialFiles[0]);
        Assert.DoesNotContain(first, System.Text.Encoding.UTF8.GetString(bytes));
        Assert.DoesNotContain(reference, credentialFiles[0]);

        await store.SaveAsync(reference, updated);
        Assert.Equal(updated, store.Resolve(reference));
        Assert.Single(Directory.GetFiles(_root, "*", SearchOption.AllDirectories));

        await store.DeleteAsync(reference);
        Assert.False(store.IsConfigured(reference));
        Assert.Throws<InvalidOperationException>(() => store.Resolve(reference));
    }

    [Fact]
    public async Task Protected_value_takes_precedence_while_legacy_environment_value_remains_a_fallback()
    {
        if (!OperatingSystem.IsWindows()) return;
        var reference = "POS_TEST_CREDENTIAL_" + Guid.NewGuid().ToString("N").ToUpperInvariant();
        Environment.SetEnvironmentVariable(reference, "legacy-environment-value");
        try
        {
            var store = new WindowsProtectedCredentialStore(_root);
            Assert.Equal("legacy-environment-value", store.Resolve(reference));
            await store.SaveAsync(reference, "protected-value");
            Assert.Equal("protected-value", store.Resolve(reference));
            await store.DeleteAsync(reference);
            Assert.Equal("legacy-environment-value", store.Resolve(reference));
        }
        finally
        {
            Environment.SetEnvironmentVariable(reference, null);
        }
    }

    [Theory]
    [InlineData("PAYOS_PAYMENT_API_KEY")]
    [InlineData("PAYOS_PAYMENT_CHECKSUM_KEY")]
    public void Payos_desktop_credentials_never_fall_back_to_user_environment(string reference)
    {
        Environment.SetEnvironmentVariable(reference, "attacker-controlled-value");
        try
        {
            var store = new WindowsProtectedCredentialStore(_root);
            Assert.False(store.IsConfigured(reference));
            Assert.Throws<InvalidOperationException>(() => store.Resolve(reference));
        }
        finally
        {
            Environment.SetEnvironmentVariable(reference, null);
        }
    }

    [Fact]
    public async Task Store_rejects_invalid_references_and_blank_credentials()
    {
        var store = new WindowsProtectedCredentialStore(_root);
        Assert.Throws<InvalidOperationException>(() => store.IsConfigured("../../secret"));
        if (OperatingSystem.IsWindows())
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync("VALID_REFERENCE", " "));
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
