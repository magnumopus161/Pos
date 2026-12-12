using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Pos.Uno.Tests.Migrated;

/// <summary>
/// Locks the page-scrolling contract. A page that lets its content scroll horizontally next to a vertical
/// scroller shows two scrollbars and pushes every control off-screen, which is what happened on the LAN pages.
/// A page may only scroll horizontally through a nested scroller that is height-bounded (dialogs, wide tables).
/// </summary>
public sealed class UnoLayoutScrollContractTests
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

    private static string[] PageFiles() =>
        Directory.GetFiles(Path.Combine(FindRepoRoot(), "src", "Pos.Uno", "Presentation"), "*Page.xaml");

    [Fact]
    public void EveryScrollViewer_disables_horizontal_scrolling_by_default()
    {
        var offenders = new List<string>();
        foreach (var file in PageFiles())
        {
            var depth = 0;
            foreach (Match match in Regex.Matches(File.ReadAllText(file), @"<ScrollViewer\b[^>]*>|</ScrollViewer>|<ScrollViewer\b[^>]*/>"))
            {
                var text = match.Value;
                if (text.StartsWith("</", StringComparison.Ordinal))
                {
                    depth = Math.Max(0, depth - 1);
                    continue;
                }

                var bounded = Regex.IsMatch(text, @"\bMaxHeight=""|Height=""\d");
                if (!text.Contains(@"HorizontalScrollBarVisibility=""Disabled""", StringComparison.Ordinal) && !bounded)
                {
                    offenders.Add($"{Path.GetFileName(file)}: {Collapse(text)}");
                }

                if (text.EndsWith("/>", StringComparison.Ordinal))
                {
                    continue;
                }

                depth++;
            }
        }

        Assert.True(offenders.Count == 0, "ScrollViewer without HorizontalScrollBarVisibility=\"Disabled\":\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void A_page_does_not_paint_a_second_vertical_scroller_inside_its_page_scroller()
    {
        var offenders = new List<string>();
        foreach (var file in PageFiles())
        {
            var text = File.ReadAllText(file);
            var depth = 0;
            foreach (Match match in Regex.Matches(text, @"<ScrollViewer\b[^>]*>|</ScrollViewer>|<ScrollViewer\b[^>]*/>"))
            {
                var tag = match.Value;
                if (tag.StartsWith("</", StringComparison.Ordinal))
                {
                    depth = Math.Max(0, depth - 1);
                    continue;
                }

                // Nested scrollers are fine when they are height-bounded (dialog bodies, list panes).
                var bounded = Regex.IsMatch(tag, @"\bMaxHeight=""|Height=""\d|\bGrid\.Row=""\d""");
                if (depth > 0 && !bounded)
                {
                    offenders.Add($"{Path.GetFileName(file)}: {Collapse(tag)}");
                }

                if (!tag.EndsWith("/>", StringComparison.Ordinal))
                {
                    depth++;
                }
            }
        }

        Assert.True(offenders.Count == 0, "Unbounded nested ScrollViewer inside a page scroller:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void Lan_entry_pages_are_single_scroller_cards()
    {
        var root = Path.Combine(FindRepoRoot(), "src", "Pos.Uno", "Presentation");
        foreach (var name in new[] { "ConnectServerPage.xaml", "WaiterDevicesPage.xaml" })
        {
            var text = File.ReadAllText(Path.Combine(root, name));
            Assert.Equal(1, Regex.Matches(text, "<ScrollViewer").Count);
            Assert.Contains(@"HorizontalScrollBarVisibility=""Disabled""", text, StringComparison.Ordinal);
            Assert.Contains("controls:PosPageHeader", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Lan_pages_explain_which_machine_they_belong_to()
    {
        var root = Path.Combine(FindRepoRoot(), "src", "Pos.Uno", "Presentation");
        var clients = File.ReadAllText(Path.Combine(root, "ConnectServerPage.xaml"));
        var waiters = File.ReadAllText(Path.Combine(root, "WaiterDevicesPage.xaml"));

        Assert.Contains("máy khách", clients, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("máy chủ", waiters, StringComparison.OrdinalIgnoreCase);
    }

    private static string Collapse(string tag) => Regex.Replace(tag, @"\s+", " ").Trim();
}
