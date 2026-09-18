using Pos.App;

namespace Pos.App.Tests;

public sealed class BackupDestinationDiscoveryTests
{
    [Fact]
    public void MatchKind_recognizes_discovered_cloud_root_and_rejects_similar_prefix()
    {
        var root = Path.Combine(Path.GetTempPath(), "Cloud-UAT");
        var destinations = new[] { new CloudBackupDestination(BackupDestinationKind.OneDrive, "OneDrive", root) };

        Assert.Equal(BackupDestinationKind.OneDrive,
            BackupDestinationDiscovery.MatchKind(Path.Combine(root, "BeansAndBills", "Backups"), destinations));
        Assert.Equal(BackupDestinationKind.Other,
            BackupDestinationDiscovery.MatchKind(root + "-other", destinations));
    }

    [Theory]
    [InlineData(@"C:\Users\UAT\OneDrive\BeansAndBills\Backups", BackupDestinationKind.OneDrive)]
    [InlineData(@"G:\My Drive\BeansAndBills\Backups", BackupDestinationKind.GoogleDrive)]
    [InlineData(@"D:\POS-Backup", BackupDestinationKind.Other)]
    public void MatchKind_keeps_manually_entered_provider_paths_selected(string path, BackupDestinationKind expected)
    {
        Assert.Equal(expected, BackupDestinationDiscovery.MatchKind(path, []));
    }
}
