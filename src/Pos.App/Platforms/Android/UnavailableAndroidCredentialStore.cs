using Pos.Core;

namespace Pos.App;

// Never fall back to Windows DPAPI or plaintext environment secrets on Android.
// Replace with a tested Android Keystore implementation before enabling provider setup.
public sealed class UnavailableAndroidCredentialStore : IPaymentSecretResolver, IProtectedCredentialStore
{
    private const string Message = "Kho credential bảo mật Android chưa được hỗ trợ; không thể cấu hình nhà cung cấp trên thiết bị này.";

    public bool IsConfigured(string reference) => false;
    public string Resolve(string reference) => throw new PlatformNotSupportedException(Message);
    public Task SaveAsync(string reference, string value, CancellationToken cancellationToken = default) =>
        Task.FromException(new PlatformNotSupportedException(Message));
    public Task DeleteAsync(string reference, CancellationToken cancellationToken = default) =>
        Task.FromException(new PlatformNotSupportedException(Message));
}
