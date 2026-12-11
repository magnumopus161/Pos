using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Pos.Portal.Web.Tests;

/// <summary>
/// The Pos licence website must stay a single, self-contained project: no Pos.Core/Pos.Data reference,
/// no external database and no vendor cloud dependency. It owns exactly one database of its own — the
/// orders it needs to sell a licence — and nothing else. Pages are plain HTML templates with one tiny
/// server-side placeholder step, so the project must not grow a component library or a client framework.
/// These tests read the repository on disk, so the isolation they assert cannot be undone silently.
/// </summary>
public sealed class PortalArchitectureTests
{
    private static readonly string Root = FindRoot();
    private static string PortalRoot => Path.Combine(Root, "src", "Pos.Portal.Web");
    private static string TemplatesDirectory => Path.Combine(PortalRoot, "Html");

    static IEnumerable<string> PortalSources() =>
        Directory.GetFiles(PortalRoot, "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(PortalRoot, "*.html", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    [Fact]
    public void Portal_website_only_references_local_storage_and_no_component_library()
    {
        var project = XDocument.Load(Path.Combine(PortalRoot, "Pos.Portal.Web.csproj"));

        var packages = project.Descendants("PackageReference").Select(x => (string?)x.Attribute("Include") ?? "")
            .OrderBy(name => name, StringComparer.Ordinal).ToArray();
        Assert.Equal(["SQLitePCLRaw.bundle_green", "SQLitePCLRaw.lib.e_sqlite3", "sqlite-net-pcl"], packages);
        foreach (var forbidden in new[] { "EntityFrameworkCore", "Npgsql", "OpenIdConnect", "Pos.Core", "Pos.Data", "Unpoly", "Blazor" })
            Assert.DoesNotContain(packages, package => package.Contains(forbidden, StringComparison.OrdinalIgnoreCase));

        // A submodule/project reference would reintroduce the component library the plain-HTML site dropped.
        Assert.Empty(project.Descendants("ProjectReference"));
    }

    [Fact]
    public void Portal_source_never_reaches_into_pos_domain_data_or_cloud_projects()
    {
        var forbidden = new[] { "Pos.Core", "Pos.Data", "Pos.Cloud", "Pos.Commercial" };
        foreach (var file in PortalSources())
        {
            var text = File.ReadAllText(file);
            foreach (var name in forbidden)
            {
                Assert.False(text.Contains($"using {name}", StringComparison.Ordinal), $"{Path.GetFileName(file)} must not import {name}.");
                Assert.False(text.Contains($"{name}.csproj", StringComparison.Ordinal), $"{Path.GetFileName(file)} must not reference {name}.");
            }
        }
    }

    [Fact]
    public void Portal_never_ships_licence_signing_material()
    {
        // PortalLicensing.cs legitimately names the PEM headers to detect a pasted key; a whole key block
        // (header, base64 body and footer) in the tree is what must never happen.
        var keyBlock = new Regex(@"-----BEGIN [A-Z ]*PRIVATE KEY-----[\s\S]{40,}?-----END [A-Z ]*PRIVATE KEY-----");
        foreach (var file in PortalSources())
            Assert.False(keyBlock.IsMatch(File.ReadAllText(file)), $"{Path.GetFileName(file)} must not contain a private key.");

        var options = File.ReadAllText(Path.Combine(PortalRoot, "PortalOptions.cs"));
        Assert.Contains("POS_LICENSE_PRIVATE_KEY_PEM", options, StringComparison.Ordinal);
    }

    [Fact]
    public void Portal_host_uses_local_cookie_sessions_and_serves_payment_and_licence_endpoints()
    {
        var program = File.ReadAllText(Path.Combine(PortalRoot, "Program.cs"));
        foreach (var forbidden in new[] { "ConnectionString", "AddDbContext", "Npgsql", "OpenIdConnect" })
            Assert.False(program.Contains(forbidden, StringComparison.Ordinal), $"Program.cs must not configure {forbidden}.");

        // Plain HTML: no Razor components, no Unpoly, no client framework in the host either.
        Assert.DoesNotContain("AddRazorComponents", program, StringComparison.Ordinal);
        Assert.DoesNotContain("MapRazorComponents", program, StringComparison.Ordinal);
        Assert.DoesNotContain("AddUnpoly", program, StringComparison.Ordinal);
        Assert.DoesNotContain("UseUnpoly", program, StringComparison.Ordinal);
        Assert.Contains("MapPortalPages", program, StringComparison.Ordinal);
        Assert.Contains("UseStaticFiles", program, StringComparison.Ordinal);
        Assert.Contains("AddCookie", program, StringComparison.Ordinal);
        Assert.Contains("PersistKeysToFileSystem", program, StringComparison.Ordinal);
        // Antiforgery is a framework requirement for the plain HTML POST forms.
        Assert.Contains("AddAntiforgery", program, StringComparison.Ordinal);
        Assert.Contains("MapPortalEndpoints", program, StringComparison.Ordinal);
        Assert.Contains("PortalOrderStore", program, StringComparison.Ordinal);

        var endpoints = File.ReadAllText(Path.Combine(PortalRoot, "PortalEndpoints.cs"));
        Assert.Contains("/api/payments/payos/webhook", endpoints, StringComparison.Ordinal);
        Assert.Contains("/license/{reference}", endpoints, StringComparison.Ordinal);
    }

    [Fact]
    public void Portal_templates_are_static_markup_filled_by_the_server()
    {
        // Every page is an .html file; no .razor/.cshtml may return.
        Assert.Empty(Directory.GetFiles(PortalRoot, "*.razor", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")));
        Assert.Empty(Directory.GetFiles(PortalRoot, "*.cshtml", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")));

        var templates = Directory.GetFiles(TemplatesDirectory, "*.html").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(
            [
                "account.html", "admin.html", "concept.html", "contact.html", "design-options.html", "download.html",
                "error.html", "home.html", "install.html", "layout.html", "order-lookup.html", "pricing.html", "verify.html",
            ],
            templates);

        // The layout links the plain stylesheet, not a library bundle.
        var layout = File.ReadAllText(Path.Combine(TemplatesDirectory, "layout.html"));
        Assert.Contains("/portal.css", layout, StringComparison.Ordinal);
        Assert.DoesNotContain("_content/", layout, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", layout, StringComparison.OrdinalIgnoreCase);

        // Forms post natively (full page navigation) and carry the antiforgery field.
        foreach (var file in Directory.GetFiles(TemplatesDirectory, "*.html"))
        {
            var text = File.ReadAllText(file);
            foreach (Match form in Regex.Matches(text, "<form\\b[^>]*>", RegexOptions.Singleline))
            {
                Assert.Contains("method=\"post\"", form.Value, StringComparison.Ordinal);
                Assert.Contains("{{antiforgery|raw}}", text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Deleted_commercial_saas_projects_are_gone_from_the_repository_and_solution()
    {
        foreach (var removed in new[]
                 {
                     "src/Pos.Commercial/Pos.Commercial.csproj",
                     "src/Pos.Commercial.Contracts/Pos.Commercial.Contracts.csproj",
                     "src/Pos.Commercial.Infrastructure/Pos.Commercial.Infrastructure.csproj",
                     "src/Pos.Commercial.Migrations/Pos.Commercial.Migrations.csproj",
                     "tests/Pos.Commercial.Tests/Pos.Commercial.Tests.csproj",
                     "tests/Pos.Commercial.IntegrationTests/Pos.Commercial.IntegrationTests.csproj",
                     "tests/Pos.Commercial.E2E.Tests/Pos.Commercial.E2E.Tests.csproj",
                 })
            Assert.False(File.Exists(Path.Combine(Root, removed.Replace('/', Path.DirectorySeparatorChar))), $"{removed} must stay removed: the local-first product has no SaaS backend.");

        Assert.Empty(Directory.GetFiles(Path.Combine(Root, "src"), "Pos.Commercial*.csproj", SearchOption.AllDirectories));
        Assert.Empty(Directory.GetFiles(Path.Combine(Root, "tests"), "Pos.Commercial*.csproj", SearchOption.AllDirectories));

        Assert.DoesNotContain("Pos.Commercial", File.ReadAllText(Path.Combine(Root, "Pos.slnx")), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(PortalRoot, "Pos.Portal.Web.csproj")));
    }

    [Fact]
    public void Portal_account_page_is_local_and_operator_page_is_not_advertised()
    {
        // The account flow is cookie based, so no page may declare an authorization attribute.
        var routes = File.ReadAllText(Path.Combine(PortalRoot, "PortalPages.cs"));
        Assert.Contains("MapGet(\"/account\"", routes, StringComparison.Ordinal);
        Assert.DoesNotContain("[Authorize]", routes, StringComparison.Ordinal);
        Assert.DoesNotContain("[AllowAnonymous]", routes, StringComparison.Ordinal);

        // The operator page is deliberately not advertised in the public navigation.
        var layout = File.ReadAllText(Path.Combine(TemplatesDirectory, "layout.html"));
        Assert.DoesNotContain("/admin", layout, StringComparison.Ordinal);
        Assert.DoesNotContain("/guides/backup", layout, StringComparison.Ordinal);
        Assert.Contains("/don-hang", layout, StringComparison.Ordinal);
        Assert.Contains("/account", layout, StringComparison.Ordinal);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
