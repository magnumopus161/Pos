using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class CupLabelTests
{
    [Fact]
    public void Cup_labels_expand_quantity_and_preserve_options_notes_and_table()
    {
        var cart = new Cart();
        cart.AttachDiningTable(new DiningTableSnapshot("t1", "Bàn 01", "a1", "Tầng trệt"));
        cart.AddConfigured(
            new Product("tea", "Trà sữa ô long", 50_000m, "Đồ uống"),
            [new CartSelectedOption("size", "Size", "l", "L", 5_000m), new CartSelectedOption("ice", "Đá", "less", "Ít đá", 0m)],
            "ít đường",
            quantity: 2);

        var labels = CupLabel.FromCart(cart, "ORD-1", new DateTimeOffset(2026, 9, 6, 10, 0, 0, TimeSpan.Zero));

        Assert.Equal(2, labels.Count);
        Assert.Equal("1/2", labels[0].SequenceLabel);
        Assert.Equal("2/2", labels[1].SequenceLabel);
        Assert.Equal("Bàn 01", labels[0].DiningTable);
        Assert.Contains("Size: L", labels[0].Options);
        Assert.Contains("Đá: Ít đá", labels[0].Options);
        Assert.Equal("ít đường", labels[0].Note);
        Assert.Contains("Trà sữa ô long", CupLabelRenderer.Render(labels[0], new LabelPrinterSettings(Enabled: true)));
    }

    [Fact]
    public async Task Sqlite_settings_persist_label_printer_configuration()
    {
        var path = Path.Combine(Path.GetTempPath(), "pos-label-settings-" + Guid.NewGuid().ToString("N") + ".db");
        var store = new SqliteSettingsStore(path);
        await store.SetLabelPrinterSettingsAsync(new LabelPrinterSettings(Enabled: true, DeviceName: "Tem E2E", Copies: 2, Width: 40));

        var reloaded = await new SqliteSettingsStore(path).GetLabelPrinterSettingsAsync();

        Assert.True(reloaded.Enabled);
        Assert.Equal("Tem E2E", reloaded.DeviceName);
        Assert.Equal(2, reloaded.Copies);
        Assert.Equal(40, reloaded.Width);
    }

    [Fact]
    public async Task File_preview_label_printer_writes_readable_labels_when_enabled()
    {
        var dir = Path.Combine(Path.GetTempPath(), "pos-labels-" + Guid.NewGuid().ToString("N"));
        var label = new CupLabel("ORD-2", 1, 1, "Latte", 1, ["Size: M"], "nóng", "Mang đi", DateTimeOffset.Now);

        await new FilePreviewCupLabelPrinter(dir).PrintAsync([label], new LabelPrinterSettings(Enabled: true));

        var file = Assert.Single(Directory.GetFiles(dir, "*.txt"));
        var text = await File.ReadAllTextAsync(file);
        Assert.Contains("TEM LY", text);
        Assert.Contains("Latte", text);
        Assert.Contains("Size: M", text);
    }
}
