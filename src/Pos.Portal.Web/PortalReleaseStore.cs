using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Pos.Portal.Web;

public sealed record PortalReleaseEntry(
    string Platform,
    string Role,
    string Version,
    int Build,
    string ReleaseNotes,
    DateTimeOffset PublishedAtUtc,
    string? InstallerFileName = null,
    long InstallerSizeBytes = 0,
    string? InstallerSha256 = null,
    string? UpdateFileName = null,
    long UpdateSizeBytes = 0,
    string? UpdateSha256 = null);

public sealed record PortalResolvedArtifact(
    PortalReleaseEntry Entry,
    string Kind,
    string FileName,
    string FilePath,
    long SizeBytes,
    string Sha256,
    string ContentType);

/// <summary>
/// Manages installer and fast-update packages hosted directly by the portal under
/// <c>POS_PORTAL_RELEASES_DIR</c> (default <c>&lt;DataDirectory&gt;/releases</c>) so Coolify
/// container redeploys preserve uploaded Windows and Android builds on the mounted volume.
/// </summary>
public sealed partial class PortalReleaseStore
{
    public const long MaxPackageBytes = 512L * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private static readonly HashSet<string> AllowedPlatforms = new(StringComparer.OrdinalIgnoreCase)
    {
        "windows",
        "android"
    };

    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe",
        ".zip",
        ".apk",
        ".msix",
        ".msixbundle"
    };

    private readonly string _rootDir;
    private readonly string _filesDir;
    private readonly string _indexPath;
    private readonly SemaphoreSlim _gate = new(1, 1);

    [GeneratedRegex(@"^\d+\.\d+\.\d+$", RegexOptions.CultureInvariant)]
    private static partial Regex SemVerRegex();

    public PortalReleaseStore(PortalOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _rootDir = Path.GetFullPath(options.ResolveReleasesDirectory());
        _filesDir = Path.Combine(_rootDir, "files");
        _indexPath = Path.Combine(_rootDir, "releases.json");
        Directory.CreateDirectory(_rootDir);
        Directory.CreateDirectory(_filesDir);
    }

    public static string NormalizePlatform(string? platform)
    {
        var value = (platform ?? string.Empty).Trim().ToLowerInvariant();
        if (!AllowedPlatforms.Contains(value))
        {
            throw new InvalidOperationException("Nền tảng không hợp lệ (chỉ hỗ trợ windows hoặc android).");
        }
        return value;
    }

    public static string NormalizeRole(string? role) => (role ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "local" => "local",
        "lanserver" or "lan-server" => "lan-server",
        "lanclient" or "lan-client" => "lan-client",
        _ => throw new InvalidOperationException("Vai trò không hợp lệ (chỉ hỗ trợ local, lan-server hoặc lan-client).")
    };

    public static string RoleDisplayName(string role) => NormalizeRole(role) switch
    {
        "local" => "Máy đơn (Local)",
        "lan-server" => "Máy chủ quán (LAN Server)",
        "lan-client" => "Máy phụ (LAN Client)",
        _ => role
    };

    public static string RoleDescription(string platform, string role) => (NormalizePlatform(platform), NormalizeRole(role)) switch
    {
        ("windows", "local") => "Dùng cho quán có 1 máy tính tiền Windows duy nhất. Cài đặt 1 chạm, dữ liệu lưu tại máy.",
        ("windows", "lan-server") => "Máy thu ngân chính trên Windows, đồng thời làm máy chủ LAN cho các máy order phụ kết nối.",
        ("windows", "lan-client") => "Máy thu ngân phụ trên Windows kết nối vào Máy chủ LAN của quán.",
        ("android", "lan-client") => "Điện thoại / tablet Android dùng để order hoặc thu ngân phụ kết nối tới Máy chủ LAN.",
        ("android", "lan-server") => "Máy Android làm máy chủ nội bộ cho các thiết bị khác kết nối.",
        ("android", "local") => "Máy Android chạy độc lập tại quầy, dữ liệu lưu trực tiếp trên thiết bị.",
        _ => string.Empty
    };

    public async Task<IReadOnlyList<PortalReleaseEntry>> ListAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return (await ReadIndexUnsafeAsync(cancellationToken))
                .OrderBy(item => item.Platform, StringComparer.Ordinal)
                .ThenBy(item => RoleSortOrder(item.Role))
                .ToArray();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PortalReleaseEntry> SaveUploadAsync(
        string platformInput,
        string roleInput,
        string versionInput,
        int build,
        string? releaseNotes,
        string originalFileName,
        Stream contentStream,
        string? explicitKind = null,
        CancellationToken cancellationToken = default)
    {
        var platform = NormalizePlatform(platformInput);
        var role = NormalizeRole(roleInput);
        var version = (versionInput ?? string.Empty).Trim();
        if (!SemVerRegex().IsMatch(version))
        {
            throw new InvalidOperationException("Phiên bản phải có định dạng X.Y.Z (ví dụ 1.0.0).");
        }
        if (build is < 1 or > 999_999)
        {
            throw new InvalidOperationException("Số build phải từ 1 đến 999999.");
        }

        var ext = Path.GetExtension(Path.GetFileName(originalFileName ?? string.Empty)).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
        {
            throw new InvalidOperationException("Định dạng file không được hỗ trợ (chỉ nhận .exe, .zip, .apk, .msix, .msixbundle).");
        }
        ValidatePlatformExtension(platform, ext);

        var kind = DetermineArtifactKind(platform, ext, explicitKind);
        var storedFileName = $"orkoi-pos-{platform}-{role}-{version}.{build}{(kind == "installer" && ext == ".exe" ? "-setup" : string.Empty)}{ext}";
        var subDir = Path.Combine(_filesDir, platform, role);
        Directory.CreateDirectory(subDir);
        var targetPath = Path.Combine(subDir, storedFileName);
        var partialPath = Path.Combine(subDir, storedFileName + "." + Guid.NewGuid().ToString("N") + ".partial");

        long size = 0;
        string sha256;
        try
        {
            await using (var output = new FileStream(partialPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await contentStream.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    size += read;
                    if (size > MaxPackageBytes)
                    {
                        throw new InvalidOperationException("File cài đặt vượt quá giới hạn 512 MB.");
                    }
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                }
                await output.FlushAsync(cancellationToken);
                sha256 = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
            }

            if (size == 0)
            {
                throw new InvalidOperationException("File tải lên đang trống.");
            }

            File.Move(partialPath, targetPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(partialPath))
            {
                File.Delete(partialPath);
            }
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var entries = (await ReadIndexUnsafeAsync(cancellationToken)).ToList();
            var existingIndex = entries.FindIndex(item =>
                item.Platform == platform && item.Role == role);

            var existing = existingIndex >= 0 ? entries[existingIndex] : null;
            var sameVersionAndBuild = existing is not null
                && string.Equals(existing.Version, version, StringComparison.Ordinal)
                && existing.Build == build;

            var notes = string.IsNullOrWhiteSpace(releaseNotes)
                ? (sameVersionAndBuild ? existing!.ReleaseNotes : string.Empty)
                : releaseNotes.Trim();
            if (notes.Length > 1000)
            {
                notes = notes[..1000];
            }

            var updated = new PortalReleaseEntry(
                platform,
                role,
                version,
                build,
                notes,
                DateTimeOffset.UtcNow,
                InstallerFileName: platform == "android" || kind == "installer"
                    ? storedFileName
                    : (sameVersionAndBuild ? existing?.InstallerFileName : null),
                InstallerSizeBytes: platform == "android" || kind == "installer"
                    ? size
                    : (sameVersionAndBuild ? existing?.InstallerSizeBytes ?? 0 : 0),
                InstallerSha256: platform == "android" || kind == "installer"
                    ? sha256
                    : (sameVersionAndBuild ? existing?.InstallerSha256 : null),
                UpdateFileName: platform == "android" || kind == "update"
                    ? storedFileName
                    : (sameVersionAndBuild ? existing?.UpdateFileName : null),
                UpdateSizeBytes: platform == "android" || kind == "update"
                    ? size
                    : (sameVersionAndBuild ? existing?.UpdateSizeBytes ?? 0 : 0),
                UpdateSha256: platform == "android" || kind == "update"
                    ? sha256
                    : (sameVersionAndBuild ? existing?.UpdateSha256 : null));

            if (existingIndex >= 0)
            {
                entries[existingIndex] = updated;
            }
            else
            {
                entries.Add(updated);
            }

            await WriteIndexUnsafeAsync(entries, cancellationToken);
            PruneUnreferencedFiles(subDir, updated);
            return updated;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<PortalResolvedArtifact?> ResolveDownloadAsync(
        string platformInput,
        string roleInput,
        string? requestedKind = null,
        CancellationToken cancellationToken = default)
    {
        string platform;
        string role;
        try
        {
            platform = NormalizePlatform(platformInput);
            role = NormalizeRole(roleInput);
        }
        catch (InvalidOperationException)
        {
            return null;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var entries = await ReadIndexUnsafeAsync(cancellationToken);
            var entry = entries.FirstOrDefault(item => item.Platform == platform && item.Role == role);
            if (entry is null) return null;

            string? fileName;
            long size;
            string? sha;
            string kind;

            if (string.Equals(requestedKind, "update", StringComparison.OrdinalIgnoreCase))
            {
                fileName = entry.UpdateFileName ?? entry.InstallerFileName;
                size = entry.UpdateFileName is not null ? entry.UpdateSizeBytes : entry.InstallerSizeBytes;
                sha = entry.UpdateFileName is not null ? entry.UpdateSha256 : entry.InstallerSha256;
                kind = entry.UpdateFileName is not null ? "update" : "installer";
            }
            else
            {
                fileName = entry.InstallerFileName ?? entry.UpdateFileName;
                size = entry.InstallerFileName is not null ? entry.InstallerSizeBytes : entry.UpdateSizeBytes;
                sha = entry.InstallerFileName is not null ? entry.InstallerSha256 : entry.UpdateSha256;
                kind = entry.InstallerFileName is not null ? "installer" : "update";
            }

            if (string.IsNullOrWhiteSpace(fileName) || string.IsNullOrWhiteSpace(sha))
            {
                return null;
            }

            var path = Path.Combine(_filesDir, platform, role, Path.GetFileName(fileName));
            if (!File.Exists(path))
            {
                return null;
            }

            return new PortalResolvedArtifact(
                entry,
                kind,
                fileName,
                path,
                size,
                sha,
                ContentTypeFor(fileName));
        }
        finally
        {
            _gate.Release();
        }
    }

    private static void ValidatePlatformExtension(string platform, string ext)
    {
        if (platform == "android" && ext != ".apk")
        {
            throw new InvalidOperationException("Bản Android phải là file .apk.");
        }
        if (platform == "windows" && ext == ".apk")
        {
            throw new InvalidOperationException("Bản Windows không thể dùng file .apk.");
        }
    }

    private static string DetermineArtifactKind(string platform, string ext, string? explicitKind)
    {
        if (platform == "android") return "installer";
        if (string.Equals(explicitKind, "update", StringComparison.OrdinalIgnoreCase)) return "update";
        if (string.Equals(explicitKind, "installer", StringComparison.OrdinalIgnoreCase)) return "installer";
        return ext == ".zip" ? "update" : "installer";
    }

    private static int RoleSortOrder(string role) => role switch
    {
        "local" => 0,
        "lan-server" => 1,
        "lan-client" => 2,
        _ => 9
    };

    private static string ContentTypeFor(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".apk" => "application/vnd.android.package-archive",
        ".exe" => "application/vnd.microsoft.portable-executable",
        ".zip" => "application/zip",
        ".msix" => "application/msix",
        ".msixbundle" => "application/msixbundle",
        _ => "application/octet-stream"
    };

    private static void PruneUnreferencedFiles(string subDir, PortalReleaseEntry current)
    {
        try
        {
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(current.InstallerFileName)) keep.Add(current.InstallerFileName);
            if (!string.IsNullOrWhiteSpace(current.UpdateFileName)) keep.Add(current.UpdateFileName);

            foreach (var file in Directory.EnumerateFiles(subDir))
            {
                var name = Path.GetFileName(file);
                if (!keep.Contains(name) && !name.EndsWith(".partial", StringComparison.OrdinalIgnoreCase))
                {
                    File.Delete(file);
                }
            }
        }
        catch
        {
            // Cleanup failure must never fail an otherwise valid release upload.
        }
    }

    private async Task<IReadOnlyList<PortalReleaseEntry>> ReadIndexUnsafeAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_indexPath))
        {
            return [];
        }
        var json = await File.ReadAllTextAsync(_indexPath, cancellationToken);
        return JsonSerializer.Deserialize<List<PortalReleaseEntry>>(json, JsonOptions) ?? [];
    }

    private async Task WriteIndexUnsafeAsync(IReadOnlyList<PortalReleaseEntry> entries, CancellationToken cancellationToken)
    {
        var temp = _indexPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var json = JsonSerializer.Serialize(entries, JsonOptions);
        await File.WriteAllTextAsync(temp, json, cancellationToken);
        File.Move(temp, _indexPath, overwrite: true);
    }
}
