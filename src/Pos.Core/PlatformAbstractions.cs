namespace Pos.Core;

/// <summary>
/// Platform-neutral secure key/value store abstraction so application and LAN services
/// no longer couple directly to MAUI Essentials <c>SecureStorage</c>.
/// </summary>
public interface IPosSecureStorage
{
    Task<string?> GetAsync(string key);
    Task SetAsync(string key, string value);
    bool Remove(string key);
}

/// <summary>
/// Platform-neutral host paths, package identity, and device metadata.
/// </summary>
public interface IPosAppEnvironment
{
    string AppDataDirectory { get; }
    string VersionString { get; }
    int BuildNumber { get; }
    string DeviceName { get; }
    string PackageName { get; }
}
