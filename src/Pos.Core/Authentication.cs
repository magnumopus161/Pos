namespace Pos.Core;

public enum UserRole { Cashier, Administrator }

public enum PosPermission
{
    SalesAccess,
    SalesCheckout,
    ReportsOrders,
    ReportsHistory,
    CatalogManage,
    SettingsManage,
    UsersManage,
}

public enum WorkShift { Morning, Afternoon, Evening }

public sealed record UserAccount(
    string Id,
    string Username,
    string NormalizedUsername,
    string DisplayName,
    UserRole Role,
    string PasswordHash,
    IReadOnlySet<PosPermission> Permissions,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record WorkSession(
    string Id,
    string UserId,
    string DisplayName,
    UserRole Role,
    DateOnly BusinessDate,
    WorkShift Shift,
    long OpeningCash,
    DateTimeOffset OpenedAt);

public interface IUserStore
{
    Task<int> CountAsync();
    Task<IReadOnlyList<UserAccount>> AllAsync();
    Task<UserAccount?> FindByUsernameAsync(string normalizedUsername);
    Task SaveAsync(UserAccount user);
}

public interface IWorkSessionStore
{
    Task SaveAsync(WorkSession session);
}

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string encodedHash);
}

public static class AccessPolicy
{
    public static IReadOnlySet<PosPermission> Defaults(UserRole role) => role switch
    {
        UserRole.Administrator => Enum.GetValues<PosPermission>().ToHashSet(),
        _ => new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.SalesCheckout },
    };

    public static string RoleLabel(UserRole role) => role switch
    {
        UserRole.Administrator => "Quản trị viên",
        _ => "Thu ngân",
    };

    public static string ShiftLabel(WorkShift shift) => shift switch
    {
        WorkShift.Morning => "Ca sáng",
        WorkShift.Afternoon => "Ca chiều",
        _ => "Ca tối",
    };

    public static string NormalizeUsername(string username) => username.Trim().ToUpperInvariant();
}

/// <summary>In-memory identity for one app process. Reopening the application always requires login.</summary>
public sealed class AuthSession(IUserStore users, IWorkSessionStore workSessions, IPasswordHasher passwords)
{
    public UserAccount? User { get; private set; }
    public WorkSession? WorkSession { get; private set; }
    public string? RequestedPath { get; private set; }
    public bool IsAuthenticated => User is not null;
    public bool HasOpenShift => WorkSession is not null;

    public event Action? Changed;

    public Task<bool> NeedsSetupAsync() => NeedsSetupCoreAsync();

    private async Task<bool> NeedsSetupCoreAsync() => await users.CountAsync() == 0;

    public async Task<(bool Success, string? Error)> SetupAdministratorAsync(
        string displayName, string username, string password)
    {
        if (await users.CountAsync() != 0)
            return (false, "Thiết lập ban đầu đã hoàn tất.");

        var validation = ValidateCredentials(displayName, username, password);
        if (validation is not null) return (false, validation);

        var now = DateTimeOffset.Now;
        var account = new UserAccount(
            Guid.NewGuid().ToString("N"), username.Trim(), AccessPolicy.NormalizeUsername(username),
            displayName.Trim(), UserRole.Administrator, passwords.Hash(password),
            AccessPolicy.Defaults(UserRole.Administrator), true, now, now);
        await users.SaveAsync(account);
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> LoginAsync(string username, string password)
    {
        var normalized = AccessPolicy.NormalizeUsername(username);
        var account = await users.FindByUsernameAsync(normalized);
        if (account is null || !account.IsActive || !passwords.Verify(password, account.PasswordHash))
            return (false, "Tên đăng nhập hoặc mật khẩu không đúng.");

        User = account;
        WorkSession = null;
        Changed?.Invoke();
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash)
    {
        if (User is null) return (false, "Phiên đăng nhập đã hết hạn.");
        if (openingCash < 0) return (false, "Tiền mặt đầu ca không được nhỏ hơn 0 ₫.");
        if (WorkSession is not null) return (true, null);

        var now = DateTimeOffset.Now;
        WorkSession = new WorkSession(
            Guid.NewGuid().ToString("N"), User.Id, User.DisplayName, User.Role,
            DateOnly.FromDateTime(now.LocalDateTime), shift, openingCash, now);
        await workSessions.SaveAsync(WorkSession);
        Changed?.Invoke();
        return (true, null);
    }

    public bool HasPermission(PosPermission permission) =>
        User?.IsActive == true && User.Permissions.Contains(permission);

    public void RememberRequestedPath(string path)
    {
        if (path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal)) RequestedPath = path;
    }

