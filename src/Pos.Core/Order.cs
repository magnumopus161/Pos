namespace Pos.Core;

public enum OrderStatus { Paid, Cancelled, Refunded }

public sealed record OrderItem(string Name, decimal UnitPrice, int Quantity, string Note = "")
{
    public decimal LineTotal => UnitPrice * Quantity;
}

/// <summary>
/// Một đơn đã chốt. Tổng tiền được **lưu lại**, không tính lại từ các dòng:
/// hoá đơn đã in là bằng chứng, đổi thuế suất năm sau không được phép làm
/// đơn năm nay hiện ra con số khác.
/// </summary>
public sealed record Order(
    string Code,
    DateTimeOffset PlacedAt,
    IReadOnlyList<OrderItem> Items,
    decimal Subtotal,
    decimal VatRate,
    decimal Tax,
    decimal Total,
    PaymentMethod Method,
    decimal Tendered,
    decimal Change,
    OrderStatus Status = OrderStatus.Paid,
    string Customer = "",
    string Note = "",
    string? CashierId = null,
    string CashierName = "",
    string? WorkSessionId = null)
{
    public int ItemCount => Items.Sum(i => i.Quantity);

    public static Order From(
        Cart cart, string code, DateTimeOffset placedAt,
        PaymentMethod method, decimal tendered,
        string customer = "", string note = "",
        UserAccount? cashier = null, WorkSession? workSession = null)
    {
        var items = cart.Lines
            .Select(l => new OrderItem(l.Product.Name, l.Product.Price, l.Quantity, l.Note))
            .ToList();

        return new Order(
            code, placedAt, items,
            cart.Subtotal, cart.VatRate, cart.Tax, cart.Total,
            method, tendered, Payment.ChangeDue(tendered, cart.Total),
            OrderStatus.Paid, customer, note,
            cashier?.Id, cashier?.DisplayName ?? "", workSession?.Id);
    }
}

public interface IOrderStore
{
    /// <summary>Mã đơn kế tiếp. Store tự giữ bộ đếm để hai máy không trùng mã.</summary>
    Task<string> NextCodeAsync();

    Task SaveAsync(Order order);

    /// <summary>Đơn của một ngày, mới nhất trước.</summary>
    Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date);

    Task<int> CountByDateAsync(DateOnly date);
}
