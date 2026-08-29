namespace Pos.Core;

public enum PaymentMethod { Cash, Card, QrTransfer, EWallet }

public static class Payment
{
    /// <summary>
    /// Mệnh giá tiền giấy đang lưu hành, dùng để gợi ý nút "khách đưa".
    /// Bỏ 1.000/2.000/5.000 vì không ai đưa nguyên tờ nhỏ để trả một đơn.
    /// </summary>
    public static readonly decimal[] Notes =
        [10_000m, 20_000m, 50_000m, 100_000m, 200_000m, 500_000m];

    /// <summary>Tiền thối. Khách đưa thiếu thì trả 0, không trả số âm.</summary>
    public static decimal ChangeDue(decimal tendered, decimal total) =>
        tendered <= total ? 0m : tendered - total;

    public static bool IsSettled(decimal tendered, decimal total) => tendered >= total;

    /// <summary>
    /// Gợi ý số tiền khách đưa: đúng số phải trả, rồi các mệnh giá lớn hơn.
    /// Trả tối đa <paramref name="count"/> lựa chọn, đã sắp tăng dần và không trùng.
    /// </summary>
    public static IReadOnlyList<decimal> SuggestTendered(decimal total, int count = 4)
    {
        if (total <= 0) return [];

        var suggestions = new List<decimal> { total };

        // Làm tròn lên tới bội của từng mệnh giá: khách hay đưa chẵn 100k, 200k...
        foreach (var note in Notes)
        {
            var rounded = Math.Ceiling(total / note) * note;
            if (rounded > total && !suggestions.Contains(rounded)) suggestions.Add(rounded);
        }

        suggestions.Sort();
        return suggestions.Take(count).ToList();
    }
}
