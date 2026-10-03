namespace Pos.App.Tests;

public sealed class NativeTitleBarAssetTests
{
    [Fact]
    public void Titlebar_module_import_uses_Razor_library_namespace_instead_of_development_root_copy()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, ".git"))) directory = directory.Parent;
        var root = directory?.FullName ?? throw new InvalidOperationException("Repository root missing");
        var library = Path.Combine(root, "vendor", "BlazorHybrid.TitleBarKit", "src", "BlazorHybrid.TitleBarKit");
        var component = File.ReadAllText(Path.Combine(library, "HybridTitleBar.razor"));
        var project = File.ReadAllText(Path.Combine(library, "BlazorHybrid.TitleBarKit.csproj"));
        Assert.Contains("\"./_content/BlazorHybrid.TitleBarKit/titlebar.js\"", component);
        Assert.DoesNotContain("\"./titlebar.js\"", component);
        Assert.Contains("<Project Sdk=\"Microsoft.NET.Sdk.Razor\">", project);
        Assert.Contains("<AssemblyName>BlazorHybrid.TitleBarKit</AssemblyName>", project);
        Assert.True(File.Exists(Path.Combine(library, "wwwroot", "titlebar.js")));
        var host = File.ReadAllText(Path.Combine(root, "src", "Pos.App", "wwwroot", "index.html"));
        Assert.Contains("href=\"_content/BlazorHybrid.TitleBarKit/titlebar.css\"", host);
        Assert.DoesNotContain("href=\"titlebar.css\"", host);
        Assert.True(File.Exists(Path.Combine(library, "wwwroot", "titlebar.css")));
        Assert.DoesNotContain("catch (JSException)", component[..component.IndexOf("public async ValueTask DisposeAsync()", StringComparison.Ordinal)]);
    }
}
