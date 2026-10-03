using System.Text.Json;
using Pos.Core;

namespace Pos.Core.Tests;

public sealed class LanBillEditIntentTests
{
    [Fact]
    public void Options_intent_roundtrip_preserves_exact_ids_and_selector()
    {
        var command = new LanChangeBillLineOptionsCommand(Guid.NewGuid(), "bill", 7, 2,
            new string('A', 64), [new("size", "large"), new("sugar", "less")]);
        var intent = LanBillEditIntent.ForLineOptions(command);
        var restored = JsonSerializer.Deserialize<LanBillEditIntent>(JsonSerializer.Serialize(intent))!;
        Assert.Equal(LanBillEditIntentKind.LineOptions, restored.Kind);
        Assert.Equal(command.CommandId, restored.CommandId);
        Assert.Equal(command.BillId, restored.BillId);
        Assert.Null(restored.Quantity);
        Assert.Null(restored.LineNote);
        Assert.Equal(command.ExpectedRevision, restored.LineOptions!.ExpectedRevision);
        Assert.Equal(command.LineIndex, restored.LineOptions.LineIndex);
        Assert.Equal(command.ExpectedLineFingerprint, restored.LineOptions.ExpectedLineFingerprint);
        Assert.Equal(command.Selections, restored.LineOptions.Selections);
    }

    [Fact]
    public void Existing_quantity_and_note_payloads_without_options_remain_readable()
    {
        var command = new LanChangeBillLineNoteCommand(Guid.NewGuid(), "bill", 1, 0, new string('B', 64), "note");
        var intent = LanBillEditIntent.ForLineNote(command);
        var json = JsonSerializer.Serialize(intent);
        var restored = JsonSerializer.Deserialize<LanBillEditIntent>(json)!;
        Assert.Equal(intent.CommandId, restored.CommandId);
        Assert.Equal(command, restored.LineNote);
        Assert.Null(restored.LineOptions);
        var quantity = LanBillEditIntent.ForQuantity(new(Guid.NewGuid(), "bill", 1, "tea", 1));
        Assert.Equal(quantity, JsonSerializer.Deserialize<LanBillEditIntent>(JsonSerializer.Serialize(quantity)));
    }
}
