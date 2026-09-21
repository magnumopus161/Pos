using System.Text.Json;
using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class VatSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "pos-vat-" + Guid.NewGuid().ToString("N"));

    public VatSettingsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(8)]
    [InlineData(100)]
    public void Percentage_accepts_the_supported_range(decimal percent)
    {
        Assert.Equal(percent / 100m, Vat.FromPercentage(percent));
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100.01)]
    public void Percentage_rejects_values_outside_the_supported_range(decimal percent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Vat.FromPercentage(percent));
    }

    [Fact]
    public void Tax_uses_the_supplied_rate_and_rounds_to_the_nearest_dong()
    {
        Assert.Equal(2_917m, Vat.On(33_333m, 0.0875m));
    }

    [Fact]
    public async Task Global_rate_survives_a_new_store_instance()
    {
        var path = Path.Combine(_dir, "test.db3");
        var first = new SqliteSettingsStore(path);
        await first.SetVatRateAsync(0.125m);

        var reopened = new SqliteSettingsStore(path);

        Assert.Equal(0.125m, await reopened.GetVatRateAsync());
    }

    [Fact]
    public async Task Payment_settings_survive_a_new_store_instance()
    {
        var path = Path.Combine(_dir, "payments.db3");
        var expected = new PaymentSettings(CashEnabled: true, QrEnabled: true, CardEnabled: false,
            SplitCashQrEnabled: true, CardMode: EdcMode.Independent, QrProvider: "PayOS",
            AutoOpenCashDrawer: true, ProviderBankAccountId: "client-id",
            ProviderApiTokenReference: PayOsCredentialReferences.ApiKey,
            ProviderMerchantAccountReference: PayOsCredentialReferences.ChecksumKey);
        await new SqliteSettingsStore(path).SetPaymentSettingsAsync(expected);

        var actual = await new SqliteSettingsStore(path).GetPaymentSettingsAsync();

        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("Thủ công")]
    [InlineData("VietQR")]
    [InlineData("SePay")]
    public async Task Legacy_qr_settings_load_fail_closed_as_disabled_payos(string legacyProvider)
    {
        var path = Path.Combine(_dir, $"legacy-{legacyProvider}.db3");
        var database = new SQLiteAsyncConnection(path);
        await database.ExecuteAsync("CREATE TABLE settings (Key TEXT PRIMARY KEY NOT NULL, DecimalValue DECIMAL NOT NULL, TextValue TEXT, StringValue TEXT)");
        var legacy = new PaymentSettings(QrEnabled: true, SplitCashQrEnabled: true, QrProvider: legacyProvider,
            QrMerchantAccount: "legacy-account", ProviderApiTokenReference: "legacy-token",
            ProviderMerchantAccountReference: "legacy-merchant", ProviderBankCode: "legacy-bank",
            ProviderWebhookSecretReference: "legacy-webhook");
        await database.ExecuteAsync(
            "INSERT INTO settings (Key, DecimalValue, TextValue, StringValue) VALUES (?, ?, ?, ?)",
            "payment-settings", 0m, JsonSerializer.Serialize(legacy), "");
        await database.CloseAsync();

        var migrated = await new SqliteSettingsStore(path).GetPaymentSettingsAsync();

        Assert.Equal("PayOS", migrated.QrProvider);
        Assert.False(migrated.QrEnabled);
        Assert.False(migrated.SplitCashQrEnabled);
        Assert.Equal("", migrated.QrMerchantAccount);
        Assert.Equal("", migrated.ProviderApiTokenReference);
        Assert.Equal("", migrated.ProviderMerchantAccountReference);
        Assert.Equal("", migrated.ProviderBankCode);
        Assert.Equal("", migrated.ProviderWebhookSecretReference);
        Assert.True(migrated.CashEnabled);
        Assert.True(migrated.CardEnabled);
    }

    [Fact]
    public async Task Payment_settings_require_at_least_one_enabled_method()
    {
        var store = new SqliteSettingsStore(Path.Combine(_dir, "disabled.db3"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SetPaymentSettingsAsync(new PaymentSettings(false, false, false, false)));
    }
}
