using System.Globalization;
using System.Text.RegularExpressions;

namespace Pos.Core.Tests;

/// <summary>
/// The public licence website (src/Pos.Portal.Web) is a standalone project that must not reference
/// Pos.Core, so its published price list is a deliberate copy. This guard fails as soon as that copy
/// drifts from the authoritative in-app catalogue that licence validation actually enforces.
/// </summary>
public sealed partial class PortalPricingTests
{
    private static readonly string Root = FindRoot();
    private static string CataloguePath => Path.Combine(Root, "src", "Pos.Portal.Web", "PortalPlanCatalog.cs");

    [Fact]
    public void Portal_published_prices_match_the_in_app_license_catalogue()
    {
        var published = ParsePublishedPlans(File.ReadAllText(CataloguePath));

        Assert.Equal(LicensePlans.All.Count, published.Count);
        foreach (var plan in LicensePlans.All)
        {
            Assert.True(published.TryGetValue(plan.Code, out var row), $"Website catalogue is missing plan '{plan.Code}'.");
            Assert.Equal(plan.Name, row!.Name);
            Assert.Equal(plan.OneTimePriceVnd, row.OneTimePriceVnd);
            Assert.Equal(plan.AnnualSupportPriceVnd, row.AnnualSupportPriceVnd);
            Assert.Equal(plan.IncludedStores, row.IncludedStores);
            Assert.Equal(plan.IncludedDevices, row.IncludedDevices);
            Assert.Equal(plan.IncludedModules, row.IncludedModules);
        }
    }

    private static Dictionary<string, PublishedPlan> ParsePublishedPlans(string source)
    {
        var plans = new Dictionary<string, PublishedPlan>(StringComparer.Ordinal);
        foreach (Match match in PlanLineRegex().Matches(source))
        {
            var modules = ModuleLiteralRegex().Matches(match.Groups["modules"].Value)
                .Select(m => m.Groups["module"].Value)
                .ToArray();
            plans.Add(match.Groups["code"].Value, new PublishedPlan(
                match.Groups["name"].Value,
                ParseInt(match.Groups["price"].Value),
                ParseInt(match.Groups["support"].Value),
                ParseInt(match.Groups["stores"].Value),
                ParseInt(match.Groups["devices"].Value),
                modules));
        }

        return plans;
    }

    private static int ParseInt(string value) => int.Parse(value.Replace("_", "", StringComparison.Ordinal), CultureInfo.InvariantCulture);

    [GeneratedRegex("""new\("(?<code>[^"]+)", "(?<name>[^"]+)", (?<price>[\d_]+), (?<support>[\d_]+), (?<stores>\d+), (?<devices>\d+), \[(?<modules>[^\]]*)\]\)""")]
    private static partial Regex PlanLineRegex();

    [GeneratedRegex("\"?(?<module>[a-z][a-z-]*)\"?")]
    private static partial Regex ModuleLiteralRegex();

    private sealed record PublishedPlan(string Name, int OneTimePriceVnd, int AnnualSupportPriceVnd, int IncludedStores, int IncludedDevices, IReadOnlyList<string> IncludedModules);

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
