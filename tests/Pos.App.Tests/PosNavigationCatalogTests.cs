using Pos.App;
using Pos.App.Components.Layout;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class PosNavigationCatalogTests
{
    [Fact]
    public void Catalogue_preserves_all_desktop_routes_without_duplicates()
    {
        Assert.Equal(29, PosNavigationCatalog.Items.Length);
        Assert.Equal(29, PosNavigationCatalog.Items.Select(x => x.Href).Distinct().Count());
        Assert.All(PosNavigationCatalog.Items, x => Assert.False(string.IsNullOrWhiteSpace(PosNavigationCatalog.GroupFor(x.Href))));
    }

    [Fact]
    public void Frequent_items_have_a_fixed_priority_and_never_more_than_four()
    {
        var items = PosNavigationCatalog.FrequentItems(PosNavigationCatalog.Items.Reverse());
        Assert.Equal(new[] { "/", "/bills", "/tables", "/orders" }, items.Select(x => x.Href));
    }

    [Fact]
    public void Frequent_selection_only_contains_visible_items()
    {
        var visible = PosNavigationCatalog.Items.Where(x => x.Href is "/history" or "/reports/daily" or "/settings");
        Assert.Equal(new[] { "/history", "/reports/daily" }, PosNavigationCatalog.FrequentItems(visible).Select(x => x.Href));
        Assert.Empty(PosNavigationCatalog.FrequentItems([]));
    }

    [Theory]
    [InlineData("/settings", PosPermission.SettingsManage)]
    [InlineData("/users", PosPermission.RolesManage)]
    [InlineData("/cash-ledger", PosPermission.CashLedgerView)]
    public void Permissions_and_existing_aliases_are_preserved(string path, PosPermission permission)
    {
        var item = PosNavigationCatalog.Items.Single(x => x.Href == path);
        Assert.True(PosNavigationCatalog.CanSee(item, p => p == permission, new(), null));
        Assert.False(PosNavigationCatalog.CanSee(item, _ => false, new(), null));
    }

    [Fact]
    public void Missing_or_expired_license_never_hides_a_permitted_route()
    {
        // Licence enforcement removed (owner decision 2026-10-26): only permission and feature
        // toggles gate navigation.
        var sale = PosNavigationCatalog.Items.Single(x => x.Href == "/");
        var kitchen = PosNavigationCatalog.Items.Single(x => x.Href == "/kitchen");
        Assert.True(PosNavigationCatalog.CanSee(sale, _ => true, new(), null));
        Assert.True(PosNavigationCatalog.CanSee(kitchen, _ => true, new(), null));
        var now = DateTimeOffset.UtcNow;
        var expiredMini = new LicenseStatus(LicenseState.Expired, now, now.AddDays(-1), 0, "",
            LicensedModules: SubscriptionPlans.Mini.Modules, LastPaidOrderReference: "SUB-1");
        Assert.True(PosNavigationCatalog.CanSee(kitchen, _ => true, new(), expiredMini));
        Assert.False(PosNavigationCatalog.CanSee(sale, _ => false, new(), null));
        var tables = PosNavigationCatalog.Items.Single(x => x.Href == "/tables");
        Assert.False(PosNavigationCatalog.CanSee(tables, _ => true, new() { DiningEnabled = false }, null));
    }

    [Fact]
    public void Visibility_is_role_neutral_so_client_and_server_navigation_are_identical()
    {
        // The signature has no deployment-role input: the same account sees the same entries on both roles.
        var settings = PosNavigationCatalog.Items.Single(x => x.Href == "/settings");
        Assert.True(PosNavigationCatalog.CanSee(settings, p => p == PosPermission.SettingsManage, new(), null));
        Assert.DoesNotContain(typeof(PosNavigationCatalog).GetMethod("CanSee", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!
            .GetParameters(), parameter => parameter.ParameterType == typeof(PosAppRole));
    }
}