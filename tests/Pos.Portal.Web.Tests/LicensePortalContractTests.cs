using System.Text.RegularExpressions;

namespace Pos.Portal.Web.Tests;

/// <summary>
/// Contract coverage for the public local-first licence website.
/// The site must present pricing, download/install/backup/contact guidance and the purchase/download
/// pages, must not introduce native form controls where a library component exists, and must sell nothing else.
/// </summary>
public sealed class LicensePortalContractTests
{
    private static readonly string Root = FindRoot();
    private static string PagesDirectory => Path.Combine(Root, "src", "Pos.Portal.Web", "Components", "Pages");
    private static string ComponentsDirectory => Path.Combine(Root, "src", "Pos.Portal.Web", "Components");
    private static string PortalRoot => Path.Combine(Root, "src", "Pos.Portal.Web");

    static string Pages => string.Join('\n', Directory.GetFiles(PagesDirectory, "*.razor").Select(File.ReadAllText));

    [Fact]
    public void Portal_pages_cover_pricing_download_install_contact_and_the_purchase_flow()
    {
        var components = string.Join('\n', Directory.GetFiles(ComponentsDirectory, "*.razor").Select(File.ReadAllText));

        Assert.Contains("@page \"/pricing\"", Pages);
        Assert.Contains("@page \"/download\"", Pages);
        Assert.Contains("@page \"/guides/install\"", Pages);
        Assert.DoesNotContain("@page \"/guides/backup\"", Pages);
        Assert.Contains("@page \"/account/verify\"", Pages);
        Assert.Contains("@page \"/contact\"", Pages);
        Assert.DoesNotContain("@page \"/portal\"", Pages);
        Assert.Contains("app.MapGet(\"/portal\"", File.ReadAllText(Path.Combine(PortalRoot, "Program.cs")));
        Assert.Contains("@page \"/don-hang\"", Pages);
        Assert.Contains("@page \"/admin\"", Pages);
        Assert.Contains("PortalPlanCatalog.All", Pages);
        Assert.Contains("Không bắt buộc", components);
    }

    [Fact]
    public void Portal_pages_use_the_local_published_catalogue_instead_of_the_desktop_core_catalogue()
    {
        Assert.DoesNotContain("LicensePlans.All", Pages, StringComparison.Ordinal);
        Assert.DoesNotContain("LicenseModules.", Pages, StringComparison.Ordinal);

        var catalogue = File.ReadAllText(Path.Combine(PortalRoot, "PortalPlanCatalog.cs"));
        Assert.Contains("Pos.Core.LicensePlans", catalogue, StringComparison.Ordinal);
        Assert.Contains("PortalPricingTests", catalogue, StringComparison.Ordinal);
    }

    [Fact]
    public void Portal_pages_never_hardcode_a_price_the_catalogue_defines()
    {
        // A price typed into markup would bypass the published catalogue and the checkout total.
        foreach (var literal in new[] { "690.000", "990.000", "1.490.000", "2.490.000", "690_000", "1_490_000", "2_490_000" })
            Assert.DoesNotContain(literal, Pages, StringComparison.Ordinal);
    }

    [Fact]
    public void Portal_pages_do_not_use_native_form_controls()
    {
        // Hidden inputs required for form state are the documented exception; every visible control
        // must come from the shared Unpoly.Blazor.Shadcn library.
        // Hidden inputs required for form state are the documented exception; every visible control
        // must come from the shared Unpoly.Blazor.Shadcn library. The match is case-sensitive on
        // purpose: library components are written <Input>/<Select>, so only real native elements match.
        var nativeControl = new Regex("<(input|select|textarea)\\b(?![^>]*type=\"hidden\")");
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
            // Password controls on the account page are expected; credential literals are not.
            Assert.DoesNotContain("SmtpPassword", text, StringComparison.Ordinal);
            Assert.DoesNotContain("PayOsChecksumKey", text, StringComparison.Ordinal);
            Assert.DoesNotContain("localhost", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("api_key", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("POS_LICENSE_PRIVATE_KEY_PEM", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Old_purchase_route_has_no_guest_form_and_site_keeps_sales_data_local()
    {
        var endpoints = File.ReadAllText(Path.Combine(FindRoot(), "src", "Pos.Portal.Web", "Program.cs"));
        var home = File.ReadAllText(Path.Combine(PagesDirectory, "Home.razor"));
        Assert.False(File.Exists(Path.Combine(PagesDirectory, "Portal.razor")));
        Assert.Contains("Results.Redirect(\"/pricing\"", endpoints, StringComparison.Ordinal);
        Assert.Contains("giữ dữ liệu trên máy Windows", home, StringComparison.Ordinal);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
