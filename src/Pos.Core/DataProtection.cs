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

public enum BackupHealthState { AutomaticBackupOff, NeverSucceeded, Healthy, Stale, Failed }
public sealed record BackupHealth(BackupHealthState State, string Message)
{
    public bool NeedsAttention => State is not BackupHealthState.Healthy;
}

public static class BackupHealthPolicy
{
    public static BackupHealth Evaluate(BackupStatus status, DateTimeOffset now)
    {
        if (!status.Schedule.Enabled)
            return new(BackupHealthState.AutomaticBackupOff, "Backup tự động đang tắt. Hãy chọn thư mục trên ổ khác hoặc thư mục đồng bộ rồi bật lịch backup.");
        if (string.IsNullOrWhiteSpace(status.Schedule.DestinationDirectory))
            return new(BackupHealthState.NeverSucceeded, "Chưa cấu hình thư mục backup.");
        if (!string.IsNullOrWhiteSpace(status.LastError) && status.LastAttemptAt >= status.LastSuccessfulAt)
            return new(BackupHealthState.Failed, $"Lần backup gần nhất thất bại: {status.LastError}");
        if (status.LastSuccessfulAt is not { } last)
            return new(BackupHealthState.NeverSucceeded, "Chưa có backup thành công. Hãy chạy Sao lưu ngay để kiểm tra thư mục đích.");

        var staleAfter = TimeSpan.FromHours(Math.Max(24, status.Schedule.IntervalHours * 2));
        return now - last > staleAfter
            ? new(BackupHealthState.Stale, $"Backup gần nhất đã quá hạn ({last:dd/MM/yyyy HH:mm}).")
            : new(BackupHealthState.Healthy, $"Backup gần nhất còn hiệu lực: {last:dd/MM/yyyy HH:mm}.");
    }
}

public sealed record BackupFileEntry(string Path, long Length, string Sha256);
public sealed record BackupManifest(
    int FormatVersion,
    int SchemaVersion,
    string ApplicationVersion,
    DateTimeOffset CreatedAt,
    IReadOnlyList<BackupFileEntry> Files,
    LocalStoreIdentity? StoreIdentity = null);
public sealed record BackupValidation(bool IsValid, BackupManifest? Manifest = null, string? Error = null);

public interface IDataProtectionService
{
    Task<BackupStatus> GetStatusAsync(CancellationToken cancellationToken = default);
    Task SetScheduleAsync(BackupSchedule schedule, CancellationToken cancellationToken = default);
    Task<string> CreateBackupAsync(string? destinationDirectory = null, bool automatic = false, CancellationToken cancellationToken = default);
    Task<string?> CreateCloseShiftBackupIfConfiguredAsync(CancellationToken cancellationToken = default);
    Task<BackupValidation> ValidateAsync(Stream package, CancellationToken cancellationToken = default);
    Task<string> QueueRestoreAsync(Stream package, string confirmation, CancellationToken cancellationToken = default);
    Task<string> ExportBusinessDataAsync(string? destinationDirectory = null, CancellationToken cancellationToken = default);
    Task RunScheduledBackupIfDueAsync(CancellationToken cancellationToken = default);
}
