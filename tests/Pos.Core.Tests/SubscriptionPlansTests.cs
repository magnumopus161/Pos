using Pos.Core;
using Xunit;

namespace Pos.Core.Tests;

public sealed class SubscriptionPlansTests
{
    [Fact]
    public void Proposed_prices_are_bounded_and_annual_is_ten_months()
    {
        Assert.Equal(SubscriptionPlans.All.Select(tier => tier.Code), SubscriptionPricing.All.Select(rate => rate.PlanCode));
        Assert.All(SubscriptionPricing.All, rate =>
        {
            Assert.Equal(rate.MonthlyVnd * 10, rate.YearlyVnd);
            Assert.InRange(rate.MonthlyVnd, 1, 149_000);
        });
        Assert.Equal(69_000, SubscriptionPricing.Find("LITE")?.Amount(SubscriptionPeriod.Monthly));
        Assert.Null(SubscriptionPricing.Find("missing"));
        Assert.Throws<ArgumentOutOfRangeException>(() => SubscriptionPricing.All[0].Amount((SubscriptionPeriod)0));
    }

    [Fact]
    public void Subscription_period_uses_calendar_boundaries_in_utc()
    {
        var jan31 = new DateTimeOffset(2026, 1, 31, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(new DateTimeOffset(2026, 2, 28, 12, 0, 0, TimeSpan.Zero),
            SubscriptionPricing.NextEnd(jan31, SubscriptionPeriod.Monthly));
        Assert.Equal(new DateTimeOffset(2027, 1, 31, 12, 0, 0, TimeSpan.Zero),
            SubscriptionPricing.NextEnd(jan31, SubscriptionPeriod.Yearly));
        Assert.Throws<ArgumentOutOfRangeException>(() => SubscriptionPricing.NextEnd(jan31, (SubscriptionPeriod)0));
    }

    [Fact]
    public void Tier_modules_are_unique_nested_and_core_sale_is_available_in_every_tier()
    {
        Assert.Equal(4, SubscriptionPlans.All.Count);
        Assert.Equal(4, SubscriptionPlans.All.Select(tier => tier.Code).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal("lite", SubscriptionPlans.Find("LITE")?.Code);
        Assert.Null(SubscriptionPlans.Find("unknown"));
        foreach (var tier in SubscriptionPlans.All)
        {
            Assert.Equal(tier.Modules.Count, tier.Modules.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.True(tier.Includes(LicenseModules.Sales));
            Assert.True(tier.Includes(LicenseModules.Reports));
            Assert.True(tier.Includes(LicenseModules.Backup));
        }
        Assert.All(SubscriptionPlans.All, tier => Assert.False(tier.Includes(LicenseModules.Kitchen)));
        Assert.True(SubscriptionPlans.Lite.Includes(LicenseModules.Tables));
        Assert.True(SubscriptionPlans.Lite.Includes(SubscriptionModules.CustomerProfiles));
        Assert.True(SubscriptionPlans.Lite.Includes(LicenseModules.Promotions));
        for (var i = 1; i < SubscriptionPlans.All.Count; i++)
            Assert.All(SubscriptionPlans.All[i - 1].Modules, module =>
                Assert.True(SubscriptionPlans.All[i].Includes(module), $"{SubscriptionPlans.All[i].Code} lacks {module}"));
    }

    [Theory]
    [InlineData("mini", "tables", false)]
    [InlineData("lite", "tables", true)]
    [InlineData("lite", "reservations", false)]
    [InlineData("lite", "kitchen", false)]
    [InlineData("standard", "reservations", true)]
    [InlineData("standard", "self-order", true)]
    [InlineData("standard", "waiter-lan", true)]
    [InlineData("standard", "workforce", true)]
    [InlineData("standard", "inventory", false)]
    [InlineData("standard", "loyalty", false)]
    [InlineData("pro-fnb", "inventory", true)]
    [InlineData("pro-fnb", "loyalty", true)]
    [InlineData("pro-fnb", "multi-branch-reports", true)]
    public void Target_tier_contains_expected_module(string tier, string module, bool expected) =>
        Assert.Equal(expected, SubscriptionPlans.Find(tier)!.Includes(module));

    [Fact]
    public void Sidebar_and_direct_route_share_the_same_tier_mapping()
    {
        var paths = new Dictionary<string, string>
        {
            ["/"] = LicenseModules.Sales, ["/bills"] = LicenseModules.Sales,
            ["/menu-management"] = LicenseModules.Sales, ["/online-orders"] = LicenseModules.Sales,
            ["/orders"] = LicenseModules.Reports, ["/history"] = LicenseModules.Reports,
            ["/reports/daily"] = LicenseModules.Reports, ["/tables"] = LicenseModules.Tables,
            ["/inventory"] = LicenseModules.Inventory, ["/promotions"] = LicenseModules.Promotions,
            ["/customers"] = SubscriptionModules.CustomerProfiles, ["/reservations"] = SubscriptionModules.Reservations,
            ["/self-orders"] = SubscriptionModules.SelfOrder, ["/waiter-devices"] = SubscriptionModules.WaiterLan,
            ["/workforce"] = SubscriptionModules.Workforce, ["/pricing"] = SubscriptionModules.AdvancedPricing,
            ["/branch-reports"] = LicenseModules.MultiBranchReports, ["/kitchen"] = LicenseModules.Kitchen
        };
        foreach (var (path, module) in paths)
        {
            Assert.Equal(module, SubscriptionAccess.RequiredModuleForPath(path));
            Assert.Equal(module, SubscriptionAccess.RequiredModuleForPath(path.ToUpperInvariant() + "/"));
        }
        foreach (var path in new[] { "/settings", "/support", "/data-protection", "/access-denied", "/logout" })
            Assert.Null(SubscriptionAccess.RequiredModuleForPath(path));
        // Licence enforcement removed (owner decision 2026-10-26): the mapping is retained for
        // information, but every tier — even one whose signed modules omit the route — is allowed.
        var now = DateTimeOffset.UtcNow;
        foreach (var tier in SubscriptionPlans.All)
        {
            var signed = new LicenseStatus(LicenseState.Active, now, now.AddMonths(1), 30, "",
                LicensedModules: tier.Modules, LastPaidOrderReference: "SUB-TEST");
            foreach (var (path, _) in paths)
                Assert.True(SubscriptionAccess.AllowsExistingOrSubscription(signed,
                    SubscriptionAccess.RequiredModuleForPath(path)!), $"{tier.Code} must not hide {path}");
        }
    }

    [Fact]
    public async Task Write_gate_never_blocks_a_mutation_and_never_reads_licence_state()
    {
        // Licence enforcement removed (owner decision 2026-10-26): the write gate is a no-op for
        // every tier/state, including expired and invalid paid periods.
        var now = DateTimeOffset.UtcNow;
        var license = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "",
            LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB-1");
        var reads = 0;
        var gate = new SubscriptionWriteAccess(_ => { reads++; return Task.FromResult(license); });
        await gate.RequireAsync(LicenseModules.Tables);
        await gate.RequireAsync(LicenseModules.Sales);
        license = license with { State = LicenseState.Expired };
        await gate.RequireAsync(LicenseModules.Tables);
        license = license with { LastPaidOrderReference = "", State = LicenseState.Invalid };
        await gate.RequireAsync(LicenseModules.Tables);
        Assert.Equal(0, reads);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => gate.RequireAsync(LicenseModules.Tables, cancelled.Token));
    }

    [Fact]
    public void Licence_state_and_tier_never_gate_a_module()
    {
        var now = DateTimeOffset.UtcNow;
        var mini = new LicenseStatus(LicenseState.Active, now, now.AddDays(30), 30, "",
            LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB-1");
        Assert.False(SubscriptionAccess.RequiresModuleGate(mini));
        Assert.True(SubscriptionAccess.AllowsExistingOrSubscription(mini, LicenseModules.Sales));
        Assert.True(SubscriptionAccess.AllowsExistingOrSubscription(mini, LicenseModules.Tables));
        Assert.True(SubscriptionAccess.AllowsExistingOrSubscription(mini, LicenseModules.Kitchen));
        Assert.True(SubscriptionAccess.AllowsExistingOrSubscription(mini with { State = LicenseState.Expired }, LicenseModules.Sales));
        Assert.True(SubscriptionAccess.AllowsExistingOrSubscription(mini with { State = LicenseState.Invalid }, LicenseModules.Sales));
        Assert.True(SubscriptionAccess.AllowsExistingOrSubscription(mini with { LastPaidOrderReference = "", State = LicenseState.Trial }, LicenseModules.Tables));
        Assert.True(SubscriptionAccess.AllowsExistingOrSubscription(mini with { Perpetual = true }, LicenseModules.Tables));
        Assert.False(SubscriptionAccess.AllowsExistingOrSubscription(mini, " "));
    }

    [Theory]
    [InlineData(LicenseState.Active)]
    [InlineData(LicenseState.OfflineGrace)]
    [InlineData(LicenseState.Trial)]
    [InlineData(LicenseState.Expired)]
    [InlineData(LicenseState.Invalid)]
    public void Every_licence_state_allows_any_named_module(LicenseState state)
    {
        var status = new LicenseStatus(state, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1), 1, "",
            LicensedModules: [LicenseModules.Tables]);
        Assert.True(status.CanStartSale);
        Assert.True(SubscriptionAccess.Allows(status, "TABLES"));
        Assert.True(SubscriptionAccess.Allows(status, LicenseModules.Inventory));
        Assert.False(SubscriptionAccess.Allows(status, " "));
    }
}
