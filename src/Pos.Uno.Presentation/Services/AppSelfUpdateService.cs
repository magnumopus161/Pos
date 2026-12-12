using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Uno.Services;

internal sealed class AppUpdatePaymentGuard(IPosAppEnvironment environment) : IAppUpdatePaymentGuard
{
    public async Task<bool> HasUnresolvedPaymentsAsync(CancellationToken cancellationToken = default)
    {
        var dbPath = Path.Combine(environment.AppDataDirectory, "pos.db3");
        if (!File.Exists(dbPath))
        {
            return false;
        }

        return await Task.Run(() =>
        {
            try
            {
                using var db = new SQLiteConnection(dbPath, SQLiteOpenFlags.ReadOnly);
                var exists = db.ExecuteScalar<int>(
                    "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='payment_sessions'") > 0;
                return exists && db.ExecuteScalar<int>(
                    "SELECT COUNT(*) FROM payment_sessions WHERE Status <> ?",
                    (int)PaymentSessionStatus.Paid) > 0;
            }
            catch
            {
                return false;
            }
        }, cancellationToken).ConfigureAwait(false);
    }
}

public sealed class DefaultAppUpdatePackageLauncher : IAppUpdatePackageLauncher
{
    private readonly IPosAppEnvironment _environment;
    private readonly Action<int> _exitApp;
    private readonly Func<ProcessStartInfo, bool> _startProcess;

    public DefaultAppUpdatePackageLauncher(IPosAppEnvironment environment)
        : this(environment, Environment.Exit, static startInfo => Process.Start(startInfo) is not null)
    {
    }

    internal DefaultAppUpdatePackageLauncher(
        IPosAppEnvironment environment,
        Action<int> exitApp,
        Func<ProcessStartInfo, bool> startProcess)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _exitApp = exitApp ?? throw new ArgumentNullException(nameof(exitApp));
        _startProcess = startProcess ?? throw new ArgumentNullException(nameof(startProcess));
    }

    public Task<string> LaunchInstallAsync(AppUpdateDownloadResult package, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (!File.Exists(package.FilePath))
        {
            throw new FileNotFoundException("Không tìm thấy gói cập nhật đã tải.", package.FilePath);
        }

        if (!OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Nền tảng hiện tại cần launcher cài đặt riêng.");
        }

        var ext = Path.GetExtension(package.FilePath).ToLowerInvariant();
        if (ext == ".exe")
        {
            var start = new ProcessStartInfo(package.FilePath)
            {
                Arguments = "--silent",
                UseShellExecute = true
            };
            if (!_startProcess(start))
            {
                throw new InvalidOperationException("Không thể khởi chạy trình cài đặt Windows.");
            }
            _exitApp(0);
            return Task.FromResult("Đang mở trình cài đặt bản mới...");
        }

        if (ext == ".zip")
        {
            var updatesRoot = Path.Combine(_environment.AppDataDirectory, "updates");
            var stagingDir = Path.Combine(updatesRoot, $"staged-{package.Release.Version}-{package.Release.Build}");
            if (Directory.Exists(stagingDir))
            {
                Directory.Delete(stagingDir, recursive: true);
            }
            Directory.CreateDirectory(stagingDir);
            ZipFile.ExtractToDirectory(package.FilePath, stagingDir, overwriteFiles: true);

            var installDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var exePath = Path.Combine(installDir, "Pos.Uno.exe");
            var scriptPath = Path.Combine(updatesRoot, "apply-windows-update.ps1");
            var pid = Environment.ProcessId;

            var script = $$"""
                $ErrorActionPreference = 'Stop'
                $targetPid = {{pid}}
                for ($i = 0; $i -lt 60; $i++) {
                    if (-not (Get-Process -Id $targetPid -ErrorAction SilentlyContinue)) { break }
                    Start-Sleep -Milliseconds 500
                }
                $src = '{{EscapePs(stagingDir)}}'
                $dst = '{{EscapePs(installDir)}}'
                Get-ChildItem -LiteralPath $src -Force | ForEach-Object {
                    $destItem = Join-Path $dst $_.Name
                    if ($_.PSIsContainer) {
                        Copy-Item -LiteralPath $_.FullName -Destination $destItem -Recurse -Force
                    } elseif ($_.Name -ne 'pos-update-feed.json' -or -not (Test-Path -LiteralPath $destItem)) {
                        Copy-Item -LiteralPath $_.FullName -Destination $destItem -Force
                    }
                }
                $exe = '{{EscapePs(exePath)}}'
                if (Test-Path -LiteralPath $exe) {
                    Start-Process -FilePath $exe -WorkingDirectory $dst
                }
                Remove-Item -LiteralPath $src -Recurse -Force -ErrorAction SilentlyContinue
                """;
            File.WriteAllText(scriptPath, script);

            var psStart = new ProcessStartInfo("powershell.exe")
            {
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{scriptPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            };
            if (!_startProcess(psStart))
            {
                throw new InvalidOperationException("Không thể chạy tiến trình cập nhật.");
            }
            _exitApp(0);
            return Task.FromResult("Đang cập nhật và khởi động lại ứng dụng...");
        }

        // Fallback for .msix/.msixbundle: let Windows App Installer handle it interactively.
        var shellStart = new ProcessStartInfo(package.FilePath)
        {
            UseShellExecute = true
        };
        if (!_startProcess(shellStart))
        {
            throw new InvalidOperationException("Không thể mở gói cài đặt.");
        }
        return Task.FromResult("Đã mở gói cài đặt Windows.");
    }

    private static string EscapePs(string value) => value.Replace("'", "''", StringComparison.Ordinal);
}

public sealed class AppSelfUpdateService : IAppSelfUpdateService
{
    private const string FeedStorageKey = "pos.update.feed.uri";
    private const long MaxFeedBytes = 256 * 1024;
    private const long MaxPackageBytes = 512L * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IPosAppEnvironment _environment;
    private readonly IPosSecureStorage _secureStorage;
    private readonly HttpClient _http;
    private readonly IAppUpdatePaymentGuard _paymentGuard;
    private readonly IAppUpdatePackageLauncher _launcher;
    private readonly SemaphoreSlim _downloadGate = new(1, 1);

    public AppSelfUpdateService(
        IPosAppEnvironment environment,
        IPosSecureStorage secureStorage,
        HttpClient http,
        IAppUpdatePaymentGuard paymentGuard,
        IAppUpdatePackageLauncher launcher)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _secureStorage = secureStorage ?? throw new ArgumentNullException(nameof(secureStorage));
        _http = http ?? throw new ArgumentNullException(nameof(http));
        _paymentGuard = paymentGuard ?? throw new ArgumentNullException(nameof(paymentGuard));
        _launcher = launcher ?? throw new ArgumentNullException(nameof(launcher));
    }

    public string CurrentPlatform => OperatingSystem.IsAndroid() ? "android" : "windows";

    public string CurrentRole
    {
        get
        {
#if POS_LAN_SERVER
            return "lan-server";
#elif POS_LAN_CLIENT
            return "lan-client";
#else
            if (_environment is PosAppEnvironment appEnv)
            {
                return appEnv.Role switch
                {
                    PosAppRole.LanServer => "lan-server",
                    PosAppRole.LanClient => "lan-client",
                    _ => "local"
                };
            }
            return ResolveEntryRole() switch
            {
                "LanServer" => "lan-server",
                "LanClient" => "lan-client",
                _ => "local"
            };
#endif
        }
    }

    public string CurrentVersion => _environment.VersionString;
    public int CurrentBuild => _environment.BuildNumber;

    public async Task<string> GetFeedUrlAsync(CancellationToken cancellationToken = default)
    {
        var saved = await _secureStorage.GetAsync(FeedStorageKey).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(saved))
        {
            return saved.Trim();
        }

        var env = Environment.GetEnvironmentVariable("POS_UPDATE_FEED_URI");
        if (!string.IsNullOrWhiteSpace(env))
        {
            return env.Trim();
        }

        var localHint = TryReadFeedHintFile();
        if (!string.IsNullOrWhiteSpace(localHint))
        {
            return localHint;
        }

        var assemblyFeed = Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attr => attr.Key == "PosUpdateFeedUrl")?.Value;
        return string.IsNullOrWhiteSpace(assemblyFeed) ? string.Empty : assemblyFeed.Trim();
    }

    public async Task SetFeedUrlAsync(string feedUrl, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeFeedUrl(feedUrl);
        if (string.IsNullOrEmpty(normalized))
        {
            _secureStorage.Remove(FeedStorageKey);
            return;
        }

        await _secureStorage.SetAsync(FeedStorageKey, normalized).ConfigureAwait(false);
    }

    public async Task<AppUpdateCheckResult> CheckForUpdateAsync(CancellationToken cancellationToken = default)
    {
        var feedUrl = await GetFeedUrlAsync(cancellationToken).ConfigureAwait(false);
        var unresolved = await _paymentGuard.HasUnresolvedPaymentsAsync(cancellationToken).ConfigureAwait(false);
        var now = DateTimeOffset.UtcNow;

        if (string.IsNullOrWhiteSpace(feedUrl))
        {
            return new AppUpdateCheckResult(
                false, CurrentPlatform, CurrentRole, CurrentVersion, CurrentBuild,
                string.Empty, null, unresolved, false,
                "Chưa cấu hình địa chỉ máy chủ cập nhật (ví dụ https://ten-mien-cua-ban/releases/latest.json).",
                now);
        }

        var feedUri = ValidateAllowedUri(feedUrl);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));

        using var response = await _http.GetAsync(feedUri, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        ValidateAllowedUri((response.RequestMessage?.RequestUri ?? feedUri).ToString());

        if (response.Content.Headers.ContentLength is > MaxFeedBytes)
        {
            throw new InvalidDataException("Danh sách phiên bản vượt quá 256 KB.");
        }

        var payload = await ReadBoundedAsync(response.Content, MaxFeedBytes, timeout.Token).ConfigureAwait(false);
        var feed = JsonSerializer.Deserialize<PortalLatestFeedResponse>(payload, JsonOptions)
            ?? throw new InvalidDataException("Không đọc được danh sách cập nhật từ máy chủ.");

        var match = feed.Releases.FirstOrDefault(item =>
            string.Equals(item.Platform, CurrentPlatform, StringComparison.OrdinalIgnoreCase)
            && string.Equals(item.Role, CurrentRole, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            return new AppUpdateCheckResult(
                false, CurrentPlatform, CurrentRole, CurrentVersion, CurrentBuild,
                feedUrl, null, unresolved, false,
                $"Chưa có bản phát hành nào trên máy chủ cho {CurrentPlatform} ({CurrentRole}).",
                now);
        }

        var hasUpdate = IsNewerRelease(match.Version, match.Build, CurrentVersion, CurrentBuild);
        var canInstall = hasUpdate && !unresolved;
        var message = !hasUpdate
            ? $"Đang ở phiên bản mới nhất ({CurrentVersion} · build {CurrentBuild})."
            : unresolved
                ? $"Có bản mới {match.Version} (build {match.Build}), nhưng cần đối soát xong phiên thanh toán đang chờ trước khi cập nhật."
                : $"Đã có bản mới: {match.Version} (build {match.Build}).";

        return new AppUpdateCheckResult(
            hasUpdate, CurrentPlatform, CurrentRole, CurrentVersion, CurrentBuild,
            feedUrl, match, unresolved, canInstall, message, now);
    }

    public async Task<AppUpdateDownloadResult> DownloadUpdateAsync(
        PortalReleaseItem release,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(release);
        await _downloadGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var packageUrl = !string.IsNullOrWhiteSpace(release.UpdateUrl) ? release.UpdateUrl : release.DownloadUrl;
            var expectedSha = !string.IsNullOrWhiteSpace(release.UpdateSha256) ? release.UpdateSha256 : release.DownloadSha256;
            var fileName = !string.IsNullOrWhiteSpace(release.UpdateFileName) ? release.UpdateFileName : release.DownloadFileName;

            if (string.IsNullOrWhiteSpace(packageUrl) || string.IsNullOrWhiteSpace(expectedSha) || expectedSha.Length != 64)
            {
                throw new InvalidDataException("Thông tin gói cập nhật không hợp lệ.");
            }

            var safeFileName = Path.GetFileName(fileName);
            if (string.IsNullOrWhiteSpace(safeFileName))
            {
                safeFileName = CurrentPlatform == "android"
                    ? $"orkoi-update-{release.Version}.{release.Build}.apk"
                    : $"orkoi-update-{release.Version}.{release.Build}.zip";
            }

            var requestUri = ValidateAllowedUri(packageUrl);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(10));

            using var response = await _http.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            ValidateAllowedUri((response.RequestMessage?.RequestUri ?? requestUri).ToString());

            var totalBytes = response.Content.Headers.ContentLength;
            if (totalBytes is > MaxPackageBytes)
            {
                throw new InvalidDataException("Gói cập nhật vượt quá 512 MB.");
            }

            var updatesDir = Path.Combine(_environment.AppDataDirectory, "updates", "pending");
            Directory.CreateDirectory(updatesDir);
            var targetPath = Path.Combine(updatesDir, safeFileName);
            var partialPath = targetPath + ".partial";

            try
            {
                await using var input = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
                await using (var output = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                {
                    var buffer = new byte[81920];
                    long received = 0;
                    int read;
                    while ((read = await input.ReadAsync(buffer, timeout.Token).ConfigureAwait(false)) > 0)
                    {
                        received += read;
                        if (received > MaxPackageBytes)
                        {
                            throw new InvalidDataException("Gói cập nhật vượt quá 512 MB.");
                        }
                        hash.AppendData(buffer, 0, read);
                        await output.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false);
                        if (totalBytes is > 0)
                        {
                            progress?.Report(Math.Clamp((double)received / totalBytes.Value, 0d, 1d));
                        }
                    }

                    await output.FlushAsync(timeout.Token).ConfigureAwait(false);
                    var actualSha = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
                    if (!CryptographicOperations.FixedTimeEquals(
                        Convert.FromHexString(actualSha),
                        Convert.FromHexString(expectedSha)))
                    {
                        throw new InvalidDataException("Mã kiểm tra SHA-256 của gói cập nhật không khớp.");
                    }

                    progress?.Report(1d);
                    output.Close();
                    File.Move(partialPath, targetPath, overwrite: true);
                    return new AppUpdateDownloadResult(targetPath, actualSha, received, release);
                }
            }
            finally
            {
                if (File.Exists(partialPath))
                {
                    File.Delete(partialPath);
                }
            }
        }
        finally
        {
            _downloadGate.Release();
        }
    }

    public async Task<string> LaunchInstallAsync(AppUpdateDownloadResult package, CancellationToken cancellationToken = default)
    {
        if (await _paymentGuard.HasUnresolvedPaymentsAsync(cancellationToken).ConfigureAwait(false))
        {
            throw new InvalidOperationException("Phải đối soát phiên thanh toán đang chờ trước khi cài đặt bản cập nhật.");
        }

        return await _launcher.LaunchInstallAsync(package, cancellationToken).ConfigureAwait(false);
    }

    internal static bool IsNewerRelease(string remoteVersion, int remoteBuild, string currentVersion, int currentBuild)
    {
        if (Version.TryParse(remoteVersion, out var rVer) && Version.TryParse(currentVersion, out var cVer))
        {
            if (rVer > cVer) return true;
            if (rVer < cVer) return false;
        }
        return remoteBuild > currentBuild;
    }

    internal static string NormalizeFeedUrl(string? input)
    {
        var trimmed = (input ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return string.Empty;
        }

        var uri = ValidateAllowedUri(trimmed);
        if (string.IsNullOrWhiteSpace(uri.AbsolutePath) || uri.AbsolutePath == "/")
        {
            var builder = new UriBuilder(uri) { Path = "/releases/latest.json" };
            return builder.Uri.ToString();
        }
        return uri.ToString();
    }

    private static Uri ValidateAllowedUri(string rawUrl)
    {
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException("Địa chỉ cập nhật không hợp lệ.");
        }

        var isLocalLoopback = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
        if (uri.Scheme != Uri.UriSchemeHttps && !isLocalLoopback)
        {
            throw new InvalidOperationException("Địa chỉ cập nhật phải dùng HTTPS.");
        }

        return uri;
    }

    private static string? TryReadFeedHintFile()
    {
        try
        {
            var hintPath = Path.Combine(AppContext.BaseDirectory, "pos-update-feed.json");
            if (!File.Exists(hintPath)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(hintPath));
            if (doc.RootElement.TryGetProperty("updateFeedUri", out var prop))
            {
                return prop.GetString()?.Trim();
            }
            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string? ResolveEntryRole() =>
        Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attr => attr.Key == "PosAppDeploymentRole")?.Value;

    private static async Task<byte[]> ReadBoundedAsync(HttpContent content, long maxBytes, CancellationToken ct)
    {
        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            if (memory.Length + read > maxBytes)
            {
                throw new InvalidDataException("Dữ liệu phản hồi vượt quá giới hạn cho phép.");
            }
            await memory.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
        }
        return memory.ToArray();
    }
}
