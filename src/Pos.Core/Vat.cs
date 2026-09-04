namespace Pos.Core;

/// <summary>Thuế VAT. Đặt ở Core để mọi màn hình tính ra cùng một con số.</summary>
public static class Vat
{
    public const decimal DefaultRate = 0.08m;
    public const decimal Rate = DefaultRate;

    public static decimal FromPercentage(decimal percentage)
    {
        if (percentage is < 0m or > 100m)
            throw new ArgumentOutOfRangeException(nameof(percentage), "VAT must be between 0 and 100 percent.");

        return percentage / 100m;
    }

    public static decimal ToPercentage(decimal rate) => ValidateRate(rate) * 100m;

    /// <summary>Tiền thuế, làm tròn tới đồng (VND không có đơn vị nhỏ hơn).</summary>
    public static decimal On(decimal subtotal, decimal rate = DefaultRate) =>
        decimal.Round(subtotal * ValidateRate(rate), 0, MidpointRounding.AwayFromZero);

    public static decimal Total(decimal subtotal, decimal rate = DefaultRate) => subtotal + On(subtotal, rate);

    public static decimal ValidateRate(decimal rate)
    {
        if (rate is < 0m or > 1m)
            throw new ArgumentOutOfRangeException(nameof(rate), "VAT rate must be between 0 and 1.");

        return rate;
    }
}
