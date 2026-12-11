using System.Text.Json.Nodes;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;
using Xunit;

namespace Pos.Uno.Tests.Migrated;

public sealed class ConfiguredLanCheckoutStorageTests
{
    private const string Key = "pos.lan.client.checkout-intent.v1";
    private static ConfiguredLanClient Client(Storage storage, char pin = 'A', int port = 8443) =>
        new([$"--lan-server=https://127.0.0.1:{port}", "--lan-cert-sha256=" + new string(pin, 64)], storage);
    private static LanCheckoutPaymentCommand Command() => new(Guid.NewGuid(), "bill", 2,
        new(10000, 15000, 11600, "EDC-1"), ConfirmedIndependentEdc: true);

    [Fact]
    public async Task Restart_restores_exact_intent_and_only_matching_id_clears()
    {
        var storage = new Storage();
        var command = Command();
        using (var first = Client(storage)) await first.SavePendingCheckoutIntentAsync(command);
        using var restarted = Client(storage);
        Assert.Equal(command, (await restarted.LoadPendingCheckoutIntentAsync()).Command);
        await restarted.SavePendingCheckoutIntentAsync(command);
        var original = storage.Values[Key];
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingCheckoutIntentAsync(command with { Note = "changed" }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingCheckoutIntentAsync(command with { CommandId = Guid.NewGuid() }));
        Assert.Equal(original, storage.Values[Key]);
        await restarted.ClearPendingCheckoutIntentAsync(Guid.NewGuid());
        Assert.Equal(command, (await restarted.LoadPendingCheckoutIntentAsync()).Command);
        await restarted.ClearPendingCheckoutIntentAsync(command.CommandId);
        Assert.Equal(LanCheckoutPaymentIntentLoadStatus.None, (await restarted.LoadPendingCheckoutIntentAsync()).Status);
    }

    [Theory]
    [InlineData('B', 8443)]
    [InlineData('A', 8444)]
    public async Task Wrong_binding_blocks_overwrite_and_clear(char pin, int port)
    {
        var storage = new Storage();
        var command = Command();
        using (var first = Client(storage)) await first.SavePendingCheckoutIntentAsync(command);
        var original = storage.Values[Key];
        using var wrong = Client(storage, pin, port);
        Assert.Equal(LanCheckoutPaymentIntentLoadStatus.ServerMismatch, (await wrong.LoadPendingCheckoutIntentAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => wrong.SavePendingCheckoutIntentAsync(command));
        await wrong.ClearPendingCheckoutIntentAsync(command.CommandId);
        Assert.Equal(original, storage.Values[Key]);
    }

    [Theory]
    [InlineData("json")]
    [InlineData("version")]
    [InlineData("confirmation")]
    [InlineData("oversized")]
    public async Task Invalid_payload_is_support_blocked(string kind)
    {
        var storage = new Storage();
        using var client = Client(storage);
        var command = Command();
        await client.SavePendingCheckoutIntentAsync(command);
        var payload = JsonNode.Parse(storage.Values[Key])!;
        if (kind == "version") payload["version"] = 99;
        if (kind == "confirmation") payload["command"]!["confirmedIndependentEdc"] = false;
        storage.Values[Key] = kind switch { "json" => "{", "oversized" => new string('x', 4097), _ => payload.ToJsonString() };
        var original = storage.Values[Key];
        Assert.Equal(LanCheckoutPaymentIntentLoadStatus.Invalid, (await client.LoadPendingCheckoutIntentAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SavePendingCheckoutIntentAsync(command));
        await client.ClearPendingCheckoutIntentAsync(command.CommandId);
        Assert.Equal(original, storage.Values[Key]);
    }

    [Fact]
    public async Task Concurrent_saves_cannot_replace_another_pending_command()
    {
        var storage = new Storage();
        using var client = Client(storage);
        var first = Command();
        var second = Command();
        async Task<bool> Save(LanCheckoutPaymentCommand command)
        {
            try { await client.SavePendingCheckoutIntentAsync(command); return true; }
            catch (InvalidOperationException) { return false; }
        }
        var results = await Task.WhenAll(Save(first), Save(second));
        Assert.Single(results, x => x);
        Assert.Equal(results[0] ? first : second, (await client.LoadPendingCheckoutIntentAsync()).Command);
    }

    private sealed class Storage : IPosSecureStorage
    {
        public Dictionary<string, string> Values { get; } = [];
        public Task<string?> GetAsync(string key) => Task.FromResult(Values.GetValueOrDefault(key));
        public async Task SetAsync(string key, string value) { await Task.Yield(); Values[key] = value; }
        public bool Remove(string key) => Values.Remove(key);
        public void RemoveAll() => Values.Clear();
    }
}