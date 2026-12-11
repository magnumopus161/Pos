using Pos.Core;

namespace Pos.Uno.Services;

internal sealed class LanServerStartupState(
    Func<ILanServerBootstrap> resolveHost,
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
    public bool RotationOffered => Volatile.Read(ref _snapshot).RotationOffered;

    public bool CanApproveJoins => Volatile.Read(ref _snapshot).Host is not null;

    public bool PairingEnabled => Volatile.Read(ref _snapshot).Host?.PairingEnabled == true;

    public LanJoinRequestView? PendingJoin() => Volatile.Read(ref _snapshot).Host?.PendingJoin();

    public bool ApproveJoin(Guid requestId) => Volatile.Read(ref _snapshot).Host?.ApproveJoin(requestId) == true;

    public bool DenyJoin(Guid requestId) => Volatile.Read(ref _snapshot).Host?.DenyJoin(requestId) == true;

    public bool SetPairingEnabled(bool enabled) => Volatile.Read(ref _snapshot).Host?.SetPairingEnabled(enabled) == true;

    internal Task StartAsync()
    {
        lock (_gate)
            return _attempt ??= Task.Run(() => AttemptAsync(rotate: false));
    }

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
        catch (Exception)
        {
            var rotationOffered = _host?.IdentityRequiresRotation == true;
            Volatile.Write(ref _snapshot, new Snapshot(null,
                rotationOffered
                    ? "Địa chỉ mạng của thiết bị đã thay đổi hoặc chứng chỉ máy chủ không còn dùng được. Các máy Client đã ghép sẽ phải ghép lại."
                    : "Không thể mở máy chủ LAN. Kiểm tra Wi-Fi/LAN của thiết bị rồi mở lại ứng dụng. Không xóa dữ liệu hoặc chứng chỉ để bỏ qua lỗi.",
                rotationOffered));
        }
    }
}
