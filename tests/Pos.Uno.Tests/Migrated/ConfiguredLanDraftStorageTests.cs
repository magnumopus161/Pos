using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;

namespace Pos.Uno.Tests.Migrated;

public sealed class ConfiguredLanDraftStorageTests
{
    private const string Key = "pos.lan.client.draft-intent.v1";
    private const string Actor = "cashier", Shift = "shift";
    private static ConfiguredLanClient Client(Storage storage, char pin = 'A', int port = 8443) =>
        new([$"--lan-server=https://127.0.0.1:{port}", "--lan-cert-sha256=" + new string(pin, 64)], storage);
    private static LanSaveDraftBillCommand Command() => new(Guid.NewGuid(),
        [new("tea", 2, [new("size", "large")], "ít đá")]);
    private static string Json(LanSaveDraftBillCommand? command) => JsonSerializer.Serialize(command);

    [Fact]
    public async Task Restart_restores_exact_lists_and_repeat_does_not_rewrite_or_clear_unknown_intent()
    {
        var storage = new Storage(); var command = Command();
        using (var first = Client(storage)) await first.SavePendingDraftBillAsync(command, Actor, Shift);
        var original = storage.Values[Key];
        using var restarted = Client(storage);
        var restored = await restarted.LoadPendingDraftBillAsync(Actor, Shift);
        Assert.Equal(LanDraftBillIntentLoadStatus.Restored, restored.Status);
        Assert.Equal(Json(command), Json(restored.Command));
        await restarted.SavePendingDraftBillAsync(restored.Command!, Actor, Shift); // new list references, same JSON
        Assert.Equal(original, storage.Values[Key]);
        Assert.Equal(1, storage.Sets);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingDraftBillAsync(command with { CommandId = Guid.NewGuid() }, Actor, Shift));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingDraftBillAsync(command with { Lines = [command.Lines[0] with { Note = "changed" }] }, Actor, Shift));
        await restarted.ClearPendingDraftBillAsync(Guid.NewGuid(), Actor, Shift);
        Assert.Equal(original, storage.Values[Key]);
        await restarted.ClearPendingDraftBillAsync(command.CommandId, Actor, Shift);
        Assert.Equal(LanDraftBillIntentLoadStatus.None, (await restarted.LoadPendingDraftBillAsync(Actor, Shift)).Status);
    }

    [Theory]
    [InlineData('B', 8443)] [InlineData('A', 8444)]
    public async Task Server_or_pin_mismatch_preserves_exact_payload(char pin, int port)
    {
        var storage = new Storage(); var command = Command();
        using (var first = Client(storage)) await first.SavePendingDraftBillAsync(command, Actor, Shift);
        var original = storage.Values[Key]; using var wrong = Client(storage, pin, port);
        Assert.Equal(LanDraftBillIntentLoadStatus.ServerMismatch, (await wrong.LoadPendingDraftBillAsync(Actor, Shift)).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => wrong.SavePendingDraftBillAsync(command, Actor, Shift));
        await wrong.ClearPendingDraftBillAsync(command.CommandId, Actor, Shift);
        Assert.Equal(original, storage.Values[Key]);
    }

    [Theory]
    [InlineData("other", Shift)] [InlineData(Actor, "other-shift")] [InlineData("", Shift)]
    public async Task Actor_or_shift_mismatch_blocks_overwrite_and_clear(string actor, string shift)
    {
        var storage = new Storage(); var command = Command(); using var client = Client(storage);
        await client.SavePendingDraftBillAsync(command, Actor, Shift); var original = storage.Values[Key];
        Assert.Equal(LanDraftBillIntentLoadStatus.ActorMismatch, (await client.LoadPendingDraftBillAsync(actor, shift)).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SavePendingDraftBillAsync(command, actor, shift));
        await client.ClearPendingDraftBillAsync(command.CommandId, actor, shift);
        Assert.Equal(original, storage.Values[Key]);
    }

    [Theory]
    [InlineData("json")] [InlineData("version")] [InlineData("quantity")] [InlineData("pin")]
    [InlineData("oversized")] [InlineData("whitespace")]
    [InlineData("unknown-command")] [InlineData("unknown-line")] [InlineData("unknown-discount")]
    [InlineData("unknown-selection")]
    public async Task Invalid_payload_is_support_blocked_not_absent(string kind)
    {
        var storage = new Storage(); var command = Command(); using var client = Client(storage);
        await client.SavePendingDraftBillAsync(command, Actor, Shift);
        var payload = JsonNode.Parse(storage.Values[Key])!;
        if (kind == "version") payload["version"] = 99;
        if (kind == "quantity") payload["command"]!["lines"]![0]!["quantity"] = 0;
        if (kind == "pin") payload["certificateSha256"] = new string('X', 64);
        if (kind == "unknown-command") payload["command"]!["total"] = 38_880m;
        if (kind == "unknown-line") payload["command"]!["lines"]![0]!["preparationStatus"] = "Sent";
        if (kind == "unknown-selection") payload["command"]!["lines"]![0]!["selections"]![0]!["price"] = 5_000m;
        if (kind == "unknown-discount") payload["command"]!["discounts"] = new JsonArray(new JsonObject
        {
            ["kind"] = 0, ["value"] = 10m, ["reason"] = "manual", ["approvedBy"] = "manager"
        });
        storage.Values[Key] = kind switch { "json" => "{", "oversized" => new string('x', 65537), "whitespace" => " ", _ => payload.ToJsonString() };
        var original = storage.Values[Key];
        Assert.Equal(LanDraftBillIntentLoadStatus.Invalid, (await client.LoadPendingDraftBillAsync(Actor, Shift)).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SavePendingDraftBillAsync(command, Actor, Shift));
        await client.ClearPendingDraftBillAsync(command.CommandId, Actor, Shift);
        Assert.Equal(original, storage.Values[Key]);
    }

    [Fact]
    public async Task Caller_mutation_during_storage_await_cannot_change_frozen_intent()
    {
        var storage = new Storage { BlockRead = true };
        using var client = Client(storage);
        var selections = new List<LanDraftBillOptionSelection> { new("size", "large") };
        var lines = new List<LanDraftBillLine> { new("tea", 2, selections, "original") };
        var command = new LanSaveDraftBillCommand(Guid.NewGuid(), lines); var original = Json(command);
        var save = client.SavePendingDraftBillAsync(command, Actor, Shift);
        await storage.ReadEntered.Task;
        selections.Clear(); lines.Clear(); storage.ReadReleased.SetResult();
        await save; storage.BlockRead = false;
        Assert.Equal(original, Json((await client.LoadPendingDraftBillAsync(Actor, Shift)).Command));
    }

    [Fact]
    public async Task Concurrent_wrapper_saves_do_not_replace_pending_intent()
    {
        var storage = new Storage(); using var first = Client(storage); using var second = Client(storage);
        var one = Command(); var two = Command();
        async Task<bool> Save(ConfiguredLanClient client, LanSaveDraftBillCommand command)
        { try { await client.SavePendingDraftBillAsync(command, Actor, Shift); return true; } catch (InvalidOperationException) { return false; } }
        var results = await Task.WhenAll(Save(first, one), Save(second, two));
        Assert.Single(results, result => result);
        Assert.Equal(Json(results[0] ? one : two), Json((await first.LoadPendingDraftBillAsync(Actor, Shift)).Command));
    }

    [Fact]
    public async Task Read_and_write_storage_failures_never_report_absent_or_success()
    {
        var storage = new Storage { FailRead = true }; using var client = Client(storage);
        Assert.Equal(LanDraftBillIntentLoadStatus.Invalid, (await client.LoadPendingDraftBillAsync(Actor, Shift)).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SavePendingDraftBillAsync(Command(), Actor, Shift));
        storage.FailRead = false; storage.FailWrite = true;
        await Assert.ThrowsAsync<IOException>(() => client.SavePendingDraftBillAsync(Command(), Actor, Shift));
        Assert.Empty(storage.Values);
    }

    [Fact]
    public async Task UTF8_envelope_and_command_are_bounded_before_storage()
    {
        var storage = new Storage(); using var client = Client(storage);
        var command = Command() with { Lines = Enumerable.Range(0, 32).Select(index =>
            new LanDraftBillLine("tea" + index, 1, [], new string('界', 500))).ToArray() };
        // JSON escaping consumes bytes too; all individual fields satisfy validation, total payload does not.
        Assert.True(LanDraftBillValidation.IsValid(command));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SavePendingDraftBillAsync(command, Actor, Shift));
        Assert.Empty(storage.Values);
    }

    private sealed class Storage : IPosSecureStorage
    {
        public Dictionary<string, string> Values { get; } = [];
        public int Sets { get; private set; }
        public bool FailRead, FailWrite, BlockRead;
        public TaskCompletionSource ReadEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource ReadReleased { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<string?> GetAsync(string key)
        {
            if (FailRead) throw new IOException("storage read unavailable");
            if (BlockRead) { ReadEntered.TrySetResult(); await ReadReleased.Task; }
            return Values.GetValueOrDefault(key);
        }
        public async Task SetAsync(string key, string value)
        { await Task.Yield(); if (FailWrite) throw new IOException("storage write unavailable"); Values[key] = value; Sets++; }
        public bool Remove(string key) => Values.Remove(key);
        public void RemoveAll() => Values.Clear();
    }
}