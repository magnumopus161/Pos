namespace Pos.Core;

public sealed record PortalReleaseItem(
    string Platform,
    string Role,
    string RoleLabel,
    string Version,
    int Build,
    string ReleaseNotes,
    DateTimeOffset PublishedAtUtc,
    string DownloadUrl,
    string DownloadFileName,
    long DownloadSizeBytes,
    string DownloadSha256,
    string UpdateUrl,
    string UpdateFileName,
    long UpdateSizeBytes,
    string UpdateSha256);

public sealed record PortalLatestFeedResponse(
    DateTimeOffset GeneratedAtUtc,
    IReadOnlyList<PortalReleaseItem> Releases);

public sealed record AppUpdateCheckResult(
    bool HasUpdate,
    string CurrentPlatform,
    string CurrentRole,
    string CurrentVersion,
    int CurrentBuild,
    string FeedUrl,
    PortalReleaseItem? LatestRelease,
    bool HasUnresolvedPayments,
    bool CanInstallNow,
    string Message,
    DateTimeOffset CheckedAt);

public sealed record AppUpdateDownloadResult(
    string FilePath,
    string Sha256,
    long SizeBytes,
    PortalReleaseItem Release);

public interface IAppUpdatePaymentGuard
{
    Task<bool> HasUnresolvedPaymentsAsync(CancellationToken cancellationToken = default);
}

public interface IAppUpdatePackageLauncher
{
    Task<string> LaunchInstallAsync(AppUpdateDownloadResult package, CancellationToken cancellationToken = default);
}

public interface IAppSelfUpdateService
{
    string CurrentPlatform { get; }
    string CurrentRole { get; }
    string CurrentVersion { get; }
    int CurrentBuild { get; }
    Task<string> GetFeedUrlAsync(CancellationToken cancellationToken = default);
    Task SetFeedUrlAsync(string feedUrl, CancellationToken cancellationToken = default);
    Task<AppUpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default);
    Task<AppUpdateDownloadResult> DownloadUpdateAsync(
        PortalReleaseItem release,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default);
    Task<string> LaunchInstallAsync(AppUpdateDownloadResult package, CancellationToken cancellationToken = default);
}
