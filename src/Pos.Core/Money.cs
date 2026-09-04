using System.Globalization;

namespace Pos.Core;

/// <summary>Định dạng tiền VND. Một chỗ duy nhất, dùng chung mọi màn hình.</summary>
public static class Money
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public const string Symbol = "₫";

    /// <summary>Chỉ phần số. Dùng khi cần đặt kiểu ký hiệu tiền riêng.</summary>
    public static string Amount(decimal amount) => amount.ToString("N0", Vi);

    public static string Format(decimal amount) => $"{Amount(amount)} {Symbol}";
}
