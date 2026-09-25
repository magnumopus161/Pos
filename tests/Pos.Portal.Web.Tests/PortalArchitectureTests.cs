using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Pos.Portal.Web.Tests;

/// <summary>
/// The Pos licence website must stay a single, self-contained project: no Pos.Core/Pos.Data reference,
/// no external database and no vendor cloud dependency. It owns exactly one database of
/// its own — the orders it needs to sell a licence — and nothing else.
/// These tests read the repository on disk, so the isolation they assert cannot be undone silently.
/// </summary>
public sealed class PortalArchitectureTests
{
    private static readonly string Root = FindRoot();
    private static string PortalRoot => Path.Combine(Root, "src", "Pos.Portal.Web");

    static IEnumerable<string> PortalSources() =>
        Directory.GetFiles(PortalRoot, "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(PortalRoot, "*.razor", SearchOption.AllDirectories))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    [Fact]
    public void Portal_website_only_references_the_shared_component_library_and_local_storage()
    {
        var project = XDocument.Load(Path.Combine(PortalRoot, "Pos.Portal.Web.csproj"));

        var packages = project.Descendants("PackageReference").Select(x => (string?)x.Attribute("Include") ?? "")
            .OrderBy(name => name, StringComparer.Ordinal).ToArray();
        Assert.Equal(["SQLitePCLRaw.bundle_green", "SQLitePCLRaw.lib.e_sqlite3", "Unpoly.Blazor", "sqlite-net-pcl"], packages);
        foreach (var forbidden in new[] { "EntityFrameworkCore", "Npgsql", "OpenIdConnect", "Pos.Core", "Pos.Data" })
            Assert.DoesNotContain(packages, package => package.Contains(forbidden, StringComparison.OrdinalIgnoreCase));

        var references = project.Descendants("ProjectReference")
            .Select(x => ((string?)x.Attribute("Include"))!.Replace('\\', '/'))
            .ToArray();
        var reference = Assert.Single(references);
        Assert.EndsWith("Unpoly.Blazor.Shadcn/src/Unpoly.Blazor.Shadcn/Unpoly.Blazor.Shadcn.csproj", reference, StringComparison.Ordinal);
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
        var keyBlock = new Regex("-----BEGIN [A-Z ]*PRIVATE KEY-----[^-]*-----END");
        foreach (var file in PortalSources())
            Assert.False(keyBlock.IsMatch(File.ReadAllText(file)), $"{Path.GetFileName(file)} must not contain a private key.");

        // The signing key is only ever read from the environment at startup.
        var options = File.ReadAllText(Path.Combine(PortalRoot, "PortalOptions.cs"));
        Assert.Contains("POS_LICENSE_PRIVATE_KEY_PEM", options, StringComparison.Ordinal);
    }

    [Fact]
    public void Portal_host_uses_local_cookie_sessions_and_serves_payment_and_licence_endpoints()
    {
        var program = File.ReadAllText(Path.Combine(PortalRoot, "Program.cs"));
        foreach (var forbidden in new[] { "ConnectionString", "AddDbContext", "Npgsql", "OpenIdConnect" })
            Assert.False(program.Contains(forbidden, StringComparison.Ordinal), $"Program.cs must not configure {forbidden}.");

        Assert.Contains("AddRazorComponents", program, StringComparison.Ordinal);
        Assert.Contains("AddCookie", program, StringComparison.Ordinal);
        Assert.Contains("PersistKeysToFileSystem", program, StringComparison.Ordinal);
        // Antiforgery is a framework requirement for Razor component forms, not a backend dependency.
        Assert.Contains("AddAntiforgery", program, StringComparison.Ordinal);
        Assert.Contains("MapPortalEndpoints", program, StringComparison.Ordinal);
        Assert.Contains("PortalOrderStore", program, StringComparison.Ordinal);
        Assert.Contains("AddUnpoly", program, StringComparison.Ordinal);
        Assert.Contains("UseUnpoly", program, StringComparison.Ordinal);

        var endpoints = File.ReadAllText(Path.Combine(PortalRoot, "PortalEndpoints.cs"));
        Assert.Contains("/api/payments/payos/webhook", endpoints, StringComparison.Ordinal);
        Assert.Contains("/license/{reference}", endpoints, StringComparison.Ordinal);
    }

    [Fact]
    public void Portal_shadcn_and_unpoly_are_wired_without_intercepting_sensitive_forms()
    {
        var app = File.ReadAllText(Path.Combine(PortalRoot, "Components", "App.razor"));
        Assert.Contains("<UpChrome>", app);
        Assert.Contains("<UnpolyHead />", app);
        Assert.Contains("_content/Unpoly.Blazor.Shadcn/ui.js", app);
        var styles = File.ReadAllText(Path.Combine(PortalRoot, "Styles", "app.tailwind.css"));
        Assert.Contains("Pos.App/Styles/app.tailwind.css", styles); // includes shadcn ui.css and ui.js sources
        var layout = File.ReadAllText(Path.Combine(PortalRoot, "Components", "Layout", "PortalLayout.razor"));
        Assert.Contains("up-follow", layout);
        Assert.Contains("<NavigationMenu AriaLabel=\"Điều hướng chính\"", layout);
        Assert.Contains("<NavigationMenu AriaLabel=\"Điều hướng chân trang\"", layout);
        Assert.Contains("<NavigationMenuLink Href=\"/account\" up-follow=\"false\"", layout);

        foreach (var file in Directory.GetFiles(Path.Combine(PortalRoot, "Components"), "*.razor", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            // Real form state must post through static SSR, with antiforgery and a full redirect.
            foreach (Match form in Regex.Matches(text, @"<(?:form|EditForm)\b[^>]*>", RegexOptions.Singleline))
                Assert.Contains("up-submit=\"false\"", form.Value);
            foreach (Match control in Regex.Matches(text, @"<(?:button|select|textarea|label|input)\b[^>]*>", RegexOptions.Singleline))
                Assert.Contains("type=\"hidden\"", control.Value);
            // Native tables have a full Shadcn equivalent, including rows, heads and captions.
            Assert.DoesNotMatch(@"<(?:table|thead|tbody|tfoot|tr|td|th|caption)\b", text);
            // Layout, editorial copy, lists, and static SSR POST forms still need semantic HTML.
            Assert.DoesNotMatch(@"<nav\b", text);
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
        var pages = Path.Combine(PortalRoot, "Components", "Pages");
        var pageNames = Directory.GetFiles(pages, "*.razor").Select(path => Path.GetFileName(path)!).Order().ToArray();
        Assert.Equal(
            [
                "Account.razor", "AdminOrders.razor", "Contact.razor", "Download.razor", "Error.razor",
                "Home.razor", "InstallGuide.razor", "OrderLookup.razor", "Pricing.razor", "VerifyAccount.razor",
            ],
            pageNames);

        var pagesText = string.Join('\n', Directory.GetFiles(pages, "*.razor").Select(File.ReadAllText));
        Assert.Contains("@page \"/account\"", pagesText, StringComparison.Ordinal);
        Assert.DoesNotContain("[Authorize]", pagesText, StringComparison.Ordinal);
        Assert.DoesNotContain("[AllowAnonymous]", pagesText, StringComparison.Ordinal);

        var routes = File.ReadAllText(Path.Combine(PortalRoot, "Components", "Routes.razor"));
        Assert.Contains("<RouteView", routes, StringComparison.Ordinal);
        Assert.DoesNotContain("AuthorizeRouteView", routes, StringComparison.Ordinal);

        // The operator page is deliberately not advertised in the public navigation.
        var layout = File.ReadAllText(Path.Combine(PortalRoot, "Components", "Layout", "PortalLayout.razor"));
        Assert.DoesNotContain("/admin", layout, StringComparison.Ordinal);
        Assert.DoesNotContain("/guides/backup", layout, StringComparison.Ordinal);
        Assert.Contains("/don-hang", layout, StringComparison.Ordinal);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
