using System.Reflection;
using System.Xml.Linq;
using Pos.Commercial.Contracts;

namespace Pos.Commercial.Tests;

public sealed class ArchitectureTests
{
    private static readonly string Root = FindRoot();

    [Fact]
    public void Contracts_are_dependency_free()
    {
        var references = typeof(AccountId).Assembly.GetReferencedAssemblies().Select(x => x.Name).ToArray();
        Assert.DoesNotContain(references, x => x is not null && (x.StartsWith("Microsoft.EntityFrameworkCore") || x.StartsWith("Npgsql") || x.StartsWith("Microsoft.AspNetCore")));
        var project = XDocument.Load(Path.Combine(Root, "src", "Pos.Commercial.Contracts", "Pos.Commercial.Contracts.csproj"));
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.Empty(project.Descendants("ProjectReference"));
    }

    [Fact]
    public void Commercial_project_graph_matches_the_architecture_boundary()
    {
        AssertProjectReferences("src/Pos.Commercial/Pos.Commercial.csproj", "../Pos.Commercial.Contracts/Pos.Commercial.Contracts.csproj");
        AssertProjectReferences("src/Pos.Commercial.Infrastructure/Pos.Commercial.Infrastructure.csproj",
            "../Pos.Commercial/Pos.Commercial.csproj", "../Pos.Commercial.Contracts/Pos.Commercial.Contracts.csproj");
        var moduleRoot = Path.Combine(Root, "src", "Pos.Commercial", "Modules");
        Assert.Equal(["IdentityAccess", "Platform"], Directory.GetDirectories(moduleRoot).Select(path => Path.GetFileName(path)!).Order().ToArray());
    }

    [Fact]
    public void Commercial_projects_have_no_desktop_or_cloud_dependency()
    {
        // Repurposed license portal (Pos.Commercial.Web) is allowed to reuse the canonical Pos.Core license catalogue,
        // but the commercial platform services must stay independent of desktop database/cloud projects.
        var files = Directory.GetFiles(Path.Combine(Root, "src"), "Pos.Commercial*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.EndsWith("Pos.Commercial.Web.csproj", StringComparison.Ordinal))
            .ToArray();
        var text = string.Join('\n', files.Select(File.ReadAllText));
        Assert.DoesNotContain("Pos.Core", text);
        Assert.DoesNotContain("Pos.Data", text);
        Assert.DoesNotContain("Pos.Cloud", text);
        Assert.DoesNotContain("..\\..\\..\\Unpoly.Blazor.Shadcn", text);
    }

    [Fact]
    public void License_portal_web_project_only_reuses_the_license_catalogue_from_Pos_Core()
    {
        var project = XDocument.Load(Path.Combine(Root, "src", "Pos.Commercial.Web", "Pos.Commercial.Web.csproj"));
        var references = project.Descendants("ProjectReference")
            .Select(x => ((string?)x.Attribute("Include"))!.Replace('\\', '/'))
            .ToArray();

        Assert.Contains(references, reference => reference.EndsWith("Pos.Core/Pos.Core.csproj", StringComparison.Ordinal));
        Assert.DoesNotContain(references, reference => reference.Contains("Pos.Data", StringComparison.Ordinal));
        Assert.DoesNotContain(references, reference => reference.Contains("Pos.Cloud", StringComparison.Ordinal));
    }

    private static void AssertProjectReferences(string relativePath, params string[] expected)
    {
        var document = XDocument.Load(Path.Combine(Root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var actual = document.Descendants("ProjectReference").Select(x => ((string?)x.Attribute("Include"))!.Replace('\\', '/')).Order().ToArray();
        Assert.Equal(expected.Select(x => x.Replace('\\', '/')).Order().ToArray(), actual);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
