using System.Globalization;

namespace Pos.Core;

/// <summary>VND money formatting. One place, shared by every screen.</summary>
public static class Money
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public const string Symbol = "₫";

    /// <summary>Digits only. Used where a custom currency-symbol style is needed.</summary>
    public static string Amount(decimal amount) => amount.ToString("N0", Vi);

    public static string Format(decimal amount) => $"{Amount(amount)} {Symbol}";
}
