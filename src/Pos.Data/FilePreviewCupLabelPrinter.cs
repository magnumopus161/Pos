using System.Text;
using Pos.Core;

namespace Pos.Data;

public sealed class FilePreviewCupLabelPrinter(string folder) : ICupLabelPrinter
{
    public async Task PrintAsync(IReadOnlyList<CupLabel> labels, LabelPrinterSettings settings, CancellationToken cancellationToken = default)
    {
        settings = settings.Validate();
        if (!settings.Enabled) throw new InvalidOperationException("Tính năng in tem ly đang tắt.");
        if (labels.Count == 0) throw new InvalidOperationException("Không có tem ly để in.");

        Directory.CreateDirectory(folder);
        var safeOrderCode = labels[0].OrderCode.Replace('/', '-').Replace('\\', '-');
        var path = Path.Combine(folder, $"{safeOrderCode}-labels-{DateTimeOffset.Now:yyyyMMddHHmmssfff}.txt");
        var sb = new StringBuilder();
        for (var copy = 1; copy <= settings.Copies; copy++)
        {
            if (settings.Copies > 1) sb.AppendLine($"BẢN {copy}/{settings.Copies}");
            foreach (var label in labels)
            {
                sb.AppendLine(CupLabelRenderer.Render(label, settings));
                sb.AppendLine();
            }
        }

        await File.WriteAllTextAsync(path, sb.ToString(), Encoding.UTF8, cancellationToken);
    }
}
