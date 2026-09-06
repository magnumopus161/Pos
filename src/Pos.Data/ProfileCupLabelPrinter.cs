using System.Net.Sockets;
using System.Text;
using Pos.Core;

namespace Pos.Data;

/// <summary>Dedicated label output. TCP requires a 203-dpi TSPL printer with UTF-8 font support.</summary>
public sealed class ProfileCupLabelPrinter(string previewFolder) : ICupLabelPrinter
{
    public async Task PrintAsync(IReadOnlyList<CupLabel> labels, LabelPrinterSettings settings, CancellationToken cancellationToken = default)
    {
        settings = settings.Validate();
        if (!settings.Enabled) throw new InvalidOperationException("Tính năng in tem ly đang tắt.");
        if (labels.Count == 0) throw new InvalidOperationException("Không có tem ly để in.");
        if (settings.Transport == LabelPrinterTransport.FilePreview)
        {
            await new FilePreviewCupLabelPrinter(previewFolder).PrintAsync(labels, settings, cancellationToken);
            return;
        }

        // Validate the entire batch before connecting: no partial output on layout errors.
        var payload = Encoding.UTF8.GetBytes(TsplLabelRenderer.Render(labels, settings));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        using var client = new TcpClient();
        try
        {
            await client.ConnectAsync(settings.Host, settings.Port, timeout.Token);
            await client.GetStream().WriteAsync(payload, timeout.Token);
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
        {
            throw new InvalidOperationException("Không xác nhận được gửi tem. Kiểm tra máy in trước khi in lại để tránh trùng tem.", ex);
        }
    }
}

public static class TsplLabelRenderer
{
    public static string Render(IReadOnlyList<CupLabel> labels, LabelPrinterSettings settings)
    {
        settings = settings.Validate();
        var result = new StringBuilder();
        // 203 dpi: approximately 8 dots/mm; font 0 uses 12x24-dot cells.
        var columns = Math.Min(settings.Width, (settings.WidthMm * 8 - 32) / 12);
        var maxRows = (settings.HeightMm * 8 - 32) / 28;
        foreach (var label in labels)
        {
            var lines = new[]
            {
                label.IsReprint ? "TEM LY - IN LẠI" : "TEM LY",
                $"Order: {label.OrderCode}", $"Tem: {label.SequenceLabel}", $"Bàn: {label.DiningTable}", label.ProductName
            }.Concat(label.Options).Concat(string.IsNullOrWhiteSpace(label.Note) ? [] : new[] { "Ghi chú: " + label.Note })
                .Concat([label.CreatedAt.ToString("HH:mm dd/MM")])
                .SelectMany(text => CupLabelRenderer.Wrap(SafeText(text), columns)).ToArray();
            if (lines.Length > maxRows)
                throw new InvalidOperationException("Nội dung vượt khổ tem. Tăng chiều cao tem trước khi in; không cắt mất tùy chọn/ghi chú.");
            result.Append($"SIZE {settings.WidthMm} mm,{settings.HeightMm} mm\r\nGAP 2 mm,0 mm\r\nDIRECTION 1\r\nCODEPAGE UTF-8\r\nCLS\r\n");
            for (var index = 0; index < lines.Length; index++)
                result.Append($"TEXT 16,{16 + index * 28},\"0\",0,1,1,\"{lines[index]}\"\r\n");
            result.Append($"PRINT 1,{settings.Copies}\r\n");
        }
        return result.ToString();
    }

    private static string SafeText(string value) => new(value.Select(character =>
        char.IsControl(character) ? ' ' : character is '"' or '\\' ? '\'' : character).ToArray());
}
