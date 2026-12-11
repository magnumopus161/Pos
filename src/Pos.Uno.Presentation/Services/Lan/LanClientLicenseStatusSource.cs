using Pos.Core;

namespace Pos.Uno.Services;

/// <summary>Reads only the server-authoritative, redacted licence decision over pinned HTTPS.</summary>
internal sealed class LanClientLicenseStatusSource(ILanLicenseClient client) : ILicenseStatusSource
{
    public event Action? LicenseChanged;

    public async Task<LicenseStatus> GetLicenseStatusAsync(CancellationToken cancellationToken = default) =>
        await client.LicenseAsync(cancellationToken)
        ?? throw new UnauthorizedAccessException("Không thể xác nhận gói tính năng từ máy chủ.");

    internal void NotifySessionChanged() => LicenseChanged?.Invoke();
}
