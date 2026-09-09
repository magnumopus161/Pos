namespace Pos.Core;

public sealed record BackupSchedule(bool Enabled = false, int IntervalHours = 24, string DestinationDirectory = "")
{
    public BackupSchedule Validate()
    {
        if (IntervalHours is < 1 or > 24 * 31) throw new InvalidOperationException("Chu kỳ backup phải từ 1 giờ đến 31 ngày.");
        return this with { DestinationDirectory = DestinationDirectory.Trim() };
    }
}

public sealed record BackupStatus(
    BackupSchedule Schedule,
    DateTimeOffset? LastSuccessfulAt = null,
    string? LastBackupPath = null,
    string? LastError = null,
    DateTimeOffset? LastAttemptAt = null,
    bool RestorePending = false);

public sealed record BackupFileEntry(string Path, long Length, string Sha256);
public sealed record BackupManifest(
    int FormatVersion,
    int SchemaVersion,
    string ApplicationVersion,
    DateTimeOffset CreatedAt,
    IReadOnlyList<BackupFileEntry> Files);
public sealed record BackupValidation(bool IsValid, BackupManifest? Manifest = null, string? Error = null);

public interface IDataProtectionService
{
    Task<BackupStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    Task SetScheduleAsync(BackupSchedule schedule, CancellationToken cancellationToken = default);
    Task<string> CreateBackupAsync(string? destinationDirectory = null, bool automatic = false, CancellationToken cancellationToken = default);
    Task<BackupValidation> ValidateAsync(Stream package, CancellationToken cancellationToken = default);
    Task<string> QueueRestoreAsync(Stream package, string confirmation, CancellationToken cancellationToken = default);
    Task<string> ExportBusinessDataAsync(string? destinationDirectory = null, CancellationToken cancellationToken = default);
    Task RunScheduledBackupIfDueAsync(CancellationToken cancellationToken = default);
}
