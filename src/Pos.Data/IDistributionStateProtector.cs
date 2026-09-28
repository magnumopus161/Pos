using System.Security.Cryptography;

namespace Pos.Data;

/// <summary>Protects the machine-local distribution state. Never persist it unencrypted.</summary>
public interface IDistributionStateProtector
{
    Task<byte[]> ProtectAsync(byte[] payload, CancellationToken cancellationToken = default);
    Task<byte[]> UnprotectAsync(byte[] payload, CancellationToken cancellationToken = default);
}

internal sealed class WindowsDistributionStateProtector : IDistributionStateProtector
{
    private static readonly byte[] Entropy = "BeansAndBills.Distribution.v1"u8.ToArray();

    public Task<byte[]> ProtectAsync(byte[] payload, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Distribution state protection requires Windows.");
        return Task.FromResult(ProtectedData.Protect(payload, Entropy, DataProtectionScope.CurrentUser));
    }

    public Task<byte[]> UnprotectAsync(byte[] payload, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Distribution state protection requires Windows.");
        return Task.FromResult(ProtectedData.Unprotect(payload, Entropy, DataProtectionScope.CurrentUser));
    }
}
