using System.Text;

namespace Pos.Core;

public sealed record LabelPrinterSettings(
    bool Enabled = false,
    string DeviceName = "File preview",
    int Copies = 1,
    int Width = 32)
{
    public LabelPrinterSettings Validate()
    {
        if (Copies is < 1 or > 10) throw new InvalidOperationException("Số bản in tem phải từ 1 đến 10.");
        if (Width is < 24 or > 64) throw new InvalidOperationException("Khổ tem phải từ 24 đến 64 ký tự.");
        return this with { DeviceName = string.IsNullOrWhiteSpace(DeviceName) ? "File preview" : DeviceName.Trim() };
    }
}

public sealed record CupLabel(
    string OrderCode,
    int Sequence,
    int TotalLabels,
    string ProductName,
    int Quantity,
    IReadOnlyList<string> Options,
    string Note,
    string DiningTable,
    DateTimeOffset CreatedAt)
{
    public string SequenceLabel => $"{Sequence}/{TotalLabels}";

    public static IReadOnlyList<CupLabel> FromCart(Cart cart, string orderCode, DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(orderCode)) throw new InvalidOperationException("Mã order không hợp lệ để in tem.");
        var expanded = new List<(CartLine Line, int Quantity)>();
        foreach (var line in cart.Lines)
        {
            for (var i = 0; i < line.Quantity; i++) expanded.Add((line, 1));
        }

        var total = expanded.Count;
        var result = new List<CupLabel>(total);
        for (var i = 0; i < expanded.Count; i++)
        {
            var line = expanded[i].Line;
            result.Add(new CupLabel(
                orderCode.Trim(),
                i + 1,
                total,
                line.Product.Name,
                1,
                LabelOptions(line),
                line.Note,
                cart.DiningTable?.TableName ?? "Mang đi",
                createdAt));
        }

        return result;
    }

    private static IReadOnlyList<string> LabelOptions(CartLine line)
    {
        if (line.ComboComponents.Count > 0)
        {
            return line.ComboComponents
                .Select(component => $"{component.SlotLabel}: {component.ProductName}{OptionSuffix(component.SelectedOptions)}{NoteSuffix(component.Note)}")
                .ToArray();
        }

        return line.SelectedOptions.Select(option => $"{option.GroupLabel}: {option.ValueLabel}").ToArray();
    }

    private static string OptionSuffix(IReadOnlyList<CartSelectedOption> options) => options.Count == 0
        ? ""
        : " (" + string.Join(", ", options.Select(option => option.ValueLabel)) + ")";

    private static string NoteSuffix(string note) => string.IsNullOrWhiteSpace(note) ? "" : $" - {note.Trim()}";
}

public static class CupLabelRenderer
{
    public static string Render(CupLabel label, LabelPrinterSettings settings)
    {
        settings = settings.Validate();
        var width = settings.Width;
        var sb = new StringBuilder();
        sb.AppendLine(Center("TEM LY", width));
        sb.AppendLine(new string('-', width));
        sb.AppendLine(Trim($"Order: {label.OrderCode}", width));
        sb.AppendLine(Trim($"Tem: {label.SequenceLabel}", width));
        sb.AppendLine(Trim($"Bàn: {label.DiningTable}", width));
        sb.AppendLine(new string('-', width));
        sb.AppendLine(Trim(label.ProductName, width));
        foreach (var option in label.Options) sb.AppendLine(Trim("+ " + option, width));
        if (!string.IsNullOrWhiteSpace(label.Note)) sb.AppendLine(Trim("Ghi chú: " + label.Note.Trim(), width));
        sb.AppendLine(new string('-', width));
        sb.AppendLine(label.CreatedAt.ToLocalTime().ToString("HH:mm dd/MM"));
        return sb.ToString();
    }

    private static string Center(string value, int width)
    {
        value = Trim(value, width);
        var left = Math.Max((width - value.Length) / 2, 0);
        return new string(' ', left) + value;
    }

    private static string Trim(string value, int width) => value.Length <= width ? value : value[..Math.Max(width - 1, 1)] + "…";
}

public interface ICupLabelPrinter
{
    Task PrintAsync(IReadOnlyList<CupLabel> labels, LabelPrinterSettings settings, CancellationToken cancellationToken = default);
}
