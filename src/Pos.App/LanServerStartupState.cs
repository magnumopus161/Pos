namespace Pos.App;

/// <summary>
/// Cross-platform bootstrap boundary: host construction can fail before a listener exists (no shop LAN,
/// certificate unavailable). Keep the local application usable, never publish a stale endpoint,
/// and never block the main thread while SecureStorage or TLS initializes.
/// A failed attempt is retained until the operator either reopens the app or explicitly rotates
/// the server identity; nothing here rotates, retries writes or bypasses key protection silently.
/// </summary>
internal sealed class LanServerStartupState(Func<ILanServerBootstrap> resolveHost,
    Func<Task<bool>>? authorizeRotation = null) : ILanServerInfo
{
    private sealed record Snapshot(ILanServerInfo? Host, string? Error, bool RotationOffered);
    private readonly object _gate = new();
    private Snapshot _snapshot = new(null, null, false);
    private ILanServerBootstrap? _host;
    private Task? _attempt;
    private Task? _rotationAttempt;

    public bool IsRunning => Volatile.Read(ref _snapshot).Host?.IsRunning == true;
    public string? Endpoint => IsRunning ? Volatile.Read(ref _snapshot).Host?.Endpoint : null;
    public string? CertificateSha256 => IsRunning ? Volatile.Read(ref _snapshot).Host?.CertificateSha256 : null;
    public string? StartupError => Volatile.Read(ref _snapshot).Error;

    /// <summary>True only when a retained identity cannot serve the current address, so the operator
    /// can regenerate it. Regeneration forces every enrolled Client to enrol again.</summary>
    public bool RotationOffered => Volatile.Read(ref _snapshot).RotationOffered;

    internal Task StartAsync()
    {
        lock (_gate)
            return _attempt ??= Task.Run(() => AttemptAsync(rotate: false));
    }

    /// <summary>Explicit operator recovery. Recheck permission immediately before touching identity;
    /// duplicate requests share one attempt. No recovery before startup or against a live listener.</summary>
    internal Task RotateIdentityAsync()
    {
        lock (_gate)
        {
            if (_rotationAttempt is { IsCompleted: false }) return _rotationAttempt;
            if (_attempt is null || !_attempt.IsCompleted || !RotationOffered ||
                _host is null || _host.IsRunning || !_host.IdentityRequiresRotation)
                return Task.FromException(new InvalidOperationException("Identity rotation is not available."));
            _rotationAttempt = Task.Run(async () =>
            {
                if (authorizeRotation is null || !await authorizeRotation().ConfigureAwait(false))
                    throw new UnauthorizedAccessException("Không có quyền tạo lại chứng chỉ máy chủ.");
                // Admission is rechecked after asynchronous authorization as well.
                if (_host.IsRunning || !_host.IdentityRequiresRotation)
                    throw new InvalidOperationException("Identity rotation is not available.");
                await AttemptAsync(rotate: true).ConfigureAwait(false);
            });
            return _attempt = _rotationAttempt;
        }
    }

    private async Task AttemptAsync(bool rotate)
    {
        try
        {
            _host ??= resolveHost();
            if (rotate) await _host.RotateIdentityAsync().ConfigureAwait(false);
            await _host.StartAsync().ConfigureAwait(false);
            Volatile.Write(ref _snapshot, new Snapshot(_host, null, false));
        }
        catch (Exception error)
        {
#if DEBUG
            // Native LAN E2E launches explicitly opt into redacted startup diagnostics. Never log exception
            // messages, certificate material, secrets, or production startup failures.
            E2eStartupEvidence.TryRecord(Environment.GetCommandLineArgs(), error);
#endif
            // Never echo arbitrary exception text (file locations/key/provider details) to the UI.
            // The failure must not mint a new identity, fall back to plaintext or publish an address.
            var rotationOffered = _host?.IdentityRequiresRotation == true;
            Volatile.Write(ref _snapshot, new Snapshot(null,
                rotationOffered
                    ? "Địa chỉ mạng của thiết bị đã thay đổi hoặc chứng chỉ máy chủ không còn dùng được. Các máy Client đã ghép sẽ phải ghép lại."
                    : "Không thể mở máy chủ LAN. Kiểm tra Wi-Fi/LAN của thiết bị rồi mở lại ứng dụng. Không xóa dữ liệu hoặc chứng chỉ để bỏ qua lỗi.",
                rotationOffered));
        }
    }
}
