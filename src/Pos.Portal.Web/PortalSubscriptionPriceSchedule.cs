using Microsoft.Extensions.Configuration;

namespace Pos.Portal.Web;

/// <summary>Server-owned subscription prices. Loaded once on startup; existing orders retain their amount.</summary>
public sealed class PortalSubscriptionPriceSchedule
{
    public const string ConfigurationPath = "Portal:SubscriptionPrices";
    public IReadOnlyDictionary<string, (int Monthly, int Yearly)> Rates { get; }

    public PortalSubscriptionPriceSchedule() : this(PortalSubscriptionPricing.Rates) { }

    public PortalSubscriptionPriceSchedule(IConfiguration configuration)
        : this(Load(configuration.GetSection(ConfigurationPath))) { }

    internal PortalSubscriptionPriceSchedule(IReadOnlyDictionary<string, (int Monthly, int Yearly)> rates)
    {
        Rates = new Dictionary<string, (int Monthly, int Yearly)>(rates, StringComparer.OrdinalIgnoreCase);
    }

    static IReadOnlyDictionary<string, (int Monthly, int Yearly)> Load(IConfigurationSection section)
    {
        if (!section.GetChildren().Any())
            throw new InvalidOperationException($"Missing {ConfigurationPath}; configure all four plans before starting the Portal.");
        var result = new Dictionary<string, (int Monthly, int Yearly)>(StringComparer.OrdinalIgnoreCase);
        foreach (var plan in section.GetChildren())
        {
            if (!PortalSubscriptionPricing.Rates.ContainsKey(plan.Key)
                || !int.TryParse(plan["Monthly"], out var monthly)
                || !int.TryParse(plan["Yearly"], out var yearly)
                || monthly < 1_000 || monthly > 50_000_000
                || yearly < monthly || yearly > 12L * monthly)
                throw new InvalidOperationException($"Invalid {ConfigurationPath}:{plan.Key}; set positive VND Monthly and Yearly (yearly between 1 and 12 monthly payments).");
            result.Add(plan.Key, (monthly, yearly));
        }
        if (result.Count != PortalSubscriptionPricing.Rates.Count)
            throw new InvalidOperationException($"{ConfigurationPath} must define all four plans (mini, lite, standard, pro-fnb).");
        return result;
    }

    public (int Monthly, int Yearly) ForPlan(string code) =>
        Rates.TryGetValue(code, out var rate) ? rate : throw new InvalidOperationException("Gói thuê bao không hợp lệ.");
}
