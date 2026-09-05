using System.Security.Claims;
using System.Text;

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
    RolesManage,
}

public enum ClaimOverrideEffect { Allow, Deny }
public enum WorkShift { Morning, Afternoon, Evening }

public sealed record RoleRecord(
    string Id,
    string Name,
    string NormalizedName,
    string Description,
    bool IsActive,
    IReadOnlySet<PosPermission> Claims,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record UserClaimOverride(PosPermission Permission, ClaimOverrideEffect Effect);

public sealed record UserAccount(
    string Id,
    string Username,
    string NormalizedUsername,
    string DisplayName,
    string RoleId,
    string RoleName,
    bool RoleIsActive,
    string PasswordHash,
    IReadOnlySet<PosPermission> RoleClaims,
    IReadOnlySet<PosPermission> AllowedClaims,
    IReadOnlySet<PosPermission> DeniedClaims,
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public IReadOnlySet<PosPermission> Permissions => RoleClaims
        .Concat(AllowedClaims)
        .Except(DeniedClaims)
        .Where(PermissionClaimCatalog.IsKnown)
        .ToHashSet();

    public UserRole Role => RoleId == AccessPolicy.AdministratorRoleId ? UserRole.Administrator : UserRole.Cashier;

    public UserAccount(string id, string username, string normalizedUsername, string displayName, UserRole role,
        string passwordHash, IReadOnlySet<PosPermission> permissions, bool isActive, DateTimeOffset createdAt, DateTimeOffset updatedAt)
        : this(id, username, normalizedUsername, displayName,
            role == UserRole.Administrator ? AccessPolicy.AdministratorRoleId : AccessPolicy.CashierRoleId,
            role == UserRole.Administrator ? "Quản trị viên" : "Thu ngân", true, passwordHash,
            permissions, new HashSet<PosPermission>(), new HashSet<PosPermission>(), isActive, createdAt, updatedAt) { }
}

public sealed record WorkSession(
    string Id,
    string UserId,
    string DisplayName,
    string RoleId,
    string RoleName,
    DateOnly BusinessDate,
    WorkShift Shift,
    long OpeningCash,
    DateTimeOffset OpenedAt)
{
    public WorkSession(string id, string userId, string displayName, UserRole role, DateOnly businessDate,
        WorkShift shift, long openingCash, DateTimeOffset openedAt)
        : this(id, userId, displayName,
            role == UserRole.Administrator ? AccessPolicy.AdministratorRoleId : AccessPolicy.CashierRoleId,
            role == UserRole.Administrator ? "Quản trị viên" : "Thu ngân", businessDate, shift, openingCash, openedAt) { }
}

public sealed record WorkSessionReport(
    string Id,
    string UserId,
    string DisplayName,
    string RoleId,
    string RoleName,
    DateOnly BusinessDate,
    WorkShift Shift,
    long OpeningCash,
    DateTimeOffset OpenedAt)
{
    public WorkSessionReport(string id, string userId, string displayName, UserRole role, DateOnly businessDate,
        WorkShift shift, long openingCash, DateTimeOffset openedAt)
        : this(id, userId, displayName,
            role == UserRole.Administrator ? AccessPolicy.AdministratorRoleId : AccessPolicy.CashierRoleId,
            role == UserRole.Administrator ? "Quản trị viên" : "Thu ngân", businessDate, shift, openingCash, openedAt) { }
}

public sealed record AdministrationResult(bool Success, string? Error = null)
{
    public static AdministrationResult Ok() => new(true);
    public static AdministrationResult Fail(string error) => new(false, error);
}

public interface IUserStore
{
    Task<int> CountAsync();
    Task<IReadOnlyList<UserAccount>> AllAsync();
    Task<UserAccount?> FindByUsernameAsync(string normalizedUsername);
    async Task<UserAccount?> FindByIdAsync(string id) => (await AllAsync()).FirstOrDefault(x => x.Id == id);
    Task<bool> TryCreateFirstAsync(UserAccount user);
    Task SaveAsync(UserAccount user);
    async Task<AdministrationResult> SaveManagedAsync(UserAccount user, string actorId, IReadOnlySet<PosPermission> actorClaims)
    {
        await SaveAsync(user);
        return AdministrationResult.Ok();
    }
}

public interface IRoleStore
{
    Task<IReadOnlyList<RoleRecord>> AllAsync();
    Task<RoleRecord?> FindByIdAsync(string id);
    Task<AdministrationResult> SaveManagedAsync(RoleRecord role, string actorId, IReadOnlySet<PosPermission> actorClaims, bool confirmAccessReduction);
    Task<AdministrationResult> DeleteManagedAsync(string roleId, string actorId, IReadOnlySet<PosPermission> actorClaims);
    Task<int> AssignedAccountCountAsync(string roleId);
}

public interface IWorkSessionStore { Task SaveAsync(WorkSession session); }
public interface IWorkSessionReportStore { Task<IReadOnlyList<WorkSessionReport>> ByBusinessDateAsync(DateOnly businessDate); }

public interface IPasswordHasher
{
    string Hash(string password);
    bool Verify(string password, string encodedHash);
    bool NeedsRehash(string encodedHash);
}

public sealed record LoginThrottleState(bool IsLocked, TimeSpan RemainingLockout, int FailedAttempts);
public interface ILoginThrottle
{
    LoginThrottleState GetState(string normalizedUsername);
    void RecordFailure(string normalizedUsername);
    void Reset(string normalizedUsername);
}

public sealed class LocalLoginThrottle(int threshold = 5, TimeSpan? lockoutDuration = null, Func<DateTimeOffset>? now = null) : ILoginThrottle
{
    private readonly object _gate = new();
    private readonly Dictionary<string, AttemptState> _attempts = new(StringComparer.Ordinal);
    private readonly TimeSpan _lockoutDuration = lockoutDuration ?? TimeSpan.FromSeconds(30);
    private readonly Func<DateTimeOffset> _now = now ?? (() => DateTimeOffset.Now);

    public LoginThrottleState GetState(string normalizedUsername)
    {
        lock (_gate)
        {
            if (!_attempts.TryGetValue(normalizedUsername, out var state) || state.LockedUntil is null)
                return new(false, TimeSpan.Zero, state?.Failures ?? 0);
            var remaining = state.LockedUntil.Value - _now();
            if (remaining > TimeSpan.Zero) return new(true, remaining, state.Failures);
            _attempts.Remove(normalizedUsername);
            return new(false, TimeSpan.Zero, 0);
        }
    }

    public void RecordFailure(string normalizedUsername)
    {
        lock (_gate)
        {
            _attempts.TryGetValue(normalizedUsername, out var current);
            var failures = (current?.Failures ?? 0) + 1;
            _attempts[normalizedUsername] = new(failures,
                failures >= threshold ? _now().Add(_lockoutDuration) : current?.LockedUntil);
        }
    }

    public void Reset(string normalizedUsername) { lock (_gate) _attempts.Remove(normalizedUsername); }
    private sealed record AttemptState(int Failures, DateTimeOffset? LockedUntil);
}

public static class PermissionClaimCatalog
{
    public sealed record Definition(PosPermission Permission, string Key, string Group, string Label, string Description);
    public static readonly IReadOnlyList<Definition> All =
    [
        new(PosPermission.SalesAccess, "Sales.Access", "Bán hàng", "Truy cập bán hàng", "Mở màn hình bán hàng và chỉnh sửa giỏ hàng."),
        new(PosPermission.SalesCheckout, "Sales.Checkout", "Bán hàng", "Thanh toán", "Hoàn tất thanh toán và in hóa đơn."),
        new(PosPermission.ReportsOrders, "Reports.Orders", "Báo cáo", "Báo cáo đơn hàng", "Xem đơn hàng và doanh thu."),
        new(PosPermission.ReportsHistory, "Reports.History", "Báo cáo", "Lịch sử giao dịch", "Xem lịch sử giao dịch."),
        new(PosPermission.CatalogManage, "Catalog.Manage", "Quản trị", "Quản lý thực đơn", "Tạo, sửa và lưu trữ dữ liệu thực đơn."),
        new(PosPermission.SettingsManage, "Settings.Manage", "Quản trị", "Quản lý cài đặt", "Thay đổi cấu hình cửa hàng và hệ thống."),
        new(PosPermission.UsersManage, "Users.Manage", "Quản trị", "Quản lý tài khoản", "Tạo, khóa, gán vai trò và đặt lại mật khẩu."),
        new(PosPermission.RolesManage, "Roles.Manage", "Quản trị", "Quản lý vai trò", "Tạo vai trò và phân quyền cho vai trò."),
    ];

    public static IReadOnlySet<PosPermission> EveryPermission { get; } = All.Select(x => x.Permission).ToHashSet();
    public static bool IsKnown(PosPermission permission) => All.Any(x => x.Permission == permission);
    public static string Key(PosPermission permission) => All.First(x => x.Permission == permission).Key;
    public static bool TryParse(string key, out PosPermission permission)
    {
        var definition = All.FirstOrDefault(x => string.Equals(x.Key, key, StringComparison.Ordinal));
        permission = definition?.Permission ?? default;
        return definition is not null;
    }
}

public static class AccessPolicy
{
    public const string CashierRoleId = "role-cashier";
    public const string AdministratorRoleId = "role-administrator";
    public static IReadOnlySet<PosPermission> CashierDefaults { get; } = new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.SalesCheckout };
    public static IReadOnlySet<PosPermission> Defaults(UserRole role) => role == UserRole.Administrator ? PermissionClaimCatalog.EveryPermission : CashierDefaults;
    public static string RoleLabel(UserRole role) => role == UserRole.Administrator ? "Quản trị viên" : "Thu ngân";
    public static string ShiftLabel(WorkShift shift) => shift switch { WorkShift.Morning => "Ca sáng", WorkShift.Afternoon => "Ca chiều", _ => "Ca tối" };
    public static string CleanUsername(string value) => value.Trim().Normalize(NormalizationForm.FormKC);
    public static string NormalizeUsername(string value) => CleanUsername(value).ToUpperInvariant();
    public static string CleanRoleName(string value) => value.Trim().Normalize(NormalizationForm.FormKC);
    public static string NormalizeRoleName(string value) => CleanRoleName(value).ToUpperInvariant();
}

