namespace Pos.Core;

public sealed record CartSelectedOption(
    string GroupId,
    string GroupLabel,
    string ValueId,
    string ValueLabel,
    decimal PriceAdjustment);

public sealed record CartValidationResult(bool Success, string? Error = null)
{
    public static CartValidationResult Ok { get; } = new(true);
    public static CartValidationResult Fail(string error) => new(false, error);
}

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

    public void Add(Product product) => AddConfigured(product, [], quantity: 1);

    public void AddConfigured(Product product, IReadOnlyList<CartSelectedOption> selectedOptions, string note = "", int quantity = 1)
    {
        if (quantity <= 0) return;
        var normalizedNote = NormalizeNote(note);
        var normalizedOptions = selectedOptions
            .OrderBy(option => option.GroupId, StringComparer.Ordinal)
            .ThenBy(option => option.ValueId, StringComparer.Ordinal)
            .ToList();
        var line = _lines.FirstOrDefault(l => l.Product.Id == product.Id
            && string.Equals(l.Note, normalizedNote, StringComparison.Ordinal)
            && SameOptions(l.SelectedOptions, normalizedOptions));
        if (line is null) _lines.Add(new CartLine { Product = product, Quantity = quantity, SelectedOptions = normalizedOptions, Note = normalizedNote });
        else line.Quantity += quantity;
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

    public CartValidationResult ValidateAgainstCatalog(
        IReadOnlyList<Product> products,
        IReadOnlyList<MenuOptionGroup> optionGroups,
        IReadOnlyList<ProductOptionAssignment> assignments)
    {
        foreach (var line in _lines)
        {
            var product = products.FirstOrDefault(item => item.Id == line.Product.Id && item.IsAvailable && !item.IsArchived);
            if (product is null) return CartValidationResult.Fail($"Món '{line.Product.Name}' hiện không còn bán. Vui lòng bỏ khỏi giỏ.");

            var productAssignments = assignments.Where(assignment => assignment.ProductId == line.Product.Id)
                .OrderBy(assignment => assignment.SortOrder)
                .ToList();
            var selectedByGroup = line.SelectedOptions.GroupBy(option => option.GroupId).ToDictionary(group => group.Key, group => group.ToList());

            foreach (var assignment in productAssignments)
            {
                var group = optionGroups.FirstOrDefault(item => item.Id == assignment.OptionGroupId && item.IsAvailable && !item.IsArchived);
                if (group is null) return CartValidationResult.Fail($"Nhóm tùy chọn của '{line.Product.Name}' đã ngừng dùng. Vui lòng cấu hình lại món.");

                selectedByGroup.TryGetValue(group.Id, out var selected);
                var count = selected?.Count ?? 0;
                if (count < group.MinSelections)
                    return CartValidationResult.Fail($"Món '{line.Product.Name}' thiếu lựa chọn cho {group.Label}. Vui lòng cấu hình lại món.");
                if (count > group.MaxSelections)
                    return CartValidationResult.Fail($"Món '{line.Product.Name}' vượt quá số lựa chọn cho {group.Label}. Vui lòng cấu hình lại món.");

                foreach (var option in selected ?? [])
                {
                    var value = group.Values.FirstOrDefault(item => item.Id == option.ValueId && item.IsAvailable && !item.IsArchived);
                    if (value is null)
                        return CartValidationResult.Fail($"Tùy chọn '{option.ValueLabel}' của '{line.Product.Name}' đã ngừng dùng. Vui lòng cấu hình lại món.");
                }
            }

            var assignedIds = productAssignments.Select(assignment => assignment.OptionGroupId).ToHashSet(StringComparer.Ordinal);
            var orphan = line.SelectedOptions.FirstOrDefault(option => !assignedIds.Contains(option.GroupId));
            if (orphan is not null)
                return CartValidationResult.Fail($"Tùy chọn '{orphan.ValueLabel}' không còn áp dụng cho '{line.Product.Name}'. Vui lòng cấu hình lại món.");
        }

        return CartValidationResult.Ok;
    }

    private static string NormalizeNote(string note) =>
        string.Join(' ', (note ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static bool SameOptions(IReadOnlyList<CartSelectedOption> left, IReadOnlyList<CartSelectedOption> right) =>
        left.Count == right.Count
        && left.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal)
            .Zip(right.OrderBy(option => option.GroupId, StringComparer.Ordinal).ThenBy(option => option.ValueId, StringComparer.Ordinal))
            .All(pair => pair.First.GroupId == pair.Second.GroupId && pair.First.ValueId == pair.Second.ValueId);
}
