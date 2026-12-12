using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using CsCheck;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Uno.Presentation;
using Pos.Uno.Services;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// Property-based UI, navigation-role, and layout-scroll invariants driven by CsCheck so any permutation
/// of deployment role, feature toggles, permissions, or XAML page layout shrinks immediately to a
/// minimal counter-example.
/// </summary>
public sealed class UiNavigationAndLayoutPropertyTests
{
    private static string FindRepoRoot([CallerFilePath] string callerPath = "")
    {
        foreach (var start in new[]
                 {
                     AppContext.BaseDirectory,
                     Directory.GetCurrentDirectory(),
                     string.IsNullOrEmpty(callerPath) ? string.Empty : Path.GetDirectoryName(callerPath) ?? string.Empty
                 })
        {
            if (string.IsNullOrWhiteSpace(start)) continue;
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Pos.slnx")))
                {
                    return dir.FullName;
                }

                dir = dir.Parent;
            }
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing Pos.slnx.");
    }

    private static Gen<PosAppRole> RoleGen()
        => Gen.OneOf(Gen.Const(PosAppRole.Local), Gen.Const(PosAppRole.LanServer), Gen.Const(PosAppRole.LanClient));

    [Fact]
    public void Navigation_role_partition_never_exposes_conflicting_lan_routes_simultaneously()
    {
        var roleGen = RoleGen();

        Gen.Select(roleGen, Gen.Int[0, NavigationCoordinator.Catalog.Count - 1])
            .Sample((role, index) =>
            {
                var dest = NavigationCoordinator.Catalog[index];
                var allowedOnRole = NavigationCoordinator.IsHrefAllowedOnRole(dest.Href, role);

                Assert.False(dest.ServerRolesOnly && dest.ClientRolesOnly,
                    $"Destination '{dest.Href}' cannot require both server and client roles.");

                if (dest.Href == "/waiter-devices")
                {
                    Assert.Equal(role != PosAppRole.LanClient, allowedOnRole);
                }

                if (dest.Href == "/connect-server")
                {
                    Assert.Equal(role == PosAppRole.LanClient, allowedOnRole);
                }

                // Every destination allowed on a role can coexist cleanly without ever showing both LAN endpoints together.
                var visibleLanHrefs = NavigationCoordinator.Catalog
                    .Where(d => NavigationCoordinator.IsHrefAllowedOnRole(d.Href, role))
                    .Select(d => d.Href)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                Assert.False(
                    visibleLanHrefs.Contains("/waiter-devices") && visibleLanHrefs.Contains("/connect-server"),
                    $"Role {role} exposed both /waiter-devices and /connect-server.");
                Assert.True(NavigationCoordinator.IsHrefAllowedOnRole("/settings", role));
            }, iter: 200);
    }

    [Fact]
    public async Task LoginModel_only_shows_connect_server_on_unenrolled_lan_client()
    {
        var roleGen = RoleGen();

        await Gen.Select(roleGen, Gen.Bool).SampleAsync(async (role, enrolled) =>
        {
            var session = new StubSession();
            var settings = new StubSettingsStore();
            var runtime = new StubRuntime(role);
            var nav = new NavigationCoordinator(session, settings, new Cart(), runtime);
            var enrollment = new StubEnrollment(enrolled);
            var model = new LoginModel(session, nav, lanEnrollment: enrollment, runtime: runtime);

            await model.RefreshEnrollmentAsync();

            var showConnect = await model.ShowConnectServer.Value();
            var expected = role == PosAppRole.LanClient && !enrolled;
            Assert.Equal(expected, showConnect);
        }, iter: 120);
    }

    [Fact]
    public void Navigation_get_visible_destinations_never_shows_both_lan_routes_for_any_feature_or_permission_subset()
    {
        var roleGen = RoleGen();
        var permCountGen = Gen.Int[0, Enum.GetValues<PosPermission>().Length];

        Gen.Select(roleGen, Gen.Bool, Gen.Bool, permCountGen).Sample((role, selfOrder, hardwareSupport, permCount) =>
        {
            var grants = Enum.GetValues<PosPermission>().Take(permCount).ToHashSet();
            var session = new StubSession(isAuthenticated: true, grants: grants);
            var settings = new StubSettingsStore(new FeatureToggleSettings(
                SelfOrderEnabled: selfOrder,
                HardwareSupportEnabled: hardwareSupport));
            var nav = new NavigationCoordinator(session, settings, new Cart(), new StubRuntime(role));

            var visible = nav.GetVisibleDestinationsAsync().GetAwaiter().GetResult();
            var hrefs = visible.Select(d => d.Href).ToHashSet(StringComparer.OrdinalIgnoreCase);

            Assert.False(
                hrefs.Contains("/waiter-devices") && hrefs.Contains("/connect-server"),
                $"Role {role} surfaced both LAN entries together.");

            if (role == PosAppRole.LanClient)
            {
                Assert.DoesNotContain("/waiter-devices", hrefs);
            }
            else
            {
                Assert.DoesNotContain("/connect-server", hrefs);
            }
        }, iter: 120);
    }

