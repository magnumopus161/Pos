namespace Pos.Core;

/// <summary>
/// Read-only licence state for application navigation. Does not grant authority to
/// execute commands, import licences, access update settings or open local storage.
/// A remote implementation must fail closed when its server session is unavailable.
/// </summary>
public interface ILicenseStatusSource
{
    event Action? LicenseChanged;
    Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default);
}
