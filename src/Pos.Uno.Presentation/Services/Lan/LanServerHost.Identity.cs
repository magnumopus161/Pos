using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Pos.Core;

namespace Pos.Uno.Services;

/// <summary>
/// Retained LAN server identity: certificate creation, PFX password custody and supervised rotation.
/// Split out of <see cref="LanServerHost"/> so the listener/routing half stays reviewable.
/// </summary>
internal sealed partial class LanServerHost
{
    private const string PasswordKey = "pos.lan.server-certificate-password.v1";

    internal bool IdentityRequiresRotation { get; private set; }

    /// <summary>
    /// Replaces the retained server identity. Every Client must re-enrol afterwards, so callers must
    /// obtain an explicit operator confirmation and must never run this as a silent retry.
    /// </summary>
    internal async Task RotateIdentityAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_server is not null || !IdentityRequiresRotation)
            throw new InvalidOperationException("The LAN identity can only be rotated after a retained-identity failure, while the listener is stopped.");
        var directory = Path.Combine(_dataDirectory, "lan");
        var identityPath = Path.Combine(directory, "server-identity.pfx");
        if (File.Exists(identityPath)) File.Delete(identityPath);
        await DeletePasswordAsync(directory, cancellationToken).ConfigureAwait(false);
        IdentityRequiresRotation = false;
    }

    private async Task<X509Certificate2> LoadOrCreateCertificateAsync(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(_dataDirectory, "lan");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "server-identity.pfx");
        var password = await LoadPasswordAsync(directory, cancellationToken).ConfigureAwait(false);
        if (File.Exists(path) && string.IsNullOrWhiteSpace(password))
        {
            IdentityRequiresRotation = true;
            throw new InvalidOperationException("LAN certificate key is unavailable; do not silently replace an enrolled server identity.");
        }
        if (File.Exists(path))
        {
            var existing = X509CertificateLoader.LoadPkcs12FromFile(path, password!, X509KeyStorageFlags.Exportable);
            if (existing.HasPrivateKey && existing.NotBefore.ToUniversalTime() <= DateTime.UtcNow &&
                existing.NotAfter.ToUniversalTime() > DateTime.UtcNow.AddDays(14) && CertificateContainsAddress(existing, _address))
                return existing;
            existing.Dispose();
            IdentityRequiresRotation = true;
            throw new InvalidOperationException("LAN certificate expired or does not match the configured address; supervised rotation is required.");
        }

        password = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        using var key = RSA.Create(3072);
        var request = new CertificateRequest($"CN=ORKOI POS LAN {_address}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(
            new OidCollection { new("1.3.6.1.5.5.7.3.1") }, true));
        var san = new SubjectAlternativeNameBuilder();
        san.AddIpAddress(_address);
        request.CertificateExtensions.Add(san.Build());
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(397));
        var bytes = generated.Export(X509ContentType.Pkcs12, password);
        var temporary = path + ".new";
        await File.WriteAllBytesAsync(temporary, bytes, cancellationToken).ConfigureAwait(false);
        await SavePasswordAsync(directory, password, cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, false);
        return X509CertificateLoader.LoadPkcs12(bytes, password, X509KeyStorageFlags.Exportable);
    }

    private async Task<string?> LoadPasswordAsync(string directory, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(directory, ".server-identity-key");
            if (!File.Exists(path)) return null;
            var encrypted = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
            var clear = ProtectedData.Unprotect(encrypted, Encoding.UTF8.GetBytes(PasswordKey), DataProtectionScope.CurrentUser);
            try { return Encoding.UTF8.GetString(clear); }
            finally { CryptographicOperations.ZeroMemory(clear); }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return await _secureStorage.GetAsync(PasswordKey).ConfigureAwait(false);
    }

    private async Task SavePasswordAsync(string directory, string password, CancellationToken cancellationToken)
    {
        if (OperatingSystem.IsWindows())
        {
            var clear = Encoding.UTF8.GetBytes(password);
            byte[]? encrypted = null;
            try
            {
                encrypted = ProtectedData.Protect(clear, Encoding.UTF8.GetBytes(PasswordKey), DataProtectionScope.CurrentUser);
                var path = Path.Combine(directory, ".server-identity-key");
                var temporary = path + ".new";
                await File.WriteAllBytesAsync(temporary, encrypted, cancellationToken).ConfigureAwait(false);
                File.Move(temporary, path, false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(clear);
                if (encrypted is not null) CryptographicOperations.ZeroMemory(encrypted);
            }
            return;
        }
        cancellationToken.ThrowIfCancellationRequested();
        await _secureStorage.SetAsync(PasswordKey, password).ConfigureAwait(false);
    }

    /// <summary>Removes the stored PFX password; the identity is unusable until a new one is created.</summary>
    private Task DeletePasswordAsync(string directory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (OperatingSystem.IsWindows())
        {
            var path = Path.Combine(directory, ".server-identity-key");
            if (File.Exists(path)) File.Delete(path);
            return Task.CompletedTask;
        }
        _secureStorage.Remove(PasswordKey);
        return Task.CompletedTask;
    }

    private static bool CertificateContainsAddress(X509Certificate2 certificate, IPAddress address)
    {
        var san = certificate.Extensions.OfType<X509Extension>()
            .FirstOrDefault(extension => extension.Oid?.Value == "2.5.29.17");
        return san?.Format(false).Contains(address.ToString(), StringComparison.OrdinalIgnoreCase) == true;
    }
}
