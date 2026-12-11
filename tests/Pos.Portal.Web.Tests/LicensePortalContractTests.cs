using System.Text.RegularExpressions;

namespace Pos.Portal.Web.Tests;

/// <summary>
/// Contract coverage for the public local-first licence website.
/// Pages are plain HTML templates filled by <c>PortalHtml</c>; there is no component library and no client
/// framework, so these contracts guard the markup, the routes and the catalogue wiring instead.
/// </summary>
public sealed class LicensePortalContractTests
{
    private static readonly string Root = FindRoot();
    private static string TemplatesDirectory => Path.Combine(Root, "src", "Pos.Portal.Web", "Html");
    private static string PortalRoot => Path.Combine(Root, "src", "Pos.Portal.Web");

    static string Templates => string.Join('\n', Directory.GetFiles(TemplatesDirectory, "*.html").Select(File.ReadAllText));
    static string RouteSource => File.ReadAllText(Path.Combine(PortalRoot, "PortalPages.cs"));

    [Fact]
    public void Portal_routes_cover_pricing_download_install_contact_and_the_purchase_flow()
    {
        foreach (var route in new[] { "/pricing", "/download", "/guides/install", "/account/verify", "/contact", "/don-hang", "/admin" })
            Assert.Contains($"MapGet(\"{route}", RouteSource, StringComparison.Ordinal);

        // Retired routes stay bookmark-only redirects and never come back as pages.
        Assert.DoesNotContain("MapGet(\"/guides/backup\"", RouteSource, StringComparison.Ordinal);
        Assert.DoesNotContain("MapGet(\"/portal\"", RouteSource, StringComparison.Ordinal);
        Assert.Contains("app.MapGet(\"/portal\"", File.ReadAllText(Path.Combine(PortalRoot, "Program.cs")), StringComparison.Ordinal);

        Assert.Contains("PortalPlanCatalog.All", RouteSource, StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(TemplatesDirectory, "account.html")));
        Assert.True(File.Exists(Path.Combine(TemplatesDirectory, "pricing.html")));
        Assert.True(File.Exists(Path.Combine(TemplatesDirectory, "order-lookup.html")));
    }

    [Fact]
    public void Portal_pages_use_the_local_published_catalogue_instead_of_the_desktop_core_catalogue()
    {
        var runtime = Templates + RouteSource;
        Assert.DoesNotContain("LicensePlans.All", runtime, StringComparison.Ordinal);
        Assert.DoesNotContain("LicenseModules.", runtime, StringComparison.Ordinal);
        Assert.DoesNotContain("Pos.Core", RouteSource, StringComparison.Ordinal);

        var catalogue = File.ReadAllText(Path.Combine(PortalRoot, "PortalPlanCatalog.cs"));
        Assert.Contains("Pos.Core.LicensePlans", catalogue, StringComparison.Ordinal);
        Assert.Contains("PortalPricingTests", catalogue, StringComparison.Ordinal);
    }

    [Fact]
    public void Portal_pages_never_hardcode_a_price_the_catalogue_defines()
    {
        // A price typed into markup or a route would bypass the published catalogue and the checkout total.
        var runtime = Templates + RouteSource;
        foreach (var literal in new[] { "690.000", "990.000", "1.490.000", "2.490.000", "690_000", "1_490_000", "2_490_000" })
            Assert.DoesNotContain(literal, runtime, StringComparison.Ordinal);
    }

    [Fact]
    public void Portal_templates_are_plain_html_with_labelled_controls()
    {
        foreach (var file in Directory.GetFiles(TemplatesDirectory, "*.html"))
        {
            var text = File.ReadAllText(file);
            Assert.DoesNotContain("@page", text, StringComparison.Ordinal);
            Assert.DoesNotContain("blazor", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("unpoly", text, StringComparison.OrdinalIgnoreCase);

            foreach (Match control in Regex.Matches(text, "<(?:input|select|textarea)\\b[^>]*>", RegexOptions.Singleline))
            {
                var tag = control.Value;
                // Hidden inputs carry form state (antiforgery, plan, ids) and need no visible label.
                if (string.Equals(tag, string.Empty, StringComparison.Ordinal)
                    || tag.Contains("type=\"hidden\"", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var id = Regex.Match(tag, "id=\"(?<id>[^\"]+)\"").Groups["id"].Value;
                Assert.False(string.IsNullOrWhiteSpace(id), $"Control without id in {Path.GetFileName(file)}: {tag}");
                Assert.Contains($"for=\"{id}\"", text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Portal_pages_do_not_expose_secrets_or_internal_endpoints()
    {
        foreach (var file in Directory.GetFiles(TemplatesDirectory, "*.html"))
        {
            var text = File.ReadAllText(file);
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
        var endpoints = File.ReadAllText(Path.Combine(Root, "src", "Pos.Portal.Web", "Program.cs"));
        var home = File.ReadAllText(Path.Combine(TemplatesDirectory, "home.html"));
        Assert.False(File.Exists(Path.Combine(TemplatesDirectory, "portal.html")));
        Assert.Contains("Results.Redirect(\"/pricing\"", endpoints, StringComparison.Ordinal);
        Assert.Contains("Dữ liệu lưu tại máy", home, StringComparison.Ordinal);
        // Guest checkout must not exist: a purchase always starts from a verified account.
        Assert.DoesNotContain("MapPost(\"/portal\"", RouteSource, StringComparison.Ordinal);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