/// <summary>Danh tính trong bộ nhớ của một tiến trình; mở lại ứng dụng luôn yêu cầu đăng nhập.</summary>
public sealed class AuthSession(IUserStore users, IWorkSessionStore workSessions, IPasswordHasher passwords, ILoginThrottle? loginThrottle = null)
{
    public const long MaxOpeningCash = 999_999_999_999;
    public const string GenericLoginFailure = "Tên đăng nhập hoặc mật khẩu không đúng.";
    private readonly ILoginThrottle _loginThrottle = loginThrottle ?? new LocalLoginThrottle();
    public UserAccount? User { get; private set; }
    public WorkSession? WorkSession { get; private set; }
    public ClaimsPrincipal Principal { get; private set; } = new(new ClaimsIdentity());
    public string? RequestedPath { get; private set; }
    public bool IsAuthenticated => User is not null;
    public bool HasOpenShift => WorkSession is not null;
    public event Action? Changed;

    public async Task<bool> NeedsSetupAsync() => await users.CountAsync() == 0;

    public async Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password)
    {
        if (await users.CountAsync() != 0) return (false, "Thiết lập ban đầu đã hoàn tất.");
        var validation = ValidateCredentials(displayName, username, password);
        if (validation is not null) return (false, validation);
        var now = DateTimeOffset.Now;
        var account = new UserAccount(Guid.NewGuid().ToString("N"), AccessPolicy.CleanUsername(username), AccessPolicy.NormalizeUsername(username),
            displayName.Trim().Normalize(NormalizationForm.FormKC), AccessPolicy.AdministratorRoleId, "Quản trị viên", true,
            passwords.Hash(password), PermissionClaimCatalog.EveryPermission, new HashSet<PosPermission>(), new HashSet<PosPermission>(), true, now, now);
        return await users.TryCreateFirstAsync(account) ? (true, null) : (false, "Thiết lập ban đầu đã hoàn tất.");
    }

    public async Task<(bool Success, string? Error)> LoginAsync(string username, string password)
    {
        var validation = ValidateLoginInput(username, password);
        if (validation is not null) return (false, validation);
        var normalized = AccessPolicy.NormalizeUsername(username);
        if (_loginThrottle.GetState(normalized).IsLocked) return (false, GenericLoginFailure);
        var account = await users.FindByUsernameAsync(normalized);
        if (account is null || !account.IsActive || !account.RoleIsActive || !passwords.Verify(password, account.PasswordHash))
        {
            _loginThrottle.RecordFailure(normalized);
            return (false, GenericLoginFailure);
        }
        _loginThrottle.Reset(normalized);
        if (passwords.NeedsRehash(account.PasswordHash))
        {
            account = account with { PasswordHash = passwords.Hash(password), UpdatedAt = DateTimeOffset.Now };
            await users.SaveAsync(account);
        }
        SetIdentity(account);
        WorkSession = null;
        Changed?.Invoke();
        return (true, null);
    }

    public async Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash)
    {
        if (User is null) return (false, "Phiên đăng nhập đã hết hạn.");
        if (openingCash < 0) return (false, "Tiền mặt đầu ca không được nhỏ hơn 0 ₫.");
        if (openingCash > MaxOpeningCash) return (false, $"Tiền mặt đầu ca không được vượt quá {Money.Format(MaxOpeningCash)}.");
        if (WorkSession is not null) return (true, null);
        var now = DateTimeOffset.Now;
        WorkSession = new(Guid.NewGuid().ToString("N"), User.Id, User.DisplayName, User.RoleId, User.RoleName,
            DateOnly.FromDateTime(now.LocalDateTime), shift, openingCash, now);
        await workSessions.SaveAsync(WorkSession);
        Changed?.Invoke();
        return (true, null);
    }

    public bool HasPermission(PosPermission permission) => User?.IsActive == true && User.RoleIsActive &&
        Principal.HasClaim("permission", PermissionClaimCatalog.Key(permission));

    public void RememberRequestedPath(string path) { if (path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal)) RequestedPath = path; }
    public string TakeDestination() { var result = RequestedPath; RequestedPath = null; return string.IsNullOrWhiteSpace(result) ? HomePath : result; }
    public string HomePath => HasPermission(PosPermission.SalesAccess) ? "/" : HasPermission(PosPermission.ReportsOrders) ? "/orders" :
        HasPermission(PosPermission.ReportsHistory) ? "/history" : HasPermission(PosPermission.CatalogManage) ? "/menu-management" :
        HasPermission(PosPermission.SettingsManage) ? "/settings" : HasPermission(PosPermission.UsersManage) || HasPermission(PosPermission.RolesManage) ? "/users" : "/access-denied";

    public void Logout()
    {
        User = null; WorkSession = null; RequestedPath = null; Principal = new(new ClaimsIdentity()); Changed?.Invoke();
    }

    public async Task RefreshAsync()
    {
        if (User is null) return;
        var current = await users.FindByIdAsync(User.Id);
        if (current?.IsActive != true || !current.RoleIsActive) { Logout(); return; }
        // Quyền được snapshot tới lần đăng nhập sau; chỉ trạng thái tài khoản/vai trò được kiểm tra ngay.
        User = User with { IsActive = current.IsActive, RoleIsActive = current.RoleIsActive, RoleName = current.RoleName };
        Changed?.Invoke();
    }

    private void SetIdentity(UserAccount account)
    {
        User = account;
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id), new(ClaimTypes.Name, account.DisplayName),
            new("account_id", account.Id), new("role_id", account.RoleId), new("role_name", account.RoleName),
        };
        claims.AddRange(account.Permissions.Select(permission => new Claim("permission", PermissionClaimCatalog.Key(permission))));
        Principal = new(new ClaimsIdentity(claims, "LocalPassword", ClaimTypes.Name, "role_name"));
    }

    public static string? ValidateLoginInput(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username)) return "Vui lòng nhập tên đăng nhập.";
        if (AccessPolicy.CleanUsername(username).Length < 3) return "Tên đăng nhập phải có ít nhất 3 ký tự.";
        return string.IsNullOrWhiteSpace(password) ? "Vui lòng nhập mật khẩu." : null;
    }

    public static string? ValidateCredentials(string displayName, string username, string password)
    {
        if (string.IsNullOrWhiteSpace(displayName)) return "Vui lòng nhập tên hiển thị.";
        if (string.IsNullOrWhiteSpace(username) || AccessPolicy.CleanUsername(username).Length < 3) return "Tên đăng nhập phải có ít nhất 3 ký tự.";
        if (string.IsNullOrWhiteSpace(password)) return "Vui lòng nhập mật khẩu.";
        if (password.Length < 8) return "Mật khẩu phải có ít nhất 8 ký tự.";
        var normalized = password.Trim().Normalize(NormalizationForm.FormKC).ToUpperInvariant();
        string[] common = ["123456", "12345678", "123456789", "PASSWORD", "PASSWORD1", "QWERTY", "ADMIN", "ADMIN123", "MATKHAU", "MATKHAU123", "11111111", "00000000"];
        if (common.Contains(normalized) || normalized == AccessPolicy.NormalizeUsername(username) || normalized == displayName.Trim().Normalize(NormalizationForm.FormKC).ToUpperInvariant())
            return "Mật khẩu quá phổ biến hoặc dễ đoán. Vui lòng chọn mật khẩu mạnh hơn.";
        return null;
    }
}

public sealed class UserAdministration
{
    private readonly IUserStore users;
    private readonly IRoleStore? roles;
    private readonly IPasswordHasher passwords;
    private readonly AuthSession auth;

    public UserAdministration(IUserStore users, IRoleStore roles, IPasswordHasher passwords, AuthSession auth)
    { this.users = users; this.roles = roles; this.passwords = passwords; this.auth = auth; }

    public UserAdministration(IUserStore users, IPasswordHasher passwords, AuthSession auth)
    { this.users = users; this.passwords = passwords; this.auth = auth; }

    public Task<IReadOnlyList<UserAccount>> AllAsync() { EnsureAuthorized(); return users.AllAsync(); }
    public Task<IReadOnlyList<RoleRecord>> ActiveRolesAsync() { EnsureAuthorized(); return ActiveRolesCore(); }
    private async Task<IReadOnlyList<RoleRecord>> ActiveRolesCore() => roles is null ? [] : (await roles.AllAsync()).Where(x => x.IsActive).ToList();

    public async Task<AdministrationResult> SaveAsync(string? id, string displayName, string username, string? password,
        string roleId, IReadOnlySet<PosPermission> allows, IReadOnlySet<PosPermission> denies, bool active)
    {
        EnsureAuthorized();
        if (allows.Overlaps(denies)) return AdministrationResult.Fail("Một quyền không thể vừa được cho phép vừa bị từ chối.");
        if (allows.Concat(denies).Any(x => !PermissionClaimCatalog.IsKnown(x))) return AdministrationResult.Fail("Danh sách quyền chứa claim không được hỗ trợ.");
        var all = await users.AllAsync();
        var existing = id is null ? null : all.FirstOrDefault(x => x.Id == id);
        if (allows.Except(existing?.AllowedClaims ?? new HashSet<PosPermission>()).Except(auth.User!.Permissions).Any())
            return AdministrationResult.Fail("Bạn không thể cấp quyền mà mình không có.");
        var role = roles is null ? null : await roles.FindByIdAsync(roleId);
        if (role?.IsActive != true) return AdministrationResult.Fail("Vai trò không tồn tại hoặc đang bị vô hiệu hóa.");
        var normalized = AccessPolicy.NormalizeUsername(username);
        if (all.Any(x => x.NormalizedUsername == normalized && x.Id != id)) return AdministrationResult.Fail("Tên đăng nhập đã tồn tại.");
        var validation = AuthSession.ValidateCredentials(displayName, username, existing is null ? password ?? "" : string.IsNullOrEmpty(password) ? "unchanged-password" : password);
        if (validation is not null) return AdministrationResult.Fail(validation);
        var now = DateTimeOffset.Now;
        var account = new UserAccount(existing?.Id ?? Guid.NewGuid().ToString("N"), AccessPolicy.CleanUsername(username), normalized,
            displayName.Trim().Normalize(NormalizationForm.FormKC), role.Id, role.Name, role.IsActive,
            string.IsNullOrEmpty(password) ? existing!.PasswordHash : passwords.Hash(password), role.Claims,
            allows.ToHashSet(), denies.ToHashSet(), active, existing?.CreatedAt ?? now, now);
        var result = await users.SaveManagedAsync(account, auth.User!.Id, auth.User.Permissions);
        if (result.Success && account.Id == auth.User.Id) await auth.RefreshAsync();
        return result;
    }

