namespace Pos.Core;

public sealed class CartLine
{
    public required Product Product { get; init; }
    public int Quantity { get; set; }
    public string Note { get; set; } = "";
    public decimal LineTotal => Product.Price * Quantity;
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

    public void Add(Product product)
    {
        var line = _lines.FirstOrDefault(l => l.Product == product);
        if (line is null) _lines.Add(new CartLine { Product = product, Quantity = 1 });
        else line.Quantity++;
    }

    /// <summary>Đổi số lượng. Về 0 hoặc âm thì bỏ dòng khỏi giỏ.</summary>
    public void Change(CartLine line, int delta)
    {
        line.Quantity += delta;
        if (line.Quantity <= 0) _lines.Remove(line);
    }

    public void Clear() => _lines.Clear();
}
