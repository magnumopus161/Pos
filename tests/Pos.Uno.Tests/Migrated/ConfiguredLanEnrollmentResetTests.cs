using Pos.Core;
using Pos.Uno.Presentation;
using Pos.Uno.Services;

namespace Pos.Uno.Tests.Migrated;

public sealed class ConfiguredLanEnrollmentResetTests
{
    private static readonly string[] IntentKeys =
    [
        "pos.lan.client.cash-intent.v1", "pos.lan.client.release-payment-intent.v1", "pos.lan.client.bill-edit-intent.v1",
        "pos.lan.client.checkout-intent.v1", "pos.lan.client.qr-intent.v1", "pos.lan.client.draft-intent.v1"
    ];

    private static Storage Paired()
    {
        var storage = new Storage();
        storage.Values["pos.lan.client.endpoint.v1"] = "https://192.168.1.10:8443/";
        storage.Values["pos.lan.client.pin.v1"] = new string('A', 64);
        return storage;
    }

    [Fact]
    public async Task Reset_forgets_endpoint_and_pin_when_nothing_is_pending()
    {
        var storage = Paired();
        using var client = new ConfiguredLanClient([], storage);
        var result = await ((IUnoLanClientEnrollment)client).ResetAsync();
        Assert.True(result.Success);
        Assert.Empty(storage.Values);
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)] [InlineData(3)] [InlineData(4)] [InlineData(5)]
    public async Task Any_unresolved_command_intent_blocks_reset_and_preserves_everything(int index)
    {
        var storage = Paired();
        // Even an unreadable/garbage payload must block: it may hide a committed payment.
        storage.Values[IntentKeys[index]] = "{not-valid-json";
        var before = storage.Values.ToDictionary(item => item.Key, item => item.Value);
        using var client = new ConfiguredLanClient([], storage);
        var result = await ((IUnoLanClientEnrollment)client).ResetAsync();
        Assert.False(result.Success);
        Assert.Contains("chưa được máy chủ xác nhận", result.Error);
        Assert.Equal(before, storage.Values);
    }

    [Fact]
    public async Task Unreadable_storage_blocks_reset_instead_of_assuming_nothing_is_pending()
    {
        var storage = Paired();
        storage.FailRead = true;
        using var client = new ConfiguredLanClient([], storage);
        var result = await ((IUnoLanClientEnrollment)client).ResetAsync();
        Assert.False(result.Success);
        storage.FailRead = false;
        Assert.Equal(2, storage.Values.Count);
    }

    [Fact]
    public async Task A_launch_argument_pairing_cannot_be_reset_from_the_app()
    {
        var storage = Paired();
        using var client = new ConfiguredLanClient(["--lan-server=https://127.0.0.1:8443", "--lan-cert-sha256=" + new string('B', 64)], storage);
        var result = await ((IUnoLanClientEnrollment)client).ResetAsync();
        Assert.False(result.Success);
        Assert.Equal(2, storage.Values.Count);
    }

    private sealed class Storage : IPosSecureStorage
    {
        public Dictionary<string, string> Values { get; } = [];
        public bool FailRead;
        public Task<string?> GetAsync(string key) =>
            FailRead ? throw new IOException("storage read unavailable") : Task.FromResult(Values.GetValueOrDefault(key));
        public Task SetAsync(string key, string value) { Values[key] = value; return Task.CompletedTask; }
        public bool Remove(string key) => Values.Remove(key);
        public void RemoveAll() => Values.Clear();
    }
}