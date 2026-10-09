using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using DomElement = AngleSharp.Dom.IElement;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Pos.App;
using Pos.App.Components.Layout;
using Pos.App.Components.Pages;
using Pos.Core;

namespace Pos.App.Tests;

/// <summary>
/// Contract for the mobile navigation surfaces introduced by spec-mobile-app-navigation: the bottom
/// bar, the /functions launcher and one launcher tile. The layout shape is what keeps the bar usable
/// on a phone, so it is asserted against the shared stylesheet instead of a rendered screenshot.
/// </summary>
public sealed partial class MobileNavigationSurfaceTests : BunitContext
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
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() => Task.FromResult(new FeatureToggleSettings());
    }

    private sealed class License : ILicenseStatusSource
    {
        public event Action? LicenseChanged { add { } remove { } }
        public Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LicenseStatus(LicenseState.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(30), 30, "active"));
    }

    private sealed class Runtime : IPosAppRuntime
    {
        public PosAppRole Role => PosAppRole.Local;
        public void Start() { }
    }

    private async Task<PosNavigationState> ArrangeAsync()
    {
        var session = new Session();
        session.Permissions.UnionWith([PosPermission.SalesAccess, PosPermission.DiningManage, PosPermission.SettingsManage]);
        Services.AddSingleton<IPosSession>(session);
        Services.AddSingleton<ISettingsStore>(new Settings());
        Services.AddSingleton<ILicenseStatusSource>(new License());
        Services.AddSingleton<IPosAppRuntime>(new Runtime());
        Services.AddScoped<PosNavigationState>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        var state = Services.GetRequiredService<PosNavigationState>();
        await state.EnsureLoadedAsync();
        return state;
    }

    [Fact]
    public async Task Bottom_bar_and_launcher_have_no_accessibility_violations()
    {
        await ArrangeAsync();

        AssertNoViolations(Render<PosBottomNav>().Nodes, "mobile bottom bar");
        AssertNoViolations(Render<Functions>().Nodes, "functions launcher");
    }

    [Fact]
    public async Task Bottom_bar_is_a_landmark_with_labelled_links_and_one_current_tab()
    {
        await ArrangeAsync();
        var cut = Render<PosBottomNav>();

        // 2026-10-07: the dock renders both layouts (md picks one); this app keeps the tile row and
        // hides the unfold button, so the assertions scope to the dock's desktop landmark.
        var nav = cut.Find("[data-slot='floating-dock-desktop']");
        Assert.Equal("Thanh điều hướng dưới", nav.GetAttribute("aria-label"));

        var tabs = cut.FindAll("[data-slot='floating-dock-desktop'] a[data-nav-tab]");
        Assert.Equal(5, tabs.Count);
        Assert.All(tabs, tab =>
        {
            Assert.False(string.IsNullOrWhiteSpace(tab.TextContent), "Every tab keeps a text name (tooltip on wide screens, sr-only on phones).");
            Assert.Equal(tab.GetAttribute("data-nav-tab"), tab.GetAttribute("href"));
            // Icons are decorative: a screen reader reads the label, not an unnamed image.
            Assert.All(tab.QuerySelectorAll("svg"), svg => Assert.Equal("true", svg.GetAttribute("aria-hidden")));
        });
        Assert.Single(cut.FindAll("[data-slot='floating-dock-desktop'] a[aria-current='page']"));
    }

    [Fact]
    public async Task Launcher_scroll_region_and_group_titles_describe_the_tiles()
    {
        await ArrangeAsync();
        var cut = Render<Functions>();

        var scroll = cut.Find(".ui-page-scroll");
        Assert.Equal("region", scroll.GetAttribute("role"));
        Assert.Equal("0", scroll.GetAttribute("tabindex"));
        Assert.Equal("Danh sách chức năng", scroll.GetAttribute("aria-label"));

        var groups = cut.FindAll("section[data-function-group]");
        Assert.NotEmpty(groups);
        Assert.Equal(groups.Count, cut.FindAll("h2.pos-feature-group-title").Count);
        Assert.All(cut.FindAll("a[data-feature-tile]"), tile =>
        {
            Assert.False(string.IsNullOrWhiteSpace(tile.TextContent));
            Assert.All(tile.QuerySelectorAll("svg"), svg => Assert.Equal("true", svg.GetAttribute("aria-hidden")));
        });
    }

    [Fact]
    public void Style_contract_keeps_the_bar_in_flow_and_the_tile_grid_at_two_or_three_columns()
    {
        var css = Normalized(File.ReadAllText(RepositoryPath("src/Pos.App/wwwroot/compact.css")));

        // Hidden on wide screens; on phones it remains a static, in-flow FloatingDock tile row.
        Assert.Contains(".pos-bottom-nav { display: none; }", css);
        Assert.Contains("@media (max-width: 767.98px) { .pos-bottom-nav { display: flex;", css);
        Assert.Contains("padding-bottom: env(safe-area-inset-bottom, 0px);", css);
        Assert.Contains(".pos-bottom-nav [data-slot=\"floating-dock-tile\"] { width: 2.5rem !important; height: 2.5rem !important; }", Normalized(css));
        Assert.Contains(".pos-bottom-nav [data-slot=\"floating-dock-icon\"] { width: 1.25rem !important; height: 1.25rem !important; }", Normalized(css));
        Assert.DoesNotContain(".pos-bottom-nav-item", css);

        // Exactly two columns under 360px and three from 360px, so labels stay readable.
        Assert.Contains(".pos-feature-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr));", css);
        Assert.Contains("@media (min-width: 360px) { .pos-feature-grid { grid-template-columns: repeat(3, minmax(0, 1fr)); } }", css);
        Assert.Contains("aspect-ratio: 1 / 1;", css);
        Assert.Contains("width: 1.5rem; height: 1.5rem;", css);

        // Long Vietnamese labels wrap instead of being truncated.
        Assert.DoesNotContain("text-overflow: ellipsis", css);
        Assert.Contains("@media (prefers-reduced-motion: reduce) { [data-slot=\"floating-dock-item\"], .pos-feature-tile { transition: none; } }", css);
        Assert.Contains("@media (forced-colors: active) {", css);

        // Flat surfaces only: the library ships no shadow for these, and none may be added.
        foreach (Match rule in RulePattern().Matches(css))
        {
            if (!rule.Groups[1].Value.Contains("pos-bottom-nav") && !rule.Groups[1].Value.Contains("pos-feature")) continue;
            Assert.DoesNotContain("position: fixed", rule.Groups[2].Value);
            Assert.DoesNotContain("box-shadow", rule.Groups[2].Value);
        }
    }

    [Fact]
    public void Bottom_bar_opts_out_of_the_unpoly_status_compiler_that_would_own_aria_current()
    {
        var component = File.ReadAllText(RepositoryPath("src/Pos.App/Components/Layout/PosBottomNav.razor"));
        // On the dock wrapper: Unpoly status-compiles every <nav> and would rewrite aria-current.
        Assert.Contains("up-nav=\"false\"", component);
    }

    private static string Normalized(string text) =>
        Regex.Replace(text.Replace("\r\n", "\n"), @"\s+", " ").Trim();

    [GeneratedRegex(@"([^{}]+)\{([^{}]*)\}")]
    private static partial Regex RulePattern();

    private static string RepositoryPath(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, ".git"))) directory = directory.Parent;
        var root = directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
        return Path.Combine([root, .. parts]);
    }

    /// <summary>The same static rules the app-wide audit enforces, applied to these two surfaces.</summary>
    private static void AssertNoViolations(INodeList nodes, string surface)
    {
        var root = nodes.OfType<DomElement>().FirstOrDefault();
        Assert.NotNull(root);
        var violations = new List<string>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (var element in root.QuerySelectorAll("[id]"))
            if (!string.IsNullOrWhiteSpace(element.Id) && !ids.Add(element.Id))
                violations.Add($"Duplicate id '#{element.Id}'.");
        foreach (var link in root.QuerySelectorAll("a[href], button"))
            if (string.IsNullOrWhiteSpace(link.TextContent) &&
                string.IsNullOrWhiteSpace(link.GetAttribute("aria-label")) &&
                string.IsNullOrWhiteSpace(link.GetAttribute("title")))
                violations.Add($"Interactive control '{link.OuterHtml[..Math.Min(60, link.OuterHtml.Length)]}' has no accessible name.");
        foreach (var labelled in root.QuerySelectorAll("[aria-labelledby]"))
            foreach (var id in labelled.GetAttribute("aria-labelledby")!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                if (root.QuerySelector($"#{id}") is null)
                    violations.Add($"aria-labelledby references missing id '{id}'.");

        Assert.True(violations.Count == 0, $"Accessibility violations in {surface}:{Environment.NewLine}- {string.Join(Environment.NewLine + "- ", violations)}");
    }
}