    public async Task<AdministrationResult> SaveAsync(string? id, string displayName, string username, string? password,
        UserRole role, IReadOnlySet<PosPermission> permissions, bool active)
    {
        EnsureAuthorized();
        var all = await users.AllAsync();
        var normalized = AccessPolicy.NormalizeUsername(username);
        if (all.Any(x => x.NormalizedUsername == normalized && x.Id != id)) return AdministrationResult.Fail("Tên đăng nhập đã tồn tại.");
        var existing = id is null ? null : all.FirstOrDefault(x => x.Id == id);
        var validation = AuthSession.ValidateCredentials(displayName, username, existing is null ? password ?? "" : string.IsNullOrEmpty(password) ? "unchanged-password" : password);
        if (validation is not null) return AdministrationResult.Fail(validation);
        var now = DateTimeOffset.Now;
        var account = new UserAccount(existing?.Id ?? Guid.NewGuid().ToString("N"), AccessPolicy.CleanUsername(username), normalized,
            displayName.Trim().Normalize(NormalizationForm.FormKC), role,
            string.IsNullOrEmpty(password) ? existing!.PasswordHash : passwords.Hash(password), permissions, active, existing?.CreatedAt ?? now, now);
        return await users.SaveManagedAsync(account, auth.User!.Id, auth.User.Permissions);
    }

