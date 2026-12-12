namespace Pos.Core;

/// <summary>How a taxable catalog/price amount is interpreted.</summary>
public enum VatPricingMode
{
    /// <summary>Entered prices are before VAT; VAT is added on top (legacy/default behaviour).</summary>
    TaxExclusive = 0,
    /// <summary>Entered prices are the customer-facing amount with VAT already included; VAT is extracted.</summary>
    TaxInclusive = 1,
}

/// <summary>
/// One shop-wide VAT policy. Rate, mode and revision are always captured together: a quote, bill, order or
/// receipt never combines a rate from one revision with a mode from another. Revision 0 is the deterministic
/// legacy revision used for installs/snapshots that predate the pricing-mode setting.
/// </summary>
public sealed record VatPolicy(decimal Rate, VatPricingMode Mode = VatPricingMode.TaxExclusive, long Revision = 0)
{
    public static VatPolicy Legacy(decimal rate) => new(Vat.ValidateRate(rate), VatPricingMode.TaxExclusive, 0);

    public VatPolicy Validate()
    {
        var rate = Vat.ValidateRate(Rate);
        if (!Enum.IsDefined(Mode)) throw new InvalidOperationException("Chế độ giá VAT không hợp lệ.");
        if (Revision < 0) throw new InvalidOperationException("Phiên bản chính sách VAT không hợp lệ.");
        return rate == Rate ? this : this with { Rate = rate };
    }

    public bool IsInclusive => Mode == VatPricingMode.TaxInclusive;
}

/// <summary>VAT. Lives in Core so every screen computes the same number.</summary>
public static class Vat
{
    public const decimal DefaultRate = 0.08m;
    public const decimal Rate = DefaultRate;

    public static decimal FromPercentage(decimal percentage)
    {
        if (percentage is < 0m or > 100m)
            throw new ArgumentOutOfRangeException(nameof(percentage), "VAT must be between 0 and 100 percent.");
        if (decimal.Round(percentage, 2) != percentage)
            throw new ArgumentOutOfRangeException(nameof(percentage), "VAT supports at most two decimal places.");

        return percentage / 100m;
    }

    public static decimal ToPercentage(decimal rate) => ValidateRate(rate) * 100m;

    /// <summary>Tax amount (tax-exclusive), rounded to whole dong (VND has no smaller unit).</summary>
    public static decimal On(decimal subtotal, decimal rate = DefaultRate) =>
        decimal.Round(subtotal * ValidateRate(rate), 0, MidpointRounding.AwayFromZero);

    public static decimal Total(decimal subtotal, decimal rate = DefaultRate) => subtotal + On(subtotal, rate);

    /// <summary>VAT contained in a tax-inclusive gross amount: round(G × r ÷ (1 + r)). Never G × r.</summary>
    public static decimal Included(decimal gross, decimal rate)
    {
        rate = ValidateRate(rate);
        if (rate == 0m) return 0m;
        return decimal.Round(gross * rate / (1m + rate), 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// One order-level VAT amount for the aggregated taxable base, rounded once. In exclusive mode the base is
    /// the taxable net; in inclusive mode it is the taxable gross (VAT is extracted, never added again).
    /// </summary>
    public static decimal Compute(decimal taxableBase, decimal rate, VatPricingMode mode) => mode switch
    {
        VatPricingMode.TaxExclusive => On(taxableBase, rate),
        VatPricingMode.TaxInclusive => Included(taxableBase, rate),
        _ => throw new InvalidOperationException("Chế độ giá VAT không hợp lệ."),
    };

    public static decimal Compute(decimal taxableBase, VatPolicy policy) => Compute(taxableBase, policy.Rate, policy.Mode);

    /// <summary>Amount added on top of the taxable base for the customer total (0 in inclusive mode).</summary>
    public static decimal AddedToTotal(decimal tax, VatPricingMode mode) => mode == VatPricingMode.TaxInclusive ? 0m : tax;

    /// <summary>A transactional VAT row is shown unless the captured effective rate is exactly 0%.</summary>
    public static bool ShowTransactionalRow(decimal rate) => rate != 0m;

    public static string Label(decimal rate, VatPricingMode mode) =>
        mode == VatPricingMode.TaxInclusive
            ? $"Đã gồm VAT {ToPercentage(rate):0.##}%"
            : $"Thuế (VAT {ToPercentage(rate):0.##}%)";

    public static decimal ValidateRate(decimal rate)
    {
        if (rate is < 0m or > 1m)
            throw new ArgumentOutOfRangeException(nameof(rate), "VAT rate must be between 0 and 1.");

        // Rates come from a percentage with at most two decimals, so four decimal places is the exact
        // bound. Rounding also repairs the REAL (float) round-trip SQLite applies to stored decimals:
        // since .NET 11, (decimal)(double)0.08m is 0.08000000000000000166...m, not 0.08m.
        // Dividing the scaled integer back strips the trailing-zero scale Round would keep (0.0800),
        // which matters wherever the rate is compared as JSON text.
        var scaled = (long)(decimal.Round(rate, 4) * 10000m);
        return scaled / 10000m;
    }

    /// <summary>
    /// Allocates an already-rounded order amount across components proportionally to their unrounded shares:
    /// truncate each share to whole VND, then distribute the remaining dong by descending fractional remainder
    /// with a stable component-ID tie-break. The result always sums exactly to <paramref name="total"/>.
    /// </summary>
    public static IReadOnlyList<(string ComponentId, decimal Amount)> Allocate(
        decimal total, IReadOnlyList<(string ComponentId, decimal Weight)> components)
    {
        if (total < 0m || decimal.Truncate(total) != total)
            throw new ArgumentOutOfRangeException(nameof(total), "Allocation total must be whole non-negative VND.");
        if (components.Count == 0) return total == 0m ? [] : throw new InvalidOperationException("Không có thành phần để phân bổ.");
        if (components.Any(component => component.Weight < 0m))
            throw new ArgumentOutOfRangeException(nameof(components), "Component weights must be non-negative.");
        var weightSum = components.Sum(component => component.Weight);
        if (weightSum == 0m)
        {
            if (total == 0m) return components.Select(component => (component.ComponentId, 0m)).ToList();
            throw new InvalidOperationException("Không thể phân bổ trên tổng trọng số bằng 0.");
        }
        var shares = components.Select((component, index) =>
        {
            var exact = total * component.Weight / weightSum;
            var floor = decimal.Truncate(exact);
            return (component.ComponentId, Index: index, Floor: floor, Remainder: exact - floor);
        }).ToList();
        var remaining = total - shares.Sum(share => share.Floor);
        var bonus = shares
            .OrderByDescending(share => share.Remainder)
            .ThenBy(share => share.ComponentId, StringComparer.Ordinal)
            .Take((int)remaining)
            .Select(share => share.Index)
            .ToHashSet();
        return shares.Select(share => (share.ComponentId, share.Floor + (bonus.Contains(share.Index) ? 1m : 0m))).ToList();
    }
}
