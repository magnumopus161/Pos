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
        Assert.True(PosNavigationCatalog.CanSee(item, p => p == permission, PosAppRole.Local, new(), null));
        Assert.False(PosNavigationCatalog.CanSee(item, _ => false, PosAppRole.Local, new(), null));
    }

    [Fact]
    public void Paid_modules_do_not_flash_before_license_is_loaded()
    {
        var item = PosNavigationCatalog.Items.Single(x => x.Href == "/");
        Assert.False(PosNavigationCatalog.CanSee(item, _ => true, PosAppRole.Local, new(), null));
    }

    [Fact]
    public void Client_transitional_route_restrictions_are_not_weakened()
    {
        var item = PosNavigationCatalog.Items.Single(x => x.Href == "/settings");
        Assert.False(PosNavigationCatalog.CanSee(item, _ => true, PosAppRole.LanClient, new(), null));
    }
}
