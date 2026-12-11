using System.Text.Json.Nodes;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;
using Xunit;

namespace Pos.Uno.Tests.Migrated;

public sealed class ConfiguredLanQrStorageTests
{
    private const string Key = "pos.lan.client.qr-intent.v1";
    private static ConfiguredLanClient Client(Storage storage, char pin = 'A', int port = 8443) =>
        new([$"--lan-server=https://127.0.0.1:{port}", "--lan-cert-sha256=" + new string(pin, 64)], storage);
    private static LanCreateQrPaymentCommand Command() => new(Guid.NewGuid(), "bill", 2);

    [Fact]
    public async Task Restart_restores_exact_intent_and_only_matching_id_clears()
    {
        var storage = new Storage();
        var command = Command();
        using (var first = Client(storage)) await first.SavePendingQrIntentAsync(command);
        using var restarted = Client(storage);
        Assert.Equal(command, (await restarted.LoadPendingQrIntentAsync()).Command);
        await restarted.SavePendingQrIntentAsync(command);
        var original = storage.Values[Key];
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingQrIntentAsync(command with { ExpectedBillRevision = 3 }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingQrIntentAsync(command with { CommandId = Guid.NewGuid() }));
        Assert.Equal(original, storage.Values[Key]);
        await restarted.ClearPendingQrIntentAsync(Guid.NewGuid());
        Assert.Equal(command, (await restarted.LoadPendingQrIntentAsync()).Command);
        await restarted.ClearPendingQrIntentAsync(command.CommandId);
        Assert.Equal(LanQrPaymentIntentLoadStatus.None, (await restarted.LoadPendingQrIntentAsync()).Status);
    }

    [Theory]
    [InlineData('B', 8443)]
    [InlineData('A', 8444)]
    public async Task Wrong_binding_blocks_overwrite_and_clear(char pin, int port)
    {
        var storage = new Storage();
        var command = Command();
        using (var first = Client(storage)) await first.SavePendingQrIntentAsync(command);
        var original = storage.Values[Key];
        using var wrong = Client(storage, pin, port);
        Assert.Equal(LanQrPaymentIntentLoadStatus.ServerMismatch, (await wrong.LoadPendingQrIntentAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => wrong.SavePendingQrIntentAsync(command));
        await wrong.ClearPendingQrIntentAsync(command.CommandId);
        Assert.Equal(original, storage.Values[Key]);
    }

    [Theory]
    [InlineData("json")]
    [InlineData("version")]
    [InlineData("empty")]
    [InlineData("oversized")]
    public async Task Invalid_payload_is_support_blocked(string kind)
    {
        var storage = new Storage();
        using var client = Client(storage);
        var command = Command();
        await client.SavePendingQrIntentAsync(command);
        var payload = JsonNode.Parse(storage.Values[Key])!;
        if (kind == "version") payload["Version"] = 99;
        
        storage.Values[Key] = kind switch { "json" => "{", "empty" => "", "oversized" => new string('x', 4097), _ => payload.ToJsonString() };
        var original = storage.Values[Key];
        Assert.Equal(LanQrPaymentIntentLoadStatus.Invalid, (await client.LoadPendingQrIntentAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SavePendingQrIntentAsync(command));
        await client.ClearPendingQrIntentAsync(command.CommandId);
        Assert.Equal(original, storage.Values[Key]);
    }

    [Fact]
    public async Task Concurrent_saves_cannot_replace_another_pending_command()
    {
        var storage = new Storage();
        using var client = Client(storage);
        var first = Command();
        var second = Command();
        async Task<bool> Save(LanCreateQrPaymentCommand command)
        {
            try { await client.SavePendingQrIntentAsync(command); return true; }
            catch (InvalidOperationException) { return false; }
        }
        var results = await Task.WhenAll(Save(first), Save(second));
        Assert.Single(results, x => x);
        Assert.Equal(results[0] ? first : second, (await client.LoadPendingQrIntentAsync()).Command);
    }

    [Fact]
    public async Task Storage_read_failure_blocks_save_and_clear_without_erasing_payload()
    {
        var storage = new Storage();
        using var client = Client(storage);
        var command = Command();
        await client.SavePendingQrIntentAsync(command);
        var original = storage.Values[Key];
        storage.FailReads = true;
        Assert.Equal(LanQrPaymentIntentLoadStatus.Invalid, (await client.LoadPendingQrIntentAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SavePendingQrIntentAsync(command));
        await client.ClearPendingQrIntentAsync(command.CommandId);
        Assert.Equal(original, storage.Values[Key]);
    }

    [Fact]
    public async Task Storage_write_failure_does_not_fabricate_pending_intent()
    {
        var storage = new Storage { FailWrites = true };
        using var client = Client(storage);
        await Assert.ThrowsAsync<IOException>(() => client.SavePendingQrIntentAsync(Command()));
        Assert.Equal(LanQrPaymentIntentLoadStatus.None, (await client.LoadPendingQrIntentAsync()).Status);
        Assert.Empty(storage.Values);
    }

    private sealed class Storage : IPosSecureStorage
    {
        public Dictionary<string, string> Values { get; } = [];
        public bool FailReads { get; set; }
        public bool FailWrites { get; set; }
        public Task<string?> GetAsync(string key) => FailReads
            ? throw new IOException("storage unavailable") : Task.FromResult(Values.GetValueOrDefault(key));
        public async Task SetAsync(string key, string value)
        {
            await Task.Yield();
            if (FailWrites) throw new IOException("storage write failed");
            Values[key] = value;
        }
        public bool Remove(string key) => Values.Remove(key);
        public void RemoveAll() => Values.Clear();
    }
}