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
    public void Selected_line_reprint_preserves_global_numbering_and_does_not_change_cart()
    {
        var cart = new Cart();
        cart.AddConfigured(new Product("a", "Trà", 10_000m, "Trà"), [], quantity: 2);
        cart.Add(new Product("b", "Cafe", 20_000m, "Cafe"));
        var before = cart.PaymentSnapshotKey();
        var label = Assert.Single(CupLabel.ForLine(cart, cart.Lines[1], "ORD-1", DateTimeOffset.Now, true));
        Assert.Equal("3/3", label.SequenceLabel);
        Assert.True(label.IsReprint);
        Assert.Contains("IN LẠI", CupLabelRenderer.Render(label, new()));
        Assert.Equal(before, cart.PaymentSnapshotKey());
        Assert.Null(cart.OrderCode);
    }

    [Fact]
    public void Combo_emits_one_label_per_component_per_quantity_with_its_own_options()
    {
        var cart = new Cart();
        cart.AddCombo(new ComboProduct("combo", "Hai ly", 50_000m, 0),
            [new CartComboComponent("drink", "Ly", "tea", "Trà", 20_000m,
                [new CartSelectedOption("size", "Size", "l", "L", 0m)], "ít đá"),
             new CartComboComponent("drink", "Ly", "coffee", "Cafe", 30_000m, Note: "nóng", SlotIndex: 1)],
            "mang đi", 2);
        var labels = CupLabel.FromCart(cart, "ORD-1", DateTimeOffset.Now);
        Assert.Equal(4, labels.Count);
        Assert.Equal(2, labels.Count(label => label.ProductName == "Trà"));
        Assert.All(labels.Where(label => label.ProductName == "Trà"), label =>
        {
            Assert.Contains("Size: L", label.Options);
            Assert.Contains("ít đá", label.Note);
        });
        Assert.Equal("4/4", labels.Last().SequenceLabel);
    }

    [Fact]
    public void Renderer_wraps_long_notes_instead_of_discarding_content()
    {
        var note = new string('x', 80) + "ALLERGY";
        var label = new CupLabel("ORD-1", 1, 1, "Tea", 1, [], note, "Mang đi", DateTimeOffset.Now);
        var rendered = CupLabelRenderer.Render(label, new());
        Assert.Contains(note, rendered.Replace(Environment.NewLine, ""));
    }

    [Fact]
    public async Task Tcp_profile_sends_labels_to_dedicated_endpoint_and_persists_settings()
    {
        using var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        var settings = new LabelPrinterSettings(true, "Label TCP", Copies: 2,
            Transport: LabelPrinterTransport.TsplTcp, Host: "127.0.0.1", Port: port);
        var label = new CupLabel("ORD-1", 1, 1, "Tea", 1, ["Size: L"], "", "Mang đi", DateTimeOffset.Now) { IsReprint = true };
        var receive = listener.AcceptTcpClientAsync();
        await new ProfileCupLabelPrinter(Path.GetTempPath()).PrintAsync([label], settings);
        using var client = await receive.WaitAsync(TimeSpan.FromSeconds(5));
        using var reader = new StreamReader(client.GetStream());
        var payload = await reader.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Contains("CODEPAGE UTF-8", payload);
        Assert.Contains("IN LẠI", payload);
        Assert.Contains("PRINT 1,2", payload);
        var path = Path.Combine(Path.GetTempPath(), $"label-profile-{Guid.NewGuid():N}.db");
        await new SqliteSettingsStore(path).SetLabelPrinterSettingsAsync(settings);
        Assert.Equal(settings, await new SqliteSettingsStore(path).GetLabelPrinterSettingsAsync());
    }

    [Fact]
    public async Task Disabled_invalid_and_overflowing_labels_do_not_send()
    {
        var label = new CupLabel("ORD-1", 1, 1, "Tea", 1, [], new string('x', 2000), "Mang đi", DateTimeOffset.Now);
        var settings = new LabelPrinterSettings(true, Transport: LabelPrinterTransport.TsplTcp, Host: "127.0.0.1");
        Assert.Throws<InvalidOperationException>(() => (settings with { Port = 0 }).Validate());
        Assert.Throws<InvalidOperationException>(() => TsplLabelRenderer.Render([label], settings));
        await Assert.ThrowsAsync<InvalidOperationException>(() => new ProfileCupLabelPrinter(Path.GetTempPath())
            .PrintAsync([label], settings with { Enabled = false }));
        var safe = TsplLabelRenderer.Render([label with { Note = "\"\r\nCLS\r\n\"" }], settings);
        Assert.Equal(1, safe.Split("\r\nCLS\r\n").Length - 1);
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
