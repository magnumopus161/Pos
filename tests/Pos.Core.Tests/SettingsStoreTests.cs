using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "pos-settings-" + Guid.NewGuid().ToString("N"));
    private readonly string _path;

    public SettingsStoreTests()
    {
        Directory.CreateDirectory(_root);
        _path = Path.Combine(_root, "pos.db3");
    }

    [Fact]
    public async Task Local_store_identity_is_persisted_for_offline_branch_installations()
    {
        var first = new SqliteSettingsStore(_path);
        var identity = new LocalStoreIdentity(
            OrganizationId: "org-001",
            OrganizationName: "  Chuỗi Cafe Nhỏ  ",
            StoreId: "store-q1",
            StoreCode: "Q1",
            StoreName: "  Chi nhánh Quận 1  ",
            DeviceId: "device-pos-1",
            DeviceName: "  Máy thu ngân 1  ",
            LicenseId: "lic-local");

        await first.SetLocalStoreIdentityAsync(identity);
        var restored = await new SqliteSettingsStore(_path).GetLocalStoreIdentityAsync();

        Assert.Equal("org-001", restored.OrganizationId);
        Assert.Equal("Chuỗi Cafe Nhỏ", restored.OrganizationName);
        Assert.Equal("store-q1", restored.StoreId);
        Assert.Equal("Q1", restored.StoreCode);
        Assert.Equal("Chi nhánh Quận 1", restored.StoreName);
        Assert.Equal("device-pos-1", restored.DeviceId);
        Assert.Equal("Máy thu ngân 1", restored.DeviceName);
        Assert.Equal("lic-local", restored.LicenseId);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // sqlite-net keeps pooled handles briefly on Windows; temp cleanup is best-effort for this persistence test.
        }
    }
}
