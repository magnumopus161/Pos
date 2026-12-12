using System.Xml.Linq;

namespace Pos.Core.Tests;

public sealed class AndroidBackupPolicyTests
{
    [Fact]
    public void Android_package_must_not_auto_restore_device_bound_distribution_state_or_sqlite()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "src", "Pos.Uno", "Platforms", "Android", "AndroidManifest.xml")))
            root = root.Parent;
        Assert.NotNull(root);
        var manifest = XDocument.Load(Path.Combine(root!.FullName, "src", "Pos.Uno", "Platforms", "Android", "AndroidManifest.xml"));
        XNamespace android = "http://schemas.android.com/apk/res/android";
        Assert.Equal("false", (string?)manifest.Root?.Element("application")?.Attribute(android + "allowBackup"));
    }
}