    private void EnsureAuthorized() { if (!auth.HasPermission(PosPermission.UsersManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý người dùng."); }
}

public sealed class RoleAdministration(IRoleStore roles, AuthSession auth)
{
    public Task<IReadOnlyList<RoleRecord>> AllAsync() { EnsureAuthorized(); return roles.AllAsync(); }
    public Task<int> AssignedAccountCountAsync(string roleId) { EnsureAuthorized(); return roles.AssignedAccountCountAsync(roleId); }

    public async Task<AdministrationResult> SaveAsync(string? id, string name, string description, bool active,
        IReadOnlySet<PosPermission> claims, bool confirmAccessReduction = false)
    {
        EnsureAuthorized();
        var clean = AccessPolicy.CleanRoleName(name);
        if (string.IsNullOrWhiteSpace(clean)) return AdministrationResult.Fail("Vui lòng nhập tên vai trò.");
        if (claims.Any(x => !PermissionClaimCatalog.IsKnown(x))) return AdministrationResult.Fail("Danh sách quyền chứa claim không được hỗ trợ.");
        var existing = id is null ? null : await roles.FindByIdAsync(id);
        if (claims.Except(existing?.Claims ?? new HashSet<PosPermission>()).Except(auth.User!.Permissions).Any())
            return AdministrationResult.Fail("Bạn không thể cấp quyền mà mình không có.");
        var now = DateTimeOffset.Now;
        var role = new RoleRecord(existing?.Id ?? Guid.NewGuid().ToString("N"), clean, AccessPolicy.NormalizeRoleName(clean),
            description.Trim().Normalize(NormalizationForm.FormKC), active, claims.ToHashSet(), existing?.CreatedAt ?? now, now);
        return await roles.SaveManagedAsync(role, auth.User!.Id, auth.User.Permissions, confirmAccessReduction);
    }

    public Task<AdministrationResult> DeleteAsync(string roleId)
    {
        EnsureAuthorized();
        return roles.DeleteManagedAsync(roleId, auth.User!.Id, auth.User.Permissions);
    }

    private void EnsureAuthorized() { if (!auth.HasPermission(PosPermission.RolesManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý vai trò."); }
}