    [Fact]
    public void Xaml_pages_uphold_horizontal_scroll_disabled_and_wrap_dense_toggle_rows()
    {
        var root = FindRepoRoot();
        var pageFiles = Directory.GetFiles(Path.Combine(root, "src", "Pos.Uno", "Presentation"), "*Page.xaml");
        Assert.NotEmpty(pageFiles);

        Gen.Int[0, pageFiles.Length - 1].Sample(index =>
        {
            var file = pageFiles[index];
            var fileName = Path.GetFileName(file);
            var xaml = File.ReadAllText(file);

            foreach (Match match in Regex.Matches(xaml, @"<ScrollViewer\b[^>]*>"))
            {
                var tag = match.Value;
                var isBoundedModal = Regex.IsMatch(tag, @"\bMaxHeight=""|Height=""\d");
                if (!isBoundedModal)
                {
                    Assert.Contains(@"HorizontalScrollBarVisibility=""Disabled""", tag, StringComparison.Ordinal);
                    Assert.Contains(@"HorizontalScrollMode=""Disabled""", tag, StringComparison.Ordinal);
                }
            }

            // Reject unimplemented WinUI WrapGrid on Uno Skia (use ItemsRepeater + UniformGridLayout instead).
            Assert.DoesNotContain("<WrapGrid", xaml, StringComparison.Ordinal);

            // Operational PosPageHeader pages must anchor their body inside a left-aligned constrained Grid
            // column instead of a bare centered StackPanel MaxWidth inside ScrollViewer (prevents wide-screen
            // layout jumping when vertical scrollbars or tab content widths change). ConnectServerPage is a
            // dedicated full-bleed pairing card rather than an operational back-office view.
            if (xaml.Contains("<controls:PosPageHeader", StringComparison.Ordinal)
                && !string.Equals(fileName, "ConnectServerPage.xaml", StringComparison.OrdinalIgnoreCase))
            {
                Assert.False(
                    Regex.IsMatch(xaml, @"<ScrollViewer\b[^>]*>\s*<StackPanel\b[^>]*\bMaxWidth=""", RegexOptions.Singleline),
                    $"{fileName} places a bare StackPanel MaxWidth directly inside ScrollViewer; wrap it in the left-anchored MaxWidth Grid.");
            }

            // Tab switcher buttons must share the PosTab* styles so active state never changes button width.
            foreach (Match tabBtn in Regex.Matches(xaml, @"<Button\b[^>]*Click=""On(?:Section|SelectTab)Clicked""[^>]*>"))
            {
                Assert.DoesNotContain("PosOutlineButtonStyle", tabBtn.Value, StringComparison.Ordinal);
                Assert.DoesNotContain("PosPrimaryButtonStyle", tabBtn.Value, StringComparison.Ordinal);
            }

            // Detect wide unwrapping horizontal StackPanel rows holding >= 5 ToggleSwitches or >= 5 unconditional buttons
            // that would clip at narrow viewports (< 1024px).
            var stackMatches = Regex.Matches(
                xaml,
                @"<StackPanel\b[^>]*Orientation=""Horizontal""[^>]*>([\s\S]*?)</StackPanel>");
            foreach (Match sm in stackMatches)
            {
                var inner = sm.Groups[1].Value;
                var toggleCount = Regex.Matches(inner, @"<ToggleSwitch\b").Count;
                Assert.True(toggleCount < 5,
                    $"{fileName} packs {toggleCount} ToggleSwitches into one horizontal StackPanel that will clip on narrow screens.");

                var unconditionalButtonCount = Regex.Matches(inner, @"<Button\b(?![^>]*\bVisibility="")").Count;
                Assert.True(unconditionalButtonCount < 5,
                    $"{fileName} packs {unconditionalButtonCount} always-visible Buttons into one horizontal StackPanel that will clip at < 1024px.");
            }
        }, iter: pageFiles.Length * 3);
    }

    private sealed class StubRuntime(PosAppRole role) : IPosAppRuntime
    {
        public PosAppRole Role => role;
        public void Start() { }
    }

    private sealed class StubEnrollment(bool configured) : IUnoLanClientEnrollment
    {
        public Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default) => Task.FromResult(configured);
        public Task<UnoLanEnrollmentRecord?> GetEnrollmentAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(configured ? new UnoLanEnrollmentRecord("https://127.0.0.1:5443/", new string('a', 64), DateTimeOffset.UtcNow) : null);
        public Task<(bool Success, string? Error)> ConfigureAsync(string endpoint, string certificateSha256, CancellationToken cancellationToken = default)
            => Task.FromResult<(bool, string?)>((true, null));
        public Task<(bool Success, string? Error)> ResetAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<(bool, string?)>((true, null));
    }

    private sealed class StubSession(bool isAuthenticated = false, IReadOnlySet<PosPermission>? grants = null) : IPosSession
    {
        public UserAccount? User => null;
        public WorkSession? WorkSession => null;
        public bool IsAuthenticated => isAuthenticated;
        public bool HasOpenShift => isAuthenticated;
        public string HomePath => "/";
        public event Action? Changed { add { } remove { } }
        public Task<bool> NeedsSetupAsync() => Task.FromResult(false);
        public Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password)
            => Task.FromResult<(bool, string?)>((false, "stub"));
        public Task<(bool Success, string? Error)> LoginAsync(string username, string password)
            => Task.FromResult<(bool, string?)>((false, "stub"));
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash, DateOnly? businessDate = null)
            => Task.FromResult<(bool, string?)>((false, "stub"));
        public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null)
            => Task.FromResult<(bool, string?)>((false, "stub"));
        public bool HasPermission(PosPermission permission) => grants?.Contains(permission) ?? false;
        public void RememberRequestedPath(string path) { }
        public string TakeDestination() => "/";
        public void Logout() { }
        public Task RefreshAsync() => Task.CompletedTask;
    }

    private sealed class StubSettingsStore(FeatureToggleSettings? features = null) : ISettingsStore
    {
        public Task<decimal> GetVatRateAsync() => Task.FromResult(0.08m);
        public Task SetVatRateAsync(decimal rate) => Task.CompletedTask;
        public Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() => Task.FromResult(features ?? new FeatureToggleSettings());
    }
}
