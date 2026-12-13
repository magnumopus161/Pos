using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Pos.Core;
using Pos.Uno.Services;

namespace Pos.Uno.Tests.Migrated;

public sealed class UnoDesignAndXamlContractTests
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

    [Fact]
    public void SeededProductImages_AllEightJpgsExistWithValidJpegHeaders()
    {
        var root = FindRepoRoot();
        var dir = Path.Combine(root, "src", "Pos.Uno", "Assets", "img", "products");
        var expected = new[]
        {
            "phuc-long-milk-tea.jpg",
            "oolong-milk-tea.jpg",
            "chocolate-milk-tea.jpg",
            "black-milk-tea.jpg",
            "matcha-milk-tea.jpg",
            "jasmine-milk-tea.jpg",
            "longan-lotus-milk-tea.jpg",
            "oolong-jasmine-konjac-milk-tea.jpg"
        };

        foreach (var name in expected)
        {
            var path = Path.Combine(dir, name);
            Assert.True(File.Exists(path), $"Missing image asset: {path}");
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length > 10_000, $"Image asset unexpectedly small: {name}");
            Assert.Equal((byte)0xFF, bytes[0]);
            Assert.Equal((byte)0xD8, bytes[1]);
        }

        Assert.Empty(Directory.GetFiles(dir, "*.svg"));
    }

    [Fact]
    public void BundledTypography_UsesAssetNamesThatSurviveAndroidPackaging()
    {
        var root = FindRepoRoot();
        var fontsDir = Path.Combine(root, "src", "Pos.Uno", "Assets", "Fonts");
        var xaml = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno", "Styles", "BrandTokens.xaml"));
        var assetPaths = Regex.Matches(xaml, @"ms-appx:///Assets/Fonts/([^#<]+\.ttf)")
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        Assert.NotEmpty(assetPaths);
        foreach (var assetPath in assetPaths)
        {
            Assert.DoesNotContain('-', assetPath);
            Assert.True(File.Exists(Path.Combine(fontsDir, assetPath)), $"Missing bundled font asset: {assetPath}");
        }
    }

    [Fact]
    public void UnoPages_ContainZeroBlazorOrHtmlMarkup_AndOperationalPagesUseSharedHeader()
    {
        var root = FindRepoRoot();
        var pagesDir = Path.Combine(root, "src", "Pos.Uno", "Presentation");
        var xamlFiles = Directory.GetFiles(pagesDir, "*Page.xaml");
        Assert.NotEmpty(xamlFiles);

        var fullBleedExceptions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "SetupPage.xaml",
            "LoginPage.xaml",
            "OpenShiftPage.xaml",
            "CheckoutPage.xaml",
            "OrderScreenPage.xaml",
            "MainShellPage.xaml"
        };

        foreach (var file in xamlFiles)
        {
            var fileName = Path.GetFileName(file);
            var xaml = File.ReadAllText(file);

            Assert.DoesNotContain("@page", xaml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<div", xaml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<select", xaml, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("BlazorWebView", xaml, StringComparison.OrdinalIgnoreCase);

            if (!fullBleedExceptions.Contains(fileName))
            {
                Assert.Contains("PosPageHeader", xaml, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void OrderScreenAndMenuManagement_ProductThumbnailsUseUniformAspectPreservation()
    {
        var root = FindRepoRoot();
        var orderXaml = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno", "Presentation", "OrderScreenPage.xaml"));
        var menuXaml = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno", "Presentation", "MenuManagementPage.xaml"));

        Assert.Contains("Stretch=\"Uniform\"", orderXaml, StringComparison.Ordinal);
        Assert.Contains("Stretch=\"Uniform\"", menuXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("InverseBoolToVisibility}\"\r\n", orderXaml, StringComparison.Ordinal);
        Assert.DoesNotContain("IsEnabled=\"{Binding IsDisabled, Converter={StaticResource InverseBoolToVisibility}}\"", orderXaml, StringComparison.Ordinal);
    }

    [Fact]
    public void DenseInputForms_UseReadableWidthsAndSharedControlStyles()
    {
        var root = FindRepoRoot();
        var styles = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno", "Styles", "CompactControls.xaml"));
        Assert.Contains("<Style TargetType=\"ComboBox\">", styles, StringComparison.Ordinal);
        Assert.Contains("<Style TargetType=\"CalendarDatePicker\">", styles, StringComparison.Ordinal);
        Assert.Contains("x:Key=\"PosFormGridStyle\"", styles, StringComparison.Ordinal);

        var customers = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno", "Presentation", "CustomerManagementPage.xaml"));
        Assert.Contains("Grid.Row=\"2\" Grid.Column=\"0\" Grid.ColumnSpan=\"3\"", customers, StringComparison.Ordinal);
        Assert.DoesNotContain("<ColumnDefinition Width=\"130\" />", customers, StringComparison.Ordinal);

        var settings = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno", "Presentation", "SettingsPage.xaml"));
        Assert.DoesNotContain("<ColumnDefinition Width=\"80\" />", settings, StringComparison.Ordinal);
        Assert.DoesNotContain("<ColumnDefinition Width=\"90\" />", settings, StringComparison.Ordinal);
        Assert.Contains("Style=\"{StaticResource PosFormGridStyle}\"", settings, StringComparison.Ordinal);

        foreach (var page in new[] { "PricingManagementPage.xaml", "PromotionManagementPage.xaml", "DailyRevenueReportPage.xaml", "TransactionHistoryPage.xaml" })
        {
            var xaml = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno", "Presentation", page));
            Assert.Contains("Style=\"{StaticResource PosFormGridStyle}\"", xaml, StringComparison.Ordinal);
            Assert.Contains("Grid.Row=\"1\" Grid.Column=\"1\"", xaml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void NavigationCatalog_EveryRouteHasUniqueHref_AndIsWiredInMainShellPage()
    {
        var root = FindRepoRoot();
        var mainShellCs = File.ReadAllText(Path.Combine(root, "src", "Pos.Uno", "Presentation", "MainShellPage.xaml.cs"));

        var hrefs = NavigationCoordinator.Catalog.Select(d => d.Href).ToList();
        Assert.Equal(hrefs.Count, hrefs.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var dest in NavigationCoordinator.Catalog)
        {
            Assert.True(dest.IsImplementedInPhase1, $"Destination {dest.Label} should be marked implemented.");
            Assert.Contains($"PosRoute.{dest.Route}", mainShellCs, StringComparison.Ordinal);
        }

        // Check no broken BlazorHybrid references exist in Pos.Uno XAML/CS.
        var unoFiles = Directory.GetFiles(Path.Combine(root, "src", "Pos.Uno"), "*.*", SearchOption.AllDirectories)
            .Where(f => !f.Contains("\\bin\\", StringComparison.OrdinalIgnoreCase)
                     && !f.Contains("\\obj\\", StringComparison.OrdinalIgnoreCase)
                     && (f.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase)));

        foreach (var f in unoFiles)
        {
            var text = File.ReadAllText(f);
            Assert.False(Regex.IsMatch(text, @"BlazorHybrid|Microsoft\.Maui|BlazorWebView"),
                $"Unexpected MAUI/BlazorHybrid reference in {f}");
        }
    }
}
