using Pos.Core;

namespace Pos.Uno.Services;

/// <summary>
/// Client-role shell session. Identity, permissions and open-shift state always come from
/// the pinned server session endpoint; no user/password/shift data is persisted locally.
/// Business commands must still authorize the bearer again on the server.
/// </summary>
internal sealed class LanClientPosSession : IPosSession, IDisposable
{
    private readonly object _sync = new();
    private readonly ILanSessionClient _client;
    private readonly ILanUnauthorizedNotifier? _notifier;
    private readonly SemaphoreSlim _authTransitions = new(1, 1);
    private readonly ILanRemoteSessionService? _remote;

    public LanClientPosSession(ILanSessionClient client, ILanRemoteSessionService? remote = null)
    {
        _client = client;
        _remote = remote;
        _notifier = client as ILanUnauthorizedNotifier;
        if (_notifier is not null) _notifier.Unauthorized += OnUnauthorized;
    }

    private UserAccount? _user;
    private WorkSession? _workSession;
    private string? _requestedPath;
    // Async replies belong to the identity that started them, not whichever actor is current on arrival.
    private long _generation;

    public UserAccount? User { get { lock (_sync) return _user; } }
    public WorkSession? WorkSession { get { lock (_sync) return _workSession; } }
    public bool IsAuthenticated { get { lock (_sync) return _user is not null; } }
    public bool HasOpenShift { get { lock (_sync) return _workSession?.Status == WorkSessionStatus.Open; } }
    public string? RequestedPath { get { lock (_sync) return _requestedPath; } }
    public event Action? Changed;

    public string HomePath { get { lock (_sync) return HomePathUnsafe(); } }

    private string HomePathUnsafe() => _user?.Permissions.Contains(PosPermission.SalesAccess) == true ? "/" :
        _user?.Permissions.Contains(PosPermission.ReportsOrders) == true ? "/orders" :
        _user?.Permissions.Contains(PosPermission.ReportsHistory) == true ? "/history" :
        _user?.Permissions.Contains(PosPermission.CatalogManage) == true ? "/menu-management" :
        _user?.Permissions.Contains(PosPermission.AttendanceClock) == true ? "/workforce" :
        _user?.Permissions.Contains(PosPermission.SettingsManage) == true ? "/settings" :
        _user?.Permissions.Contains(PosPermission.UsersManage) == true || _user?.Permissions.Contains(PosPermission.RolesManage) == true ? "/users" : "/access-denied";

    public Task<bool> NeedsSetupAsync() => Task.FromResult(false);

