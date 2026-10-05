#if ANDROID
using System.Security.Cryptography;
using Pos.Data;

namespace Pos.App;

/// <summary>
/// AES-GCM file protection with a per-install key held by MAUI SecureStorage's
/// Android Keystore-backed encrypted preferences. The key is never backed up in
/// the POS .bbbackup; imported state must be reissued through a deliberate flow.
/// </summary>
internal sealed class AndroidDistributionStateProtector : IDistributionStateProtector
{
    private const string KeyReference = "orkoi-distribution-state-key-v1";
    private const int MaxPayloadBytes = 1024 * 1024;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly byte[] AssociatedData = "BeansAndBills.Distribution.Android.v1"u8.ToArray();

    public async Task<byte[]> ProtectAsync(byte[] payload, CancellationToken cancellationToken = default)
    {
        if (payload.Length > MaxPayloadBytes) throw new CryptographicException("Distribution state exceeds the protected size limit.");
        await _gate.WaitAsync(cancellationToken);
        byte[]? key = null;
        try
        {
            var stored = await SecureStorage.Default.GetAsync(KeyReference);
            if (stored is null)
            {
                key = RandomNumberGenerator.GetBytes(32);
                await SecureStorage.Default.SetAsync(KeyReference, Convert.ToBase64String(key));
            }
            else key = DecodeKey(stored);
            cancellationToken.ThrowIfCancellationRequested();
            var nonce = RandomNumberGenerator.GetBytes(12);
            var output = new byte[1 + nonce.Length + 16 + payload.Length];
            output[0] = 1;
            nonce.CopyTo(output.AsSpan(1));
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, payload, output.AsSpan(29), output.AsSpan(13, 16), AssociatedData);
            return output;
        }
        finally
        {
            if (key is not null) CryptographicOperations.ZeroMemory(key);
            _gate.Release();
        }
    }

    public async Task<byte[]> UnprotectAsync(byte[] payload, CancellationToken cancellationToken = default)
    {
        if (payload.Length is < 29 or > MaxPayloadBytes + 29 || payload[0] != 1)
            throw new CryptographicException("Invalid protected distribution state.");
        await _gate.WaitAsync(cancellationToken);
        byte[]? key = null;
        try
        {
            // A restored/copy-pasted encrypted file without its device key must never
            // silently receive a newly generated key or reset its licence/trial state.
            var stored = await SecureStorage.Default.GetAsync(KeyReference)
                ?? throw new CryptographicException("Distribution state key is unavailable on this device.");
            key = DecodeKey(stored);
            cancellationToken.ThrowIfCancellationRequested();
            var clear = new byte[payload.Length - 29];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(payload.AsSpan(1, 12), payload.AsSpan(29), payload.AsSpan(13, 16), clear, AssociatedData);
            return clear;
        }
        finally
        {
            if (key is not null) CryptographicOperations.ZeroMemory(key);
            _gate.Release();
        }
    }

    private static byte[] DecodeKey(string stored)
    {
        try
        {
            var key = Convert.FromBase64String(stored);
            if (key.Length == 32) return key;
            CryptographicOperations.ZeroMemory(key);
        }
        catch (FormatException) { }
        throw new CryptographicException("Invalid device distribution state key.");
    }
}
#endif
