using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Pos.App;
using Pos.App.Components.Layout;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

public sealed class MobileNavigationComponentTests : BunitContext
{
    private sealed class Session : IPosSession
    {
        public HashSet<PosPermission> Permissions { get; } = [];
        public UserAccount? User => null;
        public WorkSession? WorkSession => null;
        public bool IsAuthenticated => true;
        public bool HasOpenShift => true;
        public string HomePath => "/";
        public event Action? Changed { add { } remove { } }
        public Task<bool> NeedsSetupAsync() => Task.FromResult(false);
        public Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password) => Task.FromResult<(bool, string?)>((true, null));
        public Task<(bool Success, string? Error)> LoginAsync(string username, string password) => Task.FromResult<(bool, string?)>((true, null));
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash, DateOnly? businessDate = null) => Task.FromResult<(bool, string?)>((true, null));
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null) => Task.FromResult<(bool, string?)>((true, null));
        public bool HasPermission(PosPermission permission) => Permissions.Contains(permission);
        public void RememberRequestedPath(string path) { }
        public string TakeDestination() => "/";
        public void Logout() { }
        public Task RefreshAsync() => Task.CompletedTask;
    }

    private sealed class Settings : ISettingsStore
    {
        public FeatureToggleSettings Features { get; set; } = new();
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() => Task.FromResult(Features);
    }

    private sealed class License : ILicenseStatusSource
    {
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LicenseStatus(LicenseState.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), 30, "active"));
    }

    private sealed class Runtime(PosAppRole role) : IPosAppRuntime
    {
        public PosAppRole Role => role;
        public void Start() { }
    }

    private Session Arrange(PosAppRole role = PosAppRole.Local, FeatureToggleSettings? features = null, params PosPermission[] permissions)
    {
        var session = new Session();
        session.Permissions.UnionWith(permissions);
        Services.AddSingleton<IPosSession>(session);
        Services.AddSingleton<ISettingsStore>(new Settings { Features = features ?? new() });
        Services.AddSingleton<ILicenseStatusSource>(new License());
        Services.AddSingleton<IPosAppRuntime>(new Runtime(role));
        Services.AddScoped<PosNavigationState>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        return session;
    }

    private static readonly PosPermission[] Cashier = [PosPermission.SalesAccess, PosPermission.DiningManage];

    [Fact]
    public async Task Bottom_bar_shows_the_visible_priority_tabs_then_the_function_launcher()
    {
        Arrange(PosAppRole.Local, null, Cashier);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();

        var cut = Render<PosBottomNav>();

        // 2026-10-07: FloatingDock renders both layouts (the md breakpoint chooses one), so every
        // assertion scopes to the tile-row landmark this app keeps visible below 768px.
        const string Dock = "[data-slot='floating-dock-desktop']";
        var tabs = cut.FindAll($"{Dock} a[data-nav-tab]").Select(a => a.GetAttribute("data-nav-tab")).ToArray();
        Assert.Equal(new[] { "/", "/bills", "/tables", "/kitchen", "/functions" }, tabs);
        Assert.Equal("Chức năng", cut.FindAll($"{Dock} a[data-nav-tab]").Last().TextContent.Trim());
        Assert.False(string.IsNullOrWhiteSpace(cut.Find(Dock).GetAttribute("aria-label")));
        Assert.Equal("false", cut.Find(".pos-bottom-nav").GetAttribute("up-nav")); // Unpoly must not overwrite Blazor aria-current.
    }

    [Fact]
    public async Task Bottom_bar_uses_short_labels_and_the_sidebar_icons()
    {
        Arrange(PosAppRole.Local, null, Cashier);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();

        var cut = Render<PosBottomNav>();

        const string Dock = "[data-slot='floating-dock-desktop']";
        Assert.Contains(cut.FindAll($"{Dock} a[data-nav-tab]"), a => a.GetAttribute("data-nav-tab") == "/bills" && a.TextContent.Trim() == "Bill");
        Assert.DoesNotContain("Bill đang mở", cut.Markup);
        Assert.All(cut.FindAll($"{Dock} a[data-nav-tab]"), a => Assert.NotEmpty(a.QuerySelectorAll("svg")));
    }

    [Fact]
    public async Task Bottom_bar_has_never_more_than_four_destination_tabs_plus_functions()
    {
        Arrange(PosAppRole.Local, null, Enum.GetValues<PosPermission>());
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();

        var cut = Render<PosBottomNav>();

        const string Dock = "[data-slot='floating-dock-desktop']";
        var tabs = cut.FindAll($"{Dock} a[data-nav-tab]");
        Assert.Equal(5, tabs.Count);
        Assert.Equal(tabs.Count, tabs.Select(a => a.GetAttribute("data-nav-tab")).Distinct().Count());
        Assert.Equal("/functions", tabs.Last().GetAttribute("data-nav-tab"));
    }

    [Fact]
    public async Task Bottom_bar_with_no_visible_destination_still_offers_the_launcher()
    {
        Arrange(PosAppRole.Local, null);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();

        var cut = Render<PosBottomNav>();

        Assert.Equal(new[] { "/functions" }, cut.FindAll("[data-slot='floating-dock-desktop'] a[data-nav-tab]").Select(a => a.GetAttribute("data-nav-tab")));
    }

    [Fact]
    public async Task Active_tab_follows_the_route_and_launcher_owns_everything_else()
    {
        Arrange(PosAppRole.Local, null, [.. Cashier, PosPermission.SettingsManage]);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/bills");

        var cut = Render<PosBottomNav>();
        string? Current() => cut.FindAll("[data-slot='floating-dock-desktop'] a[aria-current='page']").SingleOrDefault()?.GetAttribute("data-nav-tab");

        Assert.Equal("/bills", Current());
        nav.NavigateTo("/settings");
        cut.WaitForAssertion(() => Assert.Equal("/functions", Current()));
        nav.NavigateTo("/functions");
        cut.WaitForAssertion(() => Assert.Equal("/functions", Current()));
    }

    [Fact]
    public async Task A_disabled_feature_leaves_the_bar()
    {
        Arrange(PosAppRole.Local, new FeatureToggleSettings { DiningEnabled = false }, Cashier);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();
        Assert.DoesNotContain(Render<PosBottomNav>().FindAll("[data-slot='floating-dock-desktop'] a[data-nav-tab]"), a => a.GetAttribute("data-nav-tab") == "/tables");
    }

    [Fact]
    public async Task Launcher_lists_every_visible_function_once_as_a_real_link_in_its_group()
    {
        Arrange(PosAppRole.Local, null, Enum.GetValues<PosPermission>());
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();
        var expected = Services.GetRequiredService<PosNavigationState>().VisibleItems().Select(item => item.Href).Order().ToArray();

        var cut = Render<Functions>();

        var tiles = cut.FindAll("a[data-feature-tile]");
        Assert.Equal(expected, tiles.Select(a => a.GetAttribute("data-feature-tile")!).Order().ToArray());
        Assert.Equal(tiles.Count, tiles.Select(a => a.GetAttribute("data-feature-tile")).Distinct().Count());
        Assert.All(tiles, a =>
        {
            Assert.Equal(a.GetAttribute("data-feature-tile"), a.GetAttribute("href"));
            Assert.False(string.IsNullOrWhiteSpace(a.TextContent));
            Assert.NotEmpty(a.QuerySelectorAll("svg"));
        });
        Assert.Equal(PosNavigationCatalog.GroupOrder, cut.FindAll("section[data-function-group]").Select(s => s.GetAttribute("data-function-group")).ToArray());
        Assert.Empty(cut.FindAll("#functions-empty"));
    }

    [Fact]
    public async Task Launcher_hides_empty_groups_including_their_titles()
    {
        Arrange(PosAppRole.Local, null, PosPermission.CashLedgerView);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();

        var cut = Render<Functions>();

        Assert.Equal(new[] { "Đơn & tiền" }, cut.FindAll("section[data-function-group]").Select(s => s.GetAttribute("data-function-group")).ToArray());
        Assert.Single(cut.FindAll("h2.pos-feature-group-title"));
    }

    [Fact]
    public async Task Launcher_explains_an_account_without_any_function()
    {
        Arrange(PosAppRole.Local, null);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();

        var cut = Render<Functions>();

        Assert.Empty(cut.FindAll("a[data-feature-tile]"));
        Assert.Contains("chưa được cấp chức năng nào", cut.Find("#functions-empty").TextContent);
        Assert.Contains("Đăng xuất", cut.Find("#functions-account").TextContent);
    }

    [Fact]
    public async Task Launcher_offers_a_lan_client_exactly_what_the_server_offers()
    {
        var session = Arrange(PosAppRole.LanClient, null, Enum.GetValues<PosPermission>());
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();

        var cut = Render<Functions>();

        // Same inputs as the Server's launcher: account permissions, feature toggles and licence only.
        var license = await new License().GetLicenseStatusAsync();
        var expected = PosNavigationCatalog.Items
            .Where(item => PosNavigationCatalog.CanSee(item, session.HasPermission, new FeatureToggleSettings(), license))
            .Select(item => item.Href).Order().ToArray();
        var tiles = cut.FindAll("a[data-feature-tile]").Select(a => a.GetAttribute("data-feature-tile")!).Order().ToArray();
        Assert.Equal(expected, tiles);
        Assert.Contains("/settings", tiles);
        Assert.Contains("/users", tiles);
    }

    [Fact]
    public async Task Launcher_uses_the_shared_page_shell_and_exposes_a_named_scroll_region()
    {
        Arrange(PosAppRole.Local, null, Cashier);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();

        var cut = Render<Functions>();

        Assert.NotEmpty(cut.FindAll("[data-slot='page-header'] h1"));
        Assert.Equal("Chức năng", cut.Find("h1").TextContent.Trim());
        var scroll = cut.Find(".ui-page-scroll");
        Assert.Equal("region", scroll.GetAttribute("role"));
        Assert.Equal("0", scroll.GetAttribute("tabindex"));
        Assert.False(string.IsNullOrWhiteSpace(scroll.GetAttribute("aria-label")));
    }

    [Fact]
    public async Task Launcher_leaves_for_the_home_route_without_adding_a_history_entry_when_the_window_is_wide()
    {
        Arrange(PosAppRole.Local, null, Cashier);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();
        var module = JSInterop.SetupModule("./nav-viewport.js");
        module.Mode = JSRuntimeMode.Loose;
        var nav = Assert.IsType<Bunit.TestDoubles.BunitNavigationManager>(Services.GetRequiredService<NavigationManager>());
        nav.NavigateTo("/functions");
        var cut = Render<Functions>();

        await cut.InvokeAsync(() => cut.Instance.OnWide());
        await cut.InvokeAsync(() => cut.Instance.OnWide()); // a second event must not navigate again

        var left = nav.History.Where(h => h.Uri != "/functions").ToArray();
        Assert.Single(left);
        Assert.True(left[0].Options.ReplaceHistoryEntry);
        Assert.False(left[0].Options.ForceLoad);
    }

    [Fact]
    public async Task A_late_viewport_event_does_not_redirect_a_new_destination_before_launcher_disposal()
    {
        Arrange(PosAppRole.Local, null, Cashier);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();
        JSInterop.SetupModule("./nav-viewport.js").Mode = JSRuntimeMode.Loose;
        var nav = Assert.IsType<Bunit.TestDoubles.BunitNavigationManager>(Services.GetRequiredService<NavigationManager>());
        nav.NavigateTo("/functions");
        var cut = Render<Functions>();
        // Router authorization may keep the old page alive while admitting the new URL.
        nav.NavigateTo("/bills");
        await cut.InvokeAsync(() => cut.Instance.OnWide());
        Assert.EndsWith("/bills", nav.Uri);
        Assert.DoesNotContain(nav.History, h => h.Uri == "/" && h.Options.ReplaceHistoryEntry);
    }

    [Fact]
    public async Task Launcher_stops_navigating_after_it_is_disposed()
    {
        Arrange(PosAppRole.Local, null, Cashier);
        await Services.GetRequiredService<PosNavigationState>().EnsureLoadedAsync();
        JSInterop.SetupModule("./nav-viewport.js").Mode = JSRuntimeMode.Loose;
        var nav = Assert.IsType<Bunit.TestDoubles.BunitNavigationManager>(Services.GetRequiredService<NavigationManager>());
        nav.NavigateTo("/functions");
        var cut = Render<Functions>();
        var instance = cut.Instance;

        await cut.Instance.DisposeAsync();
        await instance.OnWide();

        Assert.DoesNotContain(nav.History, h => h.Uri == "/" && h.Options.ReplaceHistoryEntry);
    }
}
