namespace Pos.Core;

/// <summary>Thuế VAT. Đặt ở Core để mọi màn hình tính ra cùng một con số.</summary>
public static class Vat
{
    public const decimal Rate = 0.08m;

    /// <summary>Tiền thuế, làm tròn tới đồng (VND không có đơn vị nhỏ hơn).</summary>
    public static decimal On(decimal subtotal) =>
        decimal.Round(subtotal * Rate, 0, MidpointRounding.AwayFromZero);

    public static decimal Total(decimal subtotal) => subtotal + On(subtotal);
}
