using Pos.Uno.Presentation;

namespace Pos.Uno.Tests.Migrated;

public sealed class BackupDestinationDiscoveryTests
{
    [Fact]
    public void MatchKind_recognizes_discovered_cloud_root_and_rejects_similar_prefix()
    {
        var root = Path.Combine(Path.GetTempPath(), "Cloud-UAT");
        var destinations = new[] { new UnoCloudBackupDestination(UnoBackupDestinationKind.OneDrive, "OneDrive", root) };

        Assert.Equal(UnoBackupDestinationKind.OneDrive,
            DataProtectionModel.MatchKind(Path.Combine(root, "OrkoiPos", "Backups"), destinations));
        Assert.Equal(UnoBackupDestinationKind.Other,
            DataProtectionModel.MatchKind(root + "-other", destinations));
    }

    [Theory]
    [InlineData(@"C:\Users\UAT\OneDrive\OrkoiPos\Backups", UnoBackupDestinationKind.OneDrive)]
    [InlineData(@"G:\My Drive\OrkoiPos\Backups", UnoBackupDestinationKind.GoogleDrive)]
    [InlineData(@"D:\POS-Backup", UnoBackupDestinationKind.Other)]
    public void MatchKind_keeps_manually_entered_provider_paths_selected(string path, UnoBackupDestinationKind expected)
    {
        Assert.Equal(expected, DataProtectionModel.MatchKind(path, []));
    }
}
