using System.Text.RegularExpressions;

namespace Pos.Commercial.Tests;

/// <summary>
/// Contract coverage for the repurposed local-first license portal website.
/// The portal must present pricing, download/install/backup/contact guidance and must not
/// introduce native form controls where a library component exists.
/// </summary>
public sealed class LicensePortalContractTests
{
    private static readonly string Root = FindRoot();
    private static string PagesDirectory => Path.Combine(Root, "src", "Pos.Commercial.Web", "Components", "Pages");
    private static string ComponentsDirectory => Path.Combine(Root, "src", "Pos.Commercial.Web", "Components");

    [Fact]
    public void Portal_pages_cover_pricing_download_install_backup_and_contact()
    {
        var pages = string.Join('\n', Directory.GetFiles(PagesDirectory, "*.razor").Select(File.ReadAllText));
        var components = string.Join('\n', Directory.GetFiles(ComponentsDirectory, "*.razor").Select(File.ReadAllText));

        Assert.Contains("@page \"/pricing\"", pages);
        Assert.Contains("@page \"/download\"", pages);
        Assert.Contains("@page \"/guides/install\"", pages);
        Assert.Contains("@page \"/guides/backup\"", pages);
        Assert.Contains("@page \"/contact\"", pages);
        Assert.Contains("LicensePlans.All", pages);
        Assert.Contains("Không bắt buộc", components);
    }

    [Fact]
    public void Portal_pages_do_not_use_native_form_controls()
    {
        // Hidden inputs required for form state are the documented exception; every visible control
        // must come from the shared Unpoly.Blazor.Shadcn library.
        var nativeControl = new Regex("<(input|select|textarea)\\b(?![^>]*type=\"hidden\")", RegexOptions.IgnoreCase);
        foreach (var file in Directory.GetFiles(PagesDirectory, "*.razor"))
        {
            Assert.False(nativeControl.IsMatch(File.ReadAllText(file)), $"Native form control found in {Path.GetFileName(file)}");
        }
    }

    [Fact]
    public void Portal_pages_do_not_expose_secrets_or_internal_endpoints()
    {
        foreach (var file in Directory.GetFiles(PagesDirectory, "*.razor"))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("password", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("localhost", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("api_key", text, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