    public string TakeDestination()
    {
        var destination = RequestedPath;
        RequestedPath = null;
        return string.IsNullOrWhiteSpace(destination) ? HomePath : destination;
    }

    public string HomePath =>
        HasPermission(PosPermission.SalesAccess) ? "/" :
        HasPermission(PosPermission.ReportsOrders) ? "/orders" :
        HasPermission(PosPermission.ReportsHistory) ? "/history" :
        HasPermission(PosPermission.CatalogManage) ? "/menu-management" :
        HasPermission(PosPermission.SettingsManage) ? "/settings" :
        HasPermission(PosPermission.UsersManage) ? "/users" : "/access-denied";

    public void Logout()
    {
        User = null;
        WorkSession = null;
        RequestedPath = null;
        Changed?.Invoke();
    }

    public async Task RefreshAsync()
    {
        if (User is null) return;
        var current = await users.FindByUsernameAsync(User.NormalizedUsername);
        if (current?.IsActive != true)
        {
            Logout();
            return;
        }
        User = current;
        Changed?.Invoke();
    }

    public static string? ValidateCredentials(string displayName, string username, string password)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return "Vui lòng nhập tên hiển thị.";
        if (string.IsNullOrWhiteSpace(username) || username.Trim().Length < 3)
            return "Tên đăng nhập phải có ít nhất 3 ký tự.";
        if (password.Length < 6) return "Mật khẩu phải có ít nhất 6 ký tự.";
        return null;
    }
}

public sealed class UserAdministration(IUserStore users, IPasswordHasher passwords, AuthSession auth)
{
    public Task<IReadOnlyList<UserAccount>> AllAsync() => EnsureThen(() => users.AllAsync());

    public async Task<(bool Success, string? Error)> SaveAsync(
        string? id, string displayName, string username, string? password,
        UserRole role, IReadOnlySet<PosPermission> permissions, bool active)
    {
        EnsureAuthorized();
        var normalized = AccessPolicy.NormalizeUsername(username);
        var all = await users.AllAsync();
        var duplicate = all.FirstOrDefault(x => x.NormalizedUsername == normalized && x.Id != id);
        if (duplicate is not null) return (false, "Tên đăng nhập đã tồn tại.");

        var existing = id is null ? null : all.FirstOrDefault(x => x.Id == id);
        var validation = AuthSession.ValidateCredentials(displayName, username,
            existing is null ? password ?? "" : string.IsNullOrEmpty(password) ? "******" : password);
        if (validation is not null) return (false, validation);

        if (role != UserRole.Administrator && permissions.Contains(PosPermission.UsersManage))
            return (false, "Chỉ quản trị viên được cấp quyền quản lý tài khoản.");

        var removesFullAdministrator = existing is
            { IsActive: true, Role: UserRole.Administrator } &&
            existing.Permissions.Contains(PosPermission.UsersManage) &&
            (!active || role != UserRole.Administrator || !permissions.Contains(PosPermission.UsersManage));
        if (removesFullAdministrator && all.Count(IsFullAdministrator) <= 1)
            return (false, "Hệ thống phải luôn còn ít nhất một quản trị viên đầy đủ.");

        if (existing?.Id == auth.User?.Id &&
            (!active || role != UserRole.Administrator || !permissions.Contains(PosPermission.UsersManage)))
            return (false, "Không thể vô hiệu hóa hoặc gỡ quyền quản trị của tài khoản đang đăng nhập.");

        var now = DateTimeOffset.Now;
        var account = new UserAccount(
            existing?.Id ?? Guid.NewGuid().ToString("N"), username.Trim(), normalized,
            displayName.Trim(), role,
            string.IsNullOrEmpty(password) ? existing!.PasswordHash : passwords.Hash(password),
            permissions.ToHashSet(), active, existing?.CreatedAt ?? now, now);
        await users.SaveAsync(account);
        if (account.Id == auth.User?.Id) await auth.RefreshAsync();
        return (true, null);
    }

    private static bool IsFullAdministrator(UserAccount user) =>
        user.IsActive && user.Role == UserRole.Administrator && user.Permissions.Contains(PosPermission.UsersManage);

    private void EnsureAuthorized()
    {
        if (!auth.HasPermission(PosPermission.UsersManage))
            throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý người dùng.");
    }

    private async Task<T> EnsureThen<T>(Func<Task<T>> operation)
    {
        EnsureAuthorized();
        return await operation();
    }
}
