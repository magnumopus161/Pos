namespace Pos.Core;

public sealed record CartSelectedOption(
    string GroupId,
    string GroupLabel,
    string ValueId,
    string ValueLabel,
    decimal PriceAdjustment);

public sealed class CartLine
{
    public required Product Product { get; init; }
    public int Quantity { get; set; }
    public IReadOnlyList<CartSelectedOption> SelectedOptions { get; init; } = [];
    public string Note { get; set; } = "";
    public decimal UnitPrice => Product.Price + SelectedOptions.Sum(option => option.PriceAdjustment);
    public decimal LineTotal => UnitPrice * Quantity;
}

/// <summary>
/// Giỏ hàng của đơn đang mở. Một quầy chỉ có một giỏ tại một thời điểm,
/// nên đây là singleton dùng chung giữa màn bán hàng và màn thanh toán.
/// </summary>
public sealed class Cart
{
    private readonly List<CartLine> _lines = [];
    private decimal _vatRate = Vat.DefaultRate;

    public IReadOnlyList<CartLine> Lines => _lines;
    public bool IsEmpty => _lines.Count == 0;
    public int ItemCount => _lines.Sum(l => l.Quantity);
    public decimal VatRate => _vatRate;

    public decimal Subtotal => _lines.Sum(l => l.LineTotal);
    public decimal Tax => Vat.On(Subtotal, _vatRate);
    public decimal Total => Vat.Total(Subtotal, _vatRate);

    public void SetVatRate(decimal rate) => _vatRate = Vat.ValidateRate(rate);

    public void Add(Product product) => AddConfigured(product, []);

    public void AddConfigured(Product product, IReadOnlyList<CartSelectedOption> selectedOptions, string note = "")
    {
        var normalizedNote = NormalizeNote(note);
        var normalizedOptions = selectedOptions
            .OrderBy(option => option.GroupId, StringComparer.Ordinal)
            .ThenBy(option => option.ValueId, StringComparer.Ordinal)
            .ToList();
        var line = _lines.FirstOrDefault(l => l.Product.Id == product.Id
            && string.Equals(l.Note, normalizedNote, StringComparison.Ordinal)
            && SameOptions(l.SelectedOptions, normalizedOptions));
        if (line is null) _lines.Add(new CartLine { Product = product, Quantity = 1, SelectedOptions = normalizedOptions, Note = normalizedNote });
        else line.Quantity++;
    }

    public void SetNote(CartLine line, string note)
    {
        if (!_lines.Contains(line)) return;
        var normalizedNote = NormalizeNote(note);
        var mergeTarget = _lines.FirstOrDefault(candidate => !ReferenceEquals(candidate, line)
            && candidate.Product.Id == line.Product.Id
            && string.Equals(candidate.Note, normalizedNote, StringComparison.Ordinal)
            && SameOptions(candidate.SelectedOptions, line.SelectedOptions));
        if (mergeTarget is null)
        {
            line.Note = normalizedNote;
            return;
        }

        mergeTarget.Quantity += line.Quantity;
        _lines.Remove(line);
    }

    /// <summary>Đổi số lượng. Về 0 hoặc âm thì bỏ dòng khỏi giỏ.</summary>
    public void Change(CartLine line, int delta)
    {
        line.Quantity += delta;
        if (line.Quantity <= 0) _lines.Remove(line);
    }

    public void Clear() => _lines.Clear();

    private static string NormalizeNote(string note) =>
        string.Join(' ', (note ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static bool SameOptions(IReadOnlyList<CartSelectedOption> left, IReadOnlyList<CartSelectedOption> right) =>
        left.Count == right.Count
        && left.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal)
            .Zip(right.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal))
            .All(pair => pair.First.GroupId == pair.Second.GroupId && pair.First.ValueId == pair.Second.ValueId);
}
