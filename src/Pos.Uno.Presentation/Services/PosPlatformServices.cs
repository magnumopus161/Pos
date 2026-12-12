using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Pos.Core;
using Pos.Data;

namespace Pos.Uno.Services;

public sealed class PosAppEnvironment : IPosAppEnvironment
{
    public PosAppEnvironment(string? dataDirectoryOverride = null, string[]? arguments = null, PosAppRole? role = null)
    {
        AppDataDirectory = ResolveDataDirectory(dataDirectoryOverride, arguments);
        var entryMeta = Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>().ToArray() ?? [];
        var metaVersion = entryMeta.FirstOrDefault(a => a.Key == "PosAppDisplayVersion")?.Value;
        var metaBuild = entryMeta.FirstOrDefault(a => a.Key == "PosAppBuild")?.Value;
        var metaRole = entryMeta.FirstOrDefault(a => a.Key == "PosAppDeploymentRole")?.Value;
        var assemblyVersion = typeof(PosAppEnvironment).Assembly.GetName().Version;
        VersionString = !string.IsNullOrWhiteSpace(metaVersion)
            ? metaVersion
            : (assemblyVersion is null ? "1.0.0" : $"{assemblyVersion.Major}.{assemblyVersion.Minor}.{assemblyVersion.Build}");
        BuildNumber = int.TryParse(metaBuild, out var parsedBuild) && parsedBuild > 0
            ? parsedBuild
            : (assemblyVersion?.Revision is > 0 ? assemblyVersion.Revision : 1);
        DeviceName = Environment.MachineName;
        PackageName = "com.beansandbills.pos";
        Role = role ?? (metaRole switch
        {
            "LanServer" => PosAppRole.LanServer,
            "LanClient" => PosAppRole.LanClient,
            _ => PosAppRole.Local
        });
    }

    public string AppDataDirectory { get; }
    public string VersionString { get; }
    public int BuildNumber { get; }
    public string DeviceName { get; }
    public string PackageName { get; }
    public PosAppRole Role { get; }

    private static string ResolveDataDirectory(string? dataDirectoryOverride, string[]? arguments)
    {
        if (!string.IsNullOrWhiteSpace(dataDirectoryOverride))
        {
            var full = Path.GetFullPath(dataDirectoryOverride);
            Directory.CreateDirectory(full);
            return full;
        }

#if DEBUG
        if (arguments is not null)
        {
            const string prefix = "--e2e-data=";
            var requested = arguments.FirstOrDefault(a => a.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (requested is not null)
            {
                var path = Path.GetFullPath(requested[prefix.Length..].Trim('"'));
                Directory.CreateDirectory(path);
                return path;
            }
        }
#endif

        if (OperatingSystem.IsAndroid())
        {
            var androidDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "POS");
            Directory.CreateDirectory(androidDir);
            return androidDir;
        }
        var dir = StartupSafetyGuard.ResolveStableDataDirectory();
        Directory.CreateDirectory(dir);
        return dir;
    }
}

/// <summary>
/// DPAPI-backed key/value secure store on Windows and app-sandbox private storage on Android,
/// implementing <see cref="IPosSecureStorage"/> without MAUI Essentials.
/// </summary>
public sealed class PosSecureStorage : IPosSecureStorage
{
    private static readonly byte[] Entropy = "BeansAndBills.POS.UnoSecureStorage.v1"u8.ToArray();
    private readonly string _directory;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public PosSecureStorage(IPosAppEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        _directory = Path.Combine(environment.AppDataDirectory, "uno-secure-storage");
    }

    public async Task<string?> GetAsync(string key)
    {
        ValidateKey(key);
        var path = PathFor(key);
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!File.Exists(path)) return null;
            var payload = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
            if (OperatingSystem.IsWindows())
            {
                var clear = ProtectedData.Unprotect(payload, Entropy, DataProtectionScope.CurrentUser);
                try { return Encoding.UTF8.GetString(clear); }
                finally { CryptographicOperations.ZeroMemory(clear); }
            }
            return Encoding.UTF8.GetString(payload);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SetAsync(string key, string value)
    {
        ValidateKey(key);
        ArgumentNullException.ThrowIfNull(value);
        var path = PathFor(key);
        await _gate.WaitAsync().ConfigureAwait(false);
        byte[]? clear = null;
        try
        {
            Directory.CreateDirectory(_directory);
            clear = Encoding.UTF8.GetBytes(value);
            var payload = OperatingSystem.IsWindows()
                ? ProtectedData.Protect(clear, Entropy, DataProtectionScope.CurrentUser)
                : clear;
            var tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            await File.WriteAllBytesAsync(tmp, payload).ConfigureAwait(false);
            File.Move(tmp, path, overwrite: true);
        }
        finally
        {
            if (clear is not null) CryptographicOperations.ZeroMemory(clear);
            _gate.Release();
        }
    }

    public bool Remove(string key)
    {
        ValidateKey(key);
        var path = PathFor(key);
        _gate.Wait();
        try
        {
            if (!File.Exists(path)) return false;
            File.Delete(path);
            return true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private string PathFor(string key)
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        return Path.Combine(_directory, hash + ".dat");
    }

    private static void ValidateKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException("Key cannot be empty.", nameof(key));
    }
}
