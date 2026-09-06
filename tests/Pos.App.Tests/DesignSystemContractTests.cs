using System.Text.RegularExpressions;

namespace Pos.App.Tests;

public sealed partial class DesignSystemContractTests
{
    [Fact]
    public void Razor_components_do_not_use_drop_shadow_tokens()
    {
        var violations = RazorFiles()
            .SelectMany(path => ShadowTokenRegex().Matches(File.ReadAllText(path))
                .Where(match => match.Value != "shadow-none")
                .Select(match => $"{Relative(path)} uses '{match.Value}'. Use flat surfaces with shadow-none."))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void App_ui_does_not_define_raw_hex_colors_outside_brand_tokens()
    {
        var allowed = Path.GetFullPath(RepositoryPath("src/Pos.App/wwwroot/brand.css"));
        var files = Directory.EnumerateFiles(RepositoryPath("src/Pos.App"), "*.*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".razor", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
            .Where(path => Path.GetFullPath(path) != allowed)
            .Where(path => !string.Equals(Path.GetFileName(path), "app.css", StringComparison.OrdinalIgnoreCase))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") && !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"));

        var violations = files
            .SelectMany(path => HexColorRegex().Matches(File.ReadAllText(path))
                .Select(match => $"{Relative(path)} contains raw color '{match.Value}'. Add/use a token in brand.css instead."))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Authenticated_page_titles_use_shared_display_header_type()
    {
        var requiredTitleClass = new[] { "font-display", "text-2xl", "font-bold", "tracking-tight", "sm:text-3xl" };
        var pages = new[]
        {
            "Checkout.razor",
            "CloseShift.razor",
            "DailyRevenueReport.razor",
            "MenuManagement.razor",
            "Orders.razor",
            "Settings.razor",
            "TransactionHistory.razor",
            "UserManagement.razor"
        };

        var violations = pages
            .Select(file => RepositoryPath("src/Pos.App/Components/Pages", file))
            .Select(path => (path, match: H1ClassRegex().Match(File.ReadAllText(path))))
            .Where(item => !item.match.Success || requiredTitleClass.Any(token => !item.match.Groups[1].Value.Contains(token, StringComparison.Ordinal)))
            .Select(item => $"{Relative(item.path)} h1 must use shared authenticated header classes: {string.Join(' ', requiredTitleClass)}")
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Focused_route_titles_do_not_show_control_focus_rings()
    {
        var css = File.ReadAllText(RepositoryPath("src/Pos.App/wwwroot/compact.css"));

        Assert.Contains("h1[tabindex=\"-1\"]:focus", css);
        Assert.Contains("outline: none !important", css);
        Assert.Contains("box-shadow: none !important", css);
    }

    [Fact]
    public void Editor_dialogs_use_flat_compact_product_dialog_surface()
    {
        var violations = RazorFiles()
            .SelectMany(path => DialogOpenRegex().Matches(File.ReadAllText(path))
                .Where(match => match.Value.Contains("data-purpose=", StringComparison.Ordinal) && match.Value.Contains("editor-dialog", StringComparison.Ordinal))
                .Where(match => !match.Value.Contains("rounded-xl", StringComparison.Ordinal) ||
                                !match.Value.Contains("bg-card", StringComparison.Ordinal) ||
                                !match.Value.Contains("shadow-none", StringComparison.Ordinal) ||
                                !match.Value.Contains("gap-0", StringComparison.Ordinal))
                .Select(_ => $"{Relative(path)} editor dialog must use rounded-xl bg-card gap-0 shadow-none."))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    private static IEnumerable<string> RazorFiles() =>
        Directory.EnumerateFiles(RepositoryPath("src/Pos.App/Components"), "*.razor", SearchOption.AllDirectories);

    private static string RepositoryPath(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(new[] { directory.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate) || Directory.Exists(candidate)) return candidate;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException($"Could not locate repository path '{Path.Combine(parts)}'.");
    }

    private static string Relative(string path) => Path.GetRelativePath(RepositoryPath("."), path).Replace('\\', '/');

    [GeneratedRegex(@"\bshadow-(?!none\b)[A-Za-z0-9_/\[\].:-]+|\bshadow-e\d+\b")]
    private static partial Regex ShadowTokenRegex();

    [GeneratedRegex(@"#[0-9a-fA-F]{3,8}\b")]
    private static partial Regex HexColorRegex();

    [GeneratedRegex(@"<h1[^>]*class=""([^""]*)""", RegexOptions.Singleline)]
    private static partial Regex H1ClassRegex();

    [GeneratedRegex(@"<Dialog\b[^>]*>", RegexOptions.Singleline)]
    private static partial Regex DialogOpenRegex();
}
