namespace Pos.App;

public enum BackupDestinationKind
{
    OneDrive,
    GoogleDrive,
    Other,
}

public sealed record CloudBackupDestination(BackupDestinationKind Kind, string ProviderName, string RootDirectory)
{
    public string SuggestedBackupDirectory => Path.Combine(RootDirectory, "BeansAndBills", "Backups");
}

public static class BackupDestinationDiscovery
{
    public static IReadOnlyList<CloudBackupDestination> Discover()
    {
        var destinations = new List<CloudBackupDestination>();
        AddOneDrive(destinations);
        AddGoogleDrive(destinations);
        return destinations;
    }

    public static BackupDestinationKind MatchKind(string? destination, IReadOnlyList<CloudBackupDestination> discovered)
    {
        if (string.IsNullOrWhiteSpace(destination)) return BackupDestinationKind.Other;
        foreach (var candidate in discovered)
            if (IsInside(destination, candidate.RootDirectory)) return candidate.Kind;

        try
        {
            var segments = Path.GetFullPath(destination).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (segments.Any(segment => segment.Contains("OneDrive", StringComparison.OrdinalIgnoreCase))) return BackupDestinationKind.OneDrive;
            if (segments.Any(segment => segment.Equals("Google Drive", StringComparison.OrdinalIgnoreCase) || segment.Equals("My Drive", StringComparison.OrdinalIgnoreCase))) return BackupDestinationKind.GoogleDrive;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
        return BackupDestinationKind.Other;
    }

    private static void AddOneDrive(List<CloudBackupDestination> destinations)
    {
        foreach (var variable in new[] { "OneDriveCommercial", "OneDriveConsumer", "OneDrive" })
        {
            var root = Environment.GetEnvironmentVariable(variable);
            if (TryAdd(destinations, BackupDestinationKind.OneDrive, "OneDrive", root)) return;
        }
    }

    private static void AddGoogleDrive(List<CloudBackupDestination> destinations)
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var candidate in new[] { Path.Combine(userProfile, "Google Drive"), Path.Combine(userProfile, "My Drive") })
            if (TryAdd(destinations, BackupDestinationKind.GoogleDrive, "Google Drive", candidate)) return;

        try
        {
            foreach (var drive in DriveInfo.GetDrives().Where(item => item.IsReady))
            {
                foreach (var folder in new[] { "My Drive", "Google Drive" })
                    if (TryAdd(destinations, BackupDestinationKind.GoogleDrive, "Google Drive", Path.Combine(drive.RootDirectory.FullName, folder))) return;
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static bool TryAdd(List<CloudBackupDestination> destinations, BackupDestinationKind kind, string name, string? root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return false;
        destinations.Add(new(kind, name, Path.GetFullPath(root)));
        return true;
    }

    private static bool IsInside(string destination, string root)
    {
        try
        {
            var relative = Path.GetRelativePath(Path.GetFullPath(root), Path.GetFullPath(destination));
            return relative != ".." && !relative.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}
