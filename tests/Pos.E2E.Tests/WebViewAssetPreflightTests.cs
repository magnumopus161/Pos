using NUnit.Framework;

namespace Pos.E2E.Tests;

[TestFixture, Category("Harness")]
public sealed class WebViewAssetPreflightTests
{
    private string _directory = null!;
    private string Executable => Path.Combine(_directory, "Pos.App.exe");
    private string Assets => Path.Combine(_directory, "wwwroot", "_content", "BlazorHybrid.TitleBarKit");

    [SetUp]
    public void Setup()
    {
        _directory = Path.Combine(Path.GetTempPath(), "pos-asset-preflight-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Assets);
        File.WriteAllText(Executable, "test-only placeholder");
    }

    [TearDown]
    public void Cleanup() => Directory.Delete(_directory, recursive: true);

    [Test]
    public void Published_uncompressed_namespaced_assets_are_accepted()
    {
        File.WriteAllText(Path.Combine(Assets, "titlebar.js"), "// fixture");
        File.WriteAllText(Path.Combine(Assets, "titlebar.css"), "/* fixture */");
        Assert.DoesNotThrow(() => WebViewApp.ValidateTitleBarAssets(Executable));
    }

    [TestCase("titlebar.js")]
    [TestCase("titlebar.css")]
    public void Missing_asset_fails_before_process_launch_with_actionable_publish_instruction(string missing)
    {
        var present = missing == "titlebar.js" ? "titlebar.css" : "titlebar.js";
        File.WriteAllText(Path.Combine(Assets, present), "fixture");
        File.WriteAllText(Path.Combine(Assets, missing + ".gz"), "compressed placeholder");
        File.WriteAllText(Path.Combine(_directory, "wwwroot", missing), "root placeholder");
        var error = Assert.Throws<FileNotFoundException>(() => WebViewApp.ValidateTitleBarAssets(Executable));
        Assert.That(error!.FileName, Is.EqualTo(Path.Combine(Assets, missing)));
        Assert.That(error.Message, Does.Contain("POS_E2E_APP_PATH").And.Contain("Publish"));
    }
}
