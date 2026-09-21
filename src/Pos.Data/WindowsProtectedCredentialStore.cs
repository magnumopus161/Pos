using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Pos.Core;

namespace Pos.Data;

/// <summary>
/// Stores local credentials outside SQLite using Windows DPAPI CurrentUser protection.
/// Legacy environment fallback remains available except for fixed PayOS desktop-payment references.
/// </summary>
public sealed class WindowsProtectedCredentialStore(string dataDirectory) : IPaymentSecretResolver, IProtectedCredentialStore
{
    private static readonly Regex AllowedReference = new("^[A-Z][A-Z0-9_]{2,127}$", RegexOptions.CultureInvariant);
    private static readonly byte[] Entropy = "BeansAndBills.POS.ProtectedCredential.v1"u8.ToArray();
    private readonly string _directory = Path.Combine(dataDirectory, "protected-credentials");
    private readonly SemaphoreSlim _gate = new(1, 1);

    public bool IsConfigured(string reference)
    {
        var key = ValidateReference(reference);
        return File.Exists(PathFor(key)) ||
            (!IsProtectedOnlyReference(key) && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(key)));
    }

    public string Resolve(string reference)
    {
        var key = ValidateReference(reference);
        var path = PathFor(key);
        if (!File.Exists(path))
        {
            var environmentValue = IsProtectedOnlyReference(key) ? null : Environment.GetEnvironmentVariable(key);
            if (string.IsNullOrWhiteSpace(environmentValue))
                throw new InvalidOperationException("Credential bảo mật chưa được cấu hình trên máy POS này.");
            return environmentValue.Trim();
        }

        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Kho credential DPAPI chỉ được hỗ trợ trên Windows.");
        byte[]? clear = null;
        try
        {
            var encrypted = File.ReadAllBytes(path);
            clear = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
            var value = Encoding.UTF8.GetString(clear);
            if (string.IsNullOrWhiteSpace(value)) throw new CryptographicException("Credential is empty.");
            return value;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            throw new InvalidOperationException("Không thể đọc credential bảo mật. Hãy cập nhật lại credential trong Cài đặt.", ex);
        }
        finally
        {
            if (clear is not null) CryptographicOperations.ZeroMemory(clear);
        }
    }

    public async Task SaveAsync(string reference, string value, CancellationToken cancellationToken = default)
    {
        var key = ValidateReference(reference);
        if (string.IsNullOrWhiteSpace(value) || value.Length > 4096)
            throw new InvalidOperationException("Credential không được để trống và không được vượt quá 4096 ký tự.");
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Kho credential DPAPI chỉ được hỗ trợ trên Windows.");

        await _gate.WaitAsync(cancellationToken);
        byte[]? clear = null;
        var temporaryPath = "";
        try
        {
            Directory.CreateDirectory(_directory);
            clear = Encoding.UTF8.GetBytes(value);
            var encrypted = ProtectedData.Protect(clear, Entropy, DataProtectionScope.CurrentUser);
            temporaryPath = Path.Combine(_directory, ".credential-" + Guid.NewGuid().ToString("N") + ".partial");
            await File.WriteAllBytesAsync(temporaryPath, encrypted, cancellationToken);
            File.Move(temporaryPath, PathFor(key), true);
        }
        finally
        {
            if (clear is not null) CryptographicOperations.ZeroMemory(clear);
            try { if (!string.IsNullOrEmpty(temporaryPath)) TryDelete(temporaryPath); }
            finally { _gate.Release(); }
        }
    }

    public async Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
    {
        var key = ValidateReference(reference);
        await _gate.WaitAsync(cancellationToken);
        try { TryDelete(PathFor(key)); }
        finally { _gate.Release(); }
    }

    private string PathFor(string reference)
    {
        var name = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(reference)));
        return Path.Combine(_directory, name + ".bin");
    }

    private static bool IsProtectedOnlyReference(string reference) =>
        string.Equals(reference, PayOsCredentialReferences.ApiKey, StringComparison.Ordinal) ||
        string.Equals(reference, PayOsCredentialReferences.ChecksumKey, StringComparison.Ordinal);

    private static string ValidateReference(string reference)
    {
        var key = reference?.Trim() ?? "";
        if (!AllowedReference.IsMatch(key)) throw new InvalidOperationException("Credential reference không hợp lệ.");
        return key;
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("Không thể cập nhật kho credential bảo mật.", ex);
        }
    }
}
