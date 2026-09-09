using System.Text;

namespace Pos.Core;

public enum LabelPrinterTransport { FilePreview, TsplTcp }

public sealed record LabelPrinterSettings(
    bool Enabled = false,
    string DeviceName = "File preview",
    int Copies = 1,
    int Width = 32,
    LabelPrinterTransport Transport = LabelPrinterTransport.FilePreview,
    string Host = "",
    int Port = 9100,
    int WidthMm = 60,
    int HeightMm = 80)
{
    public LabelPrinterSettings Validate()
    {
        if (Copies is < 1 or > 10) throw new InvalidOperationException("Số bản in tem phải từ 1 đến 10.");
        if (Width is < 24 or > 64) throw new InvalidOperationException("Khổ tem phải từ 24 đến 64 ký tự.");
        if (!Enum.IsDefined(Transport)) throw new InvalidOperationException("Loại máy in tem không hợp lệ.");
        if (Transport == LabelPrinterTransport.TsplTcp &&
            (Uri.CheckHostName(Host.Trim()) == UriHostNameType.Unknown || Port is < 1 or > 65535))
            throw new InvalidOperationException("Địa chỉ hoặc cổng máy in tem không hợp lệ.");
        if (WidthMm is < 40 or > 100 || HeightMm is < 40 or > 150)
            throw new InvalidOperationException("Khổ tem phải rộng 40–100 mm, cao 40–150 mm.");
        return this with { DeviceName = string.IsNullOrWhiteSpace(DeviceName) ? "File preview" : DeviceName.Trim(), Host = Host.Trim() };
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
    public bool IsReprint { get; init; }
    public int SourceLineIndex { get; init; }
    public string SequenceLabel => $"{Sequence}/{TotalLabels}";

    public static IReadOnlyList<CupLabel> FromCart(Cart cart, string orderCode, DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(orderCode)) throw new InvalidOperationException("Mã order không hợp lệ để in tem.");
        var result = new List<CupLabel>();
        for (var index = 0; index < cart.Lines.Count; index++)
        {
            var line = cart.Lines[index];
            for (var copy = 0; copy < line.Quantity; copy++)
            {
                if (line.IsCombo)
                {
                    foreach (var component in line.ComboComponents)
                        result.Add(new CupLabel(orderCode.Trim(), 0, 0, component.ProductName, 1,
                            component.SelectedOptions.Select(option => $"{option.GroupLabel}: {option.ValueLabel}").ToArray(),
                            string.Join(" · ", new[] { line.Note, component.Note }.Where(note => !string.IsNullOrWhiteSpace(note))),
                            cart.DiningTable?.TableName ?? "Mang đi", createdAt) { SourceLineIndex = index });
                }
                else
                    result.Add(new CupLabel(orderCode.Trim(), 0, 0, line.Product.Name, 1, LabelOptions(line),
                        line.Note, cart.DiningTable?.TableName ?? "Mang đi", createdAt) { SourceLineIndex = index });
            }
        }
        return result.Select((label, index) => label with { Sequence = index + 1, TotalLabels = result.Count }).ToArray();
    }

    public static IReadOnlyList<CupLabel> ForLine(Cart cart, CartLine line, string orderCode, DateTimeOffset createdAt, bool reprint = false)
    {
        var index = cart.Lines.ToList().IndexOf(line);
        if (index < 0) throw new InvalidOperationException("Dòng món không còn trong giỏ.");
        return FromCart(cart, orderCode, createdAt).Where(label => label.SourceLineIndex == index)
            .Select(label => label with { IsReprint = reprint }).ToArray();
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
        sb.AppendLine(Center(label.IsReprint ? "TEM LY · IN LẠI" : "TEM LY", width));
        sb.AppendLine(new string('-', width));
        sb.AppendLine(Trim($"Order: {label.OrderCode}", width));
        sb.AppendLine(Trim($"Tem: {label.SequenceLabel}", width));
        sb.AppendLine(Trim($"Bàn: {label.DiningTable}", width));
        sb.AppendLine(new string('-', width));
        foreach (var text in new[] { label.ProductName }.Concat(label.Options.Select(option => "+ " + option))
            .Concat(string.IsNullOrWhiteSpace(label.Note) ? [] : new[] { "Ghi chú: " + label.Note.Trim() }))
            foreach (var wrapped in Wrap(text, width)) sb.AppendLine(wrapped);
        sb.AppendLine(new string('-', width));
        sb.AppendLine(label.CreatedAt.ToLocalTime().ToString("HH:mm dd/MM"));
        return sb.ToString();
    }

    public static IEnumerable<string> Wrap(string value, int width)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        var clean = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        for (var start = 0; start < clean.Length; start += width)
            yield return clean.Substring(start, Math.Min(width, clean.Length - start));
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