    public Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password) =>
        Task.FromResult<(bool, string?)>((false, "Chỉ máy chủ mới được thiết lập quản trị viên."));

    public async Task<(bool Success, string? Error)> LoginAsync(string username, string password)
    {
        var generation = ClearLocal();
        await _authTransitions.WaitAsync();
        try
        {
            if (!IsCurrent(generation)) return (false, AuthSession.GenericLoginFailure);
            return await LoginCoreAsync(username, password, generation);
        }
        finally { _authTransitions.Release(); }
    }

    private async Task<(bool Success, string? Error)> LoginCoreAsync(string username, string password, long generation)
    {
        if (!await _client.LoginAsync(username, password))
            return (false, AuthSession.GenericLoginFailure);
        if (!IsCurrent(generation)) return (false, AuthSession.GenericLoginFailure);
        if (_client is ILanSessionReadClient reader)
        {
            var read = await reader.ReadSessionAsync();
            if (!IsCurrent(generation)) return (false, AuthSession.GenericLoginFailure);
            if (read.Status == LanSessionReadStatus.Authenticated && read.Snapshot is not null)
            {
                if (!Apply(read.Snapshot, generation, await ReadRemoteStateAsync(read.Snapshot))) return (false, AuthSession.GenericLoginFailure);
            }
            else
            {
                ClearLocal(generation);
                await SafeServerLogoutAsync();
                return (false, read.Status == LanSessionReadStatus.Unauthorized
                    ? AuthSession.GenericLoginFailure
                    : "Không thể xác nhận phiên từ máy chủ.");
            }
        }
        else
        {
            var snapshot = await _client.SessionAsync();
            if (!IsCurrent(generation)) return (false, AuthSession.GenericLoginFailure);
            if (snapshot is null)
            {
                await SafeServerLogoutAsync();
                return (false, "Không thể xác nhận phiên từ máy chủ.");
            }
            if (!Apply(snapshot, generation)) return (false, AuthSession.GenericLoginFailure);
        }
        return (true, null);
    }

    public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash, DateOnly? businessDate = null) =>
        OpenShiftAsync(WorkShiftTemplate.Defaults.First(x => x.Shift == shift), openingCash, businessDate);

    /// <summary>The Server opens and persists the shift for this bearer's own account, as on the Server UI.</summary>
    public async Task<(bool Success, string? Error)> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null)
    {
        if (_remote is null) return (false, "Mở ca từ máy khách chưa được máy chủ hỗ trợ.");
        if (!IsAuthenticated) return (false, "Phiên đăng nhập đã hết hạn.");
        AdministrationResult result;
        try { result = await _remote.OpenShiftAsync(template, openingCash, businessDate); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            return (false, error.Message);
        }
        if (!result.Success) return (false, result.Error);
        await RefreshAsync();
        return HasOpenShift ? (true, null) : (false, "Máy chủ chưa xác nhận ca đã mở. Thử lại.");
    }

    public bool HasPermission(PosPermission permission)
    {
        lock (_sync) return _user?.Permissions.Contains(permission) == true;
    }

    public void RememberRequestedPath(string path)
    {
        if (path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal))
            lock (_sync) _requestedPath = path;
    }

    public string TakeDestination()
    {
        string? result;
        string home;
        lock (_sync)
        {
            result = _requestedPath;
            _requestedPath = null;
            home = HomePathUnsafe();
        }
        return string.IsNullOrWhiteSpace(result) ? home : result;
    }

    public void Logout()
    {
        // Schedule revocation before notifying subscribers, which may immediately initiate a new login.
        ClearLocal(beforeNotify: () => { _ = RevokeServerSessionAsync(); });
    }

    public async Task RefreshAsync()
    {
        long generation;
        lock (_sync)
        {
            // Logout clears the shell immediately, even if server revocation is still waiting.
            if (_user is null) return;
            generation = _generation;
        }
        if (_client is ILanSessionReadClient reader)
        {
            var result = await reader.ReadSessionAsync();
            if (result.Status == LanSessionReadStatus.Authenticated && result.Snapshot is not null)
                Apply(result.Snapshot, generation, await ReadRemoteStateAsync(result.Snapshot));
            else if (result.Status == LanSessionReadStatus.Unauthorized)
                ClearLocal(generation);

            return;
        }

        var snapshot = await _client.SessionAsync();
        if (snapshot is null) ClearLocal(generation);
        else Apply(snapshot, generation);
    }

    private bool IsCurrent(long generation)
    {
        lock (_sync) return generation == _generation;
    }

    /// <summary>
    /// The Server's own (redacted) account and shift records, so every shared page shows exactly what the
    /// Server UI shows. Unavailable on older Servers; the snapshot projection is used instead.
    /// </summary>
    private async Task<LanRemoteSessionState?> ReadRemoteStateAsync(LanSessionSnapshot snapshot)
    {
        if (_remote is null) return null;
        try
        {
            var state = await _remote.CurrentAsync();
            return state.User.Id == snapshot.UserId ? state : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
            or NotSupportedException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private bool Apply(LanSessionSnapshot snapshot, long generation, LanRemoteSessionState? state = null)
    {
        var now = DateTimeOffset.UtcNow;
        // Permissions always come from the bearer snapshot; the Server record supplies display facts only.
        var user = state?.User is { } account
            ? account with { PasswordHash = "", RoleClaims = snapshot.Permissions.ToHashSet(), DisplayName = snapshot.DisplayName,
                RoleId = snapshot.RoleId, RoleName = snapshot.RoleName, IsActive = true, RoleIsActive = true }
            : new UserAccount(snapshot.UserId, snapshot.UserId, snapshot.UserId.ToUpperInvariant(), snapshot.DisplayName,
                snapshot.RoleId, snapshot.RoleName, true, "", snapshot.Permissions.ToHashSet(), true, now, now);
        var session = snapshot.HasOpenShift && snapshot.WorkSessionId is { Length: > 0 } shiftId
            ? state?.WorkSession is { } shift && shift.Id == shiftId
                ? shift
                : new WorkSession(shiftId, snapshot.UserId, snapshot.DisplayName, snapshot.RoleId, snapshot.RoleName,
                    DateOnly.FromDateTime(DateTime.Today), WorkShift.Morning, 0, now)
            : null;
        lock (_sync)
        {
            if (generation != _generation) return false;
            _user = user;
            _workSession = session;
        }
        Changed?.Invoke();
        return true;
    }

    // A stale generation never clears a newer identity. beforeNotify runs after the state change but before
    // subscribers are told, so a subscriber that immediately starts a login queues behind the revocation.
    private long ClearLocal(long? expectedGeneration = null, Action? beforeNotify = null)
    {
        long generation;
        lock (_sync)
        {
            if (expectedGeneration is { } expected && expected != _generation) return _generation;
            generation = ++_generation;
            _user = null;
            _workSession = null;
            _requestedPath = null;
        }
        beforeNotify?.Invoke();
        Changed?.Invoke();
        return generation;
    }

    private async Task RevokeServerSessionAsync()
    {
        // Queue revocation before a subsequent login. A delayed logout must not revoke
        // the new actor's bearer, and a late login reply must be revoked after logout.
        await _authTransitions.WaitAsync();
        try { await SafeServerLogoutAsync(); }
        finally { _authTransitions.Release(); }
    }

    private async Task SafeServerLogoutAsync()
    {
        try { await _client.LogoutAsync(); }
        catch { /* Local state is already cleared; a lost server reply expires naturally. */ }
    }

    private void OnUnauthorized() => ClearLocal();

    public void Dispose()
    {
        if (_notifier is not null) _notifier.Unauthorized -= OnUnauthorized;
    }
}
