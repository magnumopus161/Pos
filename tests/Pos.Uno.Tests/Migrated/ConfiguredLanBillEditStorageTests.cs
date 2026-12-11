using System.Text.Json.Nodes;
using Pos.Uno.Presentation;
using Pos.Uno.Services;
using Pos.Core;
using Xunit;

namespace Pos.Uno.Tests.Migrated;

public sealed class ConfiguredLanBillEditStorageTests
{
    private const string Key = "pos.lan.client.bill-edit-intent.v1";
    private static readonly string Pin = new('A', 64);
    private static ConfiguredLanClient Client(Storage storage, string? pin = null) =>
        new(["--lan-server=https://127.0.0.1:8443", "--lan-cert-sha256=" + (pin ?? Pin)], storage);
    private static LanBillEditIntent Options() => LanBillEditIntent.ForLineOptions(
        new(Guid.NewGuid(), "bill", 1, 0, new string('B', 64), [new("size", "large")]));

    [Fact]
    public async Task Split_roundtrip_preserves_selectors_and_blocks_changed_mixed_or_wrong_server_payload()
    {
        var storage = new Storage();
        var command = new LanSplitBillCommand(Guid.NewGuid(), "source", 2, "source-table", "source-observed",
            "target-table", "target-observed", [new(0, new string('B', 64), 1)]);
        using (var first = Client(storage)) await first.SavePendingBillEditAsync(LanBillEditIntent.ForSplit(command));
        using var restarted = Client(storage);
        var restored = (await restarted.LoadPendingBillEditAsync()).Intent!;
        Assert.Equal(8, (int)restored.Kind);
        Assert.Equal(command.CommandId, restored.CommandId);
        Assert.Equal(command.SourceBillId, restored.BillId);
        Assert.Equal(command.Lines, restored.Split!.Lines);
        await restarted.SavePendingBillEditAsync(restored);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            LanBillEditIntent.ForSplit(command with { Lines = [command.Lines[0] with { Quantity = 2 }] })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            restored with { Quantity = new(Guid.NewGuid(), "source", 1, "tea", 1) }));
        using (var wrongPin = Client(storage, new string('B', 64)))
            Assert.Equal(LanBillEditIntentLoadStatus.ServerMismatch, (await wrongPin.LoadPendingBillEditAsync()).Status);
        await restarted.ClearPendingBillEditAsync(Guid.NewGuid());
        Assert.Equal(LanBillEditIntentLoadStatus.Restored, (await restarted.LoadPendingBillEditAsync()).Status);
        await restarted.ClearPendingBillEditAsync(command.CommandId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            LanBillEditIntent.ForSplit(command with { Lines = [command.Lines[0], command.Lines[0]] })));
        Assert.Equal(LanBillEditIntentLoadStatus.None, (await restarted.LoadPendingBillEditAsync()).Status);
    }

    [Fact]
    public async Task Merge_roundtrip_preserves_two_bill_and_table_observations_and_rejects_mixed_payload()
    {
        var storage = new Storage();
        var command = new LanMergeBillCommand(Guid.NewGuid(), "source", 2, "target", 3, "source-table", "source-observed", "target-table", "target-observed");
        using (var first = Client(storage)) await first.SavePendingBillEditAsync(LanBillEditIntent.ForMerge(command));
        using var restarted = Client(storage);
        var restored = (await restarted.LoadPendingBillEditAsync()).Intent!;
        Assert.Equal(7, (int)restored.Kind);
        Assert.Equal(command, restored.Merge);
        Assert.Equal(command.SourceBillId, restored.BillId);
        await restarted.SavePendingBillEditAsync(restored);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            LanBillEditIntent.ForMerge(command with { ExpectedTargetRevision = 4 })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            restored with { Quantity = new(Guid.NewGuid(), "source", 1, "tea", 1) }));
        using (var wrongPin = Client(storage, new string('B', 64)))
            Assert.Equal(LanBillEditIntentLoadStatus.ServerMismatch, (await wrongPin.LoadPendingBillEditAsync()).Status);
        await restarted.ClearPendingBillEditAsync(Guid.NewGuid());
        Assert.Equal(LanBillEditIntentLoadStatus.Restored, (await restarted.LoadPendingBillEditAsync()).Status);
        await restarted.ClearPendingBillEditAsync(command.CommandId);
        Assert.Equal(LanBillEditIntentLoadStatus.None, (await restarted.LoadPendingBillEditAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            LanBillEditIntent.ForMerge(command with { TargetBillId = "source" })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            LanBillEditIntent.ForMerge(command with { TargetTableId = "source-table" })));
    }

    [Fact]
    public async Task Transfer_roundtrip_preserves_both_table_revisions_and_rejects_changed_or_mixed_payload()
    {
        var storage = new Storage();
        var command = new LanTransferBillCommand(Guid.NewGuid(), "bill", 2, "source", "source-observed", "target", "target-observed");
        using (var first = Client(storage)) await first.SavePendingBillEditAsync(LanBillEditIntent.ForTransfer(command));
        using var restarted = Client(storage);
        var restored = (await restarted.LoadPendingBillEditAsync()).Intent!;
        Assert.Equal(6, (int)restored.Kind);
        Assert.Equal(command, restored.Transfer);
        Assert.Equal(command.CommandId, restored.CommandId);
        await restarted.SavePendingBillEditAsync(restored);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            LanBillEditIntent.ForTransfer(command with { ExpectedTargetTableRevision = "changed" })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            restored with { Quantity = new(Guid.NewGuid(), "bill", 1, "tea", 1) }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            Options() with { Transfer = command }));
        using (var wrongPin = Client(storage, new string('B', 64)))
            Assert.Equal(LanBillEditIntentLoadStatus.ServerMismatch, (await wrongPin.LoadPendingBillEditAsync()).Status);
        await restarted.ClearPendingBillEditAsync(Guid.NewGuid());
        Assert.Equal(LanBillEditIntentLoadStatus.Restored, (await restarted.LoadPendingBillEditAsync()).Status);
        await restarted.ClearPendingBillEditAsync(command.CommandId);
        Assert.Equal(LanBillEditIntentLoadStatus.None, (await restarted.LoadPendingBillEditAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            LanBillEditIntent.ForTransfer(command with { TargetTableId = "source" })));
    }

    [Fact]
    public async Task Final_line_void_roundtrip_keeps_table_CAS_and_rejects_mixed_or_changed_payload()
    {
        var storage = new Storage();
        var command = new LanVoidFinalLineCommand(Guid.NewGuid(), "bill", 1, new string('B', 64), "table", "observed");
        var intent = LanBillEditIntent.ForFinalLineVoid(command);
        using (var first = Client(storage)) await first.SavePendingBillEditAsync(intent);
        using var restarted = Client(storage);
        var restored = (await restarted.LoadPendingBillEditAsync()).Intent!;
        Assert.Equal(LanBillEditIntentKind.FinalLineVoid, restored.Kind);
        Assert.Equal(command, restored.FinalLineVoid);
        Assert.Equal(command.BillId, restored.BillId);
        await restarted.SavePendingBillEditAsync(restored);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            LanBillEditIntent.ForFinalLineVoid(command with { ExpectedTableRevision = "changed" })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            restored with { Quantity = new(Guid.NewGuid(), "bill", 1, "tea", 1) }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            Options() with { FinalLineVoid = command }));
        await restarted.ClearPendingBillEditAsync(Guid.NewGuid());
        Assert.Equal(LanBillEditIntentLoadStatus.Restored, (await restarted.LoadPendingBillEditAsync()).Status);
        await restarted.ClearPendingBillEditAsync(command.CommandId);
        Assert.Equal(LanBillEditIntentLoadStatus.None, (await restarted.LoadPendingBillEditAsync()).Status);
    }

    [Fact]
    public async Task Restored_options_can_be_saved_again_and_clear_requires_exact_id()
    {
        var storage = new Storage();
        var intent = Options();
        using (var first = Client(storage)) await first.SavePendingBillEditAsync(intent);
        using var restarted = Client(storage);
        var loaded = await restarted.LoadPendingBillEditAsync();
        Assert.Equal(LanBillEditIntentLoadStatus.Restored, loaded.Status);
        Assert.Equal(intent.CommandId, loaded.Intent!.CommandId);
        Assert.Equal(intent.LineOptions!.Selections, loaded.Intent.LineOptions!.Selections);
        await restarted.SavePendingBillEditAsync(intent);
        await restarted.ClearPendingBillEditAsync(Guid.NewGuid());
        Assert.True(storage.Values.ContainsKey(Key));
        await restarted.ClearPendingBillEditAsync(intent.CommandId);
        Assert.Equal(LanBillEditIntentLoadStatus.None, (await restarted.LoadPendingBillEditAsync()).Status);
    }

    [Fact]
    public async Task Removal_intent_roundtrips_with_exclusive_type_and_exact_selector()
    {
        var storage = new Storage();
        var command = new LanRemoveBillLineCommand(Guid.NewGuid(), "bill", 4, 2, new string('D', 64));
        using (var first = Client(storage)) await first.SavePendingBillEditAsync(LanBillEditIntent.ForLineRemoval(command));
        using var restarted = Client(storage);
        var loaded = await restarted.LoadPendingBillEditAsync();
        Assert.Equal(LanBillEditIntentKind.LineRemoval, loaded.Intent!.Kind);
        Assert.Equal(command, loaded.Intent.LineRemoval);
        Assert.Null(loaded.Intent.Quantity);
        Assert.Null(loaded.Intent.LineNote);
        Assert.Null(loaded.Intent.LineOptions);
        await restarted.SavePendingBillEditAsync(loaded.Intent);
        await restarted.ClearPendingBillEditAsync(command.CommandId);
        Assert.Equal(LanBillEditIntentLoadStatus.None, (await restarted.LoadPendingBillEditAsync()).Status);
    }

    [Fact]
    public async Task Addition_roundtrip_keeps_exact_options_and_blocks_changed_or_mixed_intent()
    {
        var storage = new Storage();
        var command = new LanAddBillLineCommand(Guid.NewGuid(), "bill", 4, "tea", 2, "ít đá", [new("size", "large")]);
        using (var first = Client(storage)) await first.SavePendingBillEditAsync(LanBillEditIntent.ForLineAddition(command));
        using var restarted = Client(storage);
        var loaded = (await restarted.LoadPendingBillEditAsync()).Intent!;
        Assert.Equal(LanBillEditIntentKind.LineAddition, loaded.Kind);
        Assert.Equal(command.CommandId, loaded.CommandId);
        Assert.Equal(command.Selections, loaded.LineAddition!.Selections);
        Assert.Equal(command.Note, loaded.LineAddition.Note);
        await restarted.SavePendingBillEditAsync(loaded);
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            LanBillEditIntent.ForLineAddition(command with { Quantity = 3 })));
        await Assert.ThrowsAsync<InvalidOperationException>(() => restarted.SavePendingBillEditAsync(
            loaded with { LineRemoval = new(Guid.NewGuid(), "bill", 4, 0, new string('D', 64)) }));
        await restarted.ClearPendingBillEditAsync(Guid.NewGuid());
        Assert.Equal(LanBillEditIntentLoadStatus.Restored, (await restarted.LoadPendingBillEditAsync()).Status);
        await restarted.ClearPendingBillEditAsync(command.CommandId);
        Assert.Equal(LanBillEditIntentLoadStatus.None, (await restarted.LoadPendingBillEditAsync()).Status);
    }

    [Theory]
    [InlineData("malformed")]
    [InlineData("version")]
    [InlineData("mixed")]
    [InlineData("oversized")]
    [InlineData("pin")]
    [InlineData("endpoint")]
    public async Task Invalid_or_wrong_server_payload_cannot_be_overwritten_or_cleared(string corruption)
    {
        var storage = new Storage();
        var intent = Options();
        using var client = Client(storage);
        await client.SavePendingBillEditAsync(intent);
        var payload = JsonNode.Parse(storage.Values[Key])!.AsObject();
        switch (corruption)
        {
            case "version": payload["version"] = 999; break;
            case "mixed": payload["intent"]!["quantity"] = JsonNode.Parse("{\"commandId\":\"" + Guid.NewGuid() + "\",\"billId\":\"bill\",\"expectedRevision\":1,\"productId\":\"tea\",\"delta\":1}"); break;
            case "pin": payload["certificateSha256"] = new string('C', 64); break;
            case "endpoint": payload["endpoint"] = "https://127.0.0.2:8443/"; break;
        }
        storage.Values[Key] = corruption switch
        {
            "malformed" => "{",
            "oversized" => new string('x', 4097),
            _ => payload.ToJsonString()
        };
        var original = storage.Values[Key];
        Assert.Equal(corruption is "pin" or "endpoint" ? LanBillEditIntentLoadStatus.ServerMismatch : LanBillEditIntentLoadStatus.Invalid,
            (await client.LoadPendingBillEditAsync()).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SavePendingBillEditAsync(Options()));
        await client.ClearPendingBillEditAsync(intent.CommandId);
        Assert.Equal(original, storage.Values[Key]);
    }

    [Fact]
    public async Task Changed_selection_with_same_id_is_not_allowed_to_replace_pending_intent()
    {
        var storage = new Storage();
        using var client = Client(storage);
        var intent = Options();
        await client.SavePendingBillEditAsync(intent);
        var original = storage.Values[Key];
        var changed = LanBillEditIntent.ForLineOptions(intent.LineOptions! with { Selections = [new("size", "small")] });
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.SavePendingBillEditAsync(changed));
        Assert.Equal(original, storage.Values[Key]);
    }

    private sealed class Storage : IPosSecureStorage
    {
        public Dictionary<string, string> Values { get; } = [];
        public Task<string?> GetAsync(string key) => Task.FromResult(Values.GetValueOrDefault(key));
        public Task SetAsync(string key, string value) { Values[key] = value; return Task.CompletedTask; }
        public bool Remove(string key) => Values.Remove(key);
        public void RemoveAll() => Values.Clear();
    }
}