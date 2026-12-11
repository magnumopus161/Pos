using System.Collections.Immutable;
using System.Text;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record UserAccountRow(
    string Id,
    string DisplayName,
    string Username,
    string RoleId,
    string RoleName,
    bool IsActive,
    string StatusLabel,
    string Initials,
    UserAccount Account);

public sealed partial record UserRoleRow(
    string Id,
    string Name,
    string Description,
    bool IsActive,
    string StatusLabel,
    int ClaimCount,
    int AssignedAccountCount,
    RoleRecord Role);

public sealed partial record RoleChoiceItem(string Id, string Name);

public sealed partial record UserSaveValidationResult(
    bool Success,
    string DisplayNameError,
    string UsernameError,
    string PasswordError,
    string ConfirmPasswordError,
    string RoleError,
    string FormError);

public sealed partial record RoleSaveValidationResult(
    bool Success,
    bool RequiresConfirmReduction,
    string NameError,
    string DescriptionError,
    string ClaimsError,
    string FormError);

[ReactiveBindable]
public sealed partial class UserManagementModel
{
    public const int TabAccounts = 0;
    public const int TabRoles = 1;

    private readonly IUserAdministration _users;
    private readonly IRoleAdministration _roles;
    private readonly IPosSession _auth;

    private IReadOnlyList<UserAccount> _rawUsers = [];
    private IReadOnlyList<RoleRecord> _rawRoles = [];
    private readonly Dictionary<string, int> _accountCounts = new(StringComparer.Ordinal);
    private string _roleSearch = string.Empty;
    private int _activeTab;

    public UserManagementModel(IUserAdministration users, IRoleAdministration roles, IPosSession auth)
    {
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _roles = roles ?? throw new ArgumentNullException(nameof(roles));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _activeTab = _auth.HasPermission(PosPermission.UsersManage) ? TabAccounts : TabRoles;
    }

    public IState<int> ActiveTab => State.Value(this, () => _activeTab);
    public IState<bool> ShowAccountsTab => State.Value(this, () => _activeTab == TabAccounts);
    public IState<bool> ShowRolesTab => State.Value(this, () => _activeTab == TabRoles);
    public IState<bool> CanManageUsers => State.Value(this, () => _auth.HasPermission(PosPermission.UsersManage));
    public IState<bool> CanManageRoles => State.Value(this, () => _auth.HasPermission(PosPermission.RolesManage));
    public IState<string> RoleSearchQuery => State.Value(this, () => string.Empty);

    public IState<bool> IsLoading => State.Value(this, () => true);
    public IState<string> ErrorMessage => State.Value(this, () => string.Empty);
    public IState<string> StatusMessage => State.Value(this, () => string.Empty);

    [Value]
    public IState<IImmutableList<UserAccountRow>> Users => State.Value(this, () => (IImmutableList<UserAccountRow>)ImmutableList<UserAccountRow>.Empty);

    [Value]
    public IState<IImmutableList<UserRoleRow>> Roles => State.Value(this, () => (IImmutableList<UserRoleRow>)ImmutableList<UserRoleRow>.Empty);

    [Value]
    public IState<IImmutableList<RoleChoiceItem>> ActiveRoleChoices => State.Value(this, () => (IImmutableList<RoleChoiceItem>)ImmutableList<RoleChoiceItem>.Empty);

    public ValueTask InitializeAsync(CancellationToken ct = default) => ReloadAsync(ct);

    public async ValueTask ReloadAsync(CancellationToken ct = default)
    {
        await IsLoading.SetAsync(true, ct);
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var canUsers = _auth.HasPermission(PosPermission.UsersManage);
            var canRoles = _auth.HasPermission(PosPermission.RolesManage);
            await CanManageUsers.SetAsync(canUsers, ct);
            await CanManageRoles.SetAsync(canRoles, ct);

            if (canUsers)
            {
                _rawUsers = await _users.AllAsync();
                _rawRoles = canRoles ? await _roles.AllAsync() : await _users.ActiveRolesAsync();
            }
            else if (canRoles)
            {
                _rawRoles = await _roles.AllAsync();
            }

            _accountCounts.Clear();
            if (canRoles)
            {
                foreach (var role in _rawRoles)
                    _accountCounts[role.Id] = await _roles.AssignedAccountCountAsync(role.Id);
            }

            await PublishProjectionAsync(ct);
        }
        catch (Exception ex)
        {
            await ErrorMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await IsLoading.SetAsync(false, ct);
        }
    }

    public async ValueTask SelectTabAsync(int tabIndex, CancellationToken ct = default)
    {
        _activeTab = tabIndex == TabRoles ? TabRoles : TabAccounts;
        if (_activeTab == TabAccounts && !_auth.HasPermission(PosPermission.UsersManage))
            _activeTab = TabRoles;
        if (_activeTab == TabRoles && !_auth.HasPermission(PosPermission.RolesManage))
            _activeTab = TabAccounts;

        await ActiveTab.SetAsync(_activeTab, ct);
        await ShowAccountsTab.SetAsync(_activeTab == TabAccounts, ct);
        await ShowRolesTab.SetAsync(_activeTab == TabRoles, ct);
    }

    public async ValueTask SetRoleSearchQueryAsync(string query, CancellationToken ct = default)
    {
        _roleSearch = query;
        await RoleSearchQuery.UpdateAsync(_ => _roleSearch, ct);
        await PublishProjectionAsync(ct);
    }

    public int GetAssignedAccountCount(string? roleId)
        => roleId is not null && _accountCounts.TryGetValue(roleId, out var count) ? count : 0;

    public bool HasCurrentPermission(PosPermission permission)
        => _auth.HasPermission(permission);

    public IReadOnlyList<IGrouping<string, PermissionClaimCatalog.Definition>> GetPermissionGroups()
        => PermissionClaimCatalog.All.GroupBy(d => d.Group).ToList();

    public async ValueTask<UserSaveValidationResult> SaveUserAsync(
        string editingUserId,
        string displayName,
        string username,
        string password,
        string passwordConfirm,
        string roleId,
        bool isActive,
        CancellationToken ct = default)
    {
        var displayNameErr = string.Empty;
        var usernameErr = string.Empty;
        var passwordErr = string.Empty;
        var confirmErr = string.Empty;
        var roleErr = string.Empty;

        if (string.IsNullOrWhiteSpace(displayName))
            displayNameErr = "Vui lòng nhập tên hiển thị.";
        else if (displayName.Trim().Normalize(NormalizationForm.FormKC).Length > AccessPolicy.MaxDisplayNameLength)
            displayNameErr = $"Tên hiển thị không được vượt quá {AccessPolicy.MaxDisplayNameLength} ký tự.";

        var cleanUsername = AccessPolicy.CleanUsername(username);
        if (string.IsNullOrWhiteSpace(cleanUsername) || cleanUsername.Length < 3)
            usernameErr = "Tên đăng nhập phải có ít nhất 3 ký tự.";
        else if (cleanUsername.Length > AccessPolicy.MaxUsernameLength)
            usernameErr = $"Tên đăng nhập không được vượt quá {AccessPolicy.MaxUsernameLength} ký tự.";

        var creating = string.IsNullOrWhiteSpace(editingUserId);
        if (creating && string.IsNullOrWhiteSpace(password))
            passwordErr = "Vui lòng nhập mật khẩu.";

        if (string.IsNullOrWhiteSpace(roleId))
            roleErr = "Vui lòng chọn vai trò.";

        if (!string.IsNullOrEmpty(displayNameErr) || !string.IsNullOrEmpty(usernameErr) ||
            !string.IsNullOrEmpty(passwordErr) || !string.IsNullOrEmpty(roleErr))
        {
            return new UserSaveValidationResult(false, displayNameErr, usernameErr, passwordErr, confirmErr, roleErr, string.Empty);
        }

        if (!string.Equals(password, passwordConfirm, StringComparison.Ordinal))
        {
            confirmErr = "Mật khẩu nhập lại không khớp.";
            return new UserSaveValidationResult(false, displayNameErr, usernameErr, passwordErr, confirmErr, roleErr, string.Empty);
        }

        var result = await _users.SaveAsync(
            creating ? null : editingUserId,
            displayName,
            username,
            string.IsNullOrEmpty(password) ? null : password,
            roleId,
            isActive);

        if (!result.Success)
        {
            var err = result.Error ?? "Không lưu được tài khoản.";
            if (err.Contains("tên hiển thị", StringComparison.OrdinalIgnoreCase)) displayNameErr = err;
            else if (err.Contains("tên đăng nhập", StringComparison.OrdinalIgnoreCase)) usernameErr = err;
            else if (err.Contains("mật khẩu", StringComparison.OrdinalIgnoreCase)) passwordErr = err;
            else if (err.Contains("vai trò", StringComparison.OrdinalIgnoreCase)) roleErr = err;
            else return new UserSaveValidationResult(false, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, err);

            return new UserSaveValidationResult(false, displayNameErr, usernameErr, passwordErr, confirmErr, roleErr, string.Empty);
        }

        await ReloadAsync(ct);
        await StatusMessage.UpdateAsync(_ => creating ? "Đã thêm tài khoản." : "Đã cập nhật tài khoản.", ct);
        return new UserSaveValidationResult(true, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
    }

    public async ValueTask<RoleSaveValidationResult> SaveRoleAsync(
        string editingRoleId,
        string name,
        string description,
        bool isActive,
        IReadOnlySet<PosPermission> claims,
        bool confirmReduction,
        CancellationToken ct = default)
    {
        var nameErr = string.Empty;
        var descErr = string.Empty;
        var claimsErr = string.Empty;

        var cleanName = AccessPolicy.CleanRoleName(name);
        if (string.IsNullOrWhiteSpace(cleanName))
            nameErr = "Vui lòng nhập tên vai trò.";
        else if (cleanName.Length > AccessPolicy.MaxRoleNameLength)
            nameErr = $"Tên vai trò không được vượt quá {AccessPolicy.MaxRoleNameLength} ký tự.";

        if (description.Trim().Normalize(NormalizationForm.FormKC).Length > AccessPolicy.MaxRoleDescriptionLength)
            descErr = $"Mô tả vai trò không được vượt quá {AccessPolicy.MaxRoleDescriptionLength} ký tự.";

        if (claims.Count == 0)
            claimsErr = "Vui lòng chọn ít nhất một quyền cho vai trò.";

        if (!string.IsNullOrEmpty(nameErr) || !string.IsNullOrEmpty(descErr) || !string.IsNullOrEmpty(claimsErr))
            return new RoleSaveValidationResult(false, false, nameErr, descErr, claimsErr, string.Empty);

        var creating = string.IsNullOrWhiteSpace(editingRoleId);
        var result = await _roles.SaveAsync(creating ? null : editingRoleId, name, description, isActive, claims, confirmReduction);
        if (!result.Success)
        {
            var err = result.Error ?? "Không lưu được vai trò.";
            var requiresConfirm = err.StartsWith("Thay đổi ảnh hưởng", StringComparison.Ordinal);
            if (err.Contains("tên vai trò", StringComparison.OrdinalIgnoreCase)) nameErr = err;
            else if (err.Contains("mô tả vai trò", StringComparison.OrdinalIgnoreCase)) descErr = err;
            else if (err.Contains("ít nhất một quyền", StringComparison.OrdinalIgnoreCase)) claimsErr = err;
            else return new RoleSaveValidationResult(false, requiresConfirm, string.Empty, string.Empty, string.Empty, err);

            return new RoleSaveValidationResult(false, requiresConfirm, nameErr, descErr, claimsErr, string.Empty);
        }

        await ReloadAsync(ct);
        await StatusMessage.UpdateAsync(_ => creating ? "Đã thêm vai trò." : "Đã cập nhật vai trò.", ct);
        return new RoleSaveValidationResult(true, false, string.Empty, string.Empty, string.Empty, string.Empty);
    }

    public async ValueTask DeleteRoleAsync(string roleId, CancellationToken ct = default)
    {
        await ErrorMessage.UpdateAsync(_ => string.Empty, ct);
        await StatusMessage.UpdateAsync(_ => string.Empty, ct);
        var result = await _roles.DeleteAsync(roleId);
        if (!result.Success)
        {
            await ErrorMessage.UpdateAsync(_ => result.Error ?? "Không thể xóa vai trò.", ct);
            return;
        }
        await ReloadAsync(ct);
        await StatusMessage.UpdateAsync(_ => "Đã xóa vai trò.", ct);
    }

    private async ValueTask PublishProjectionAsync(CancellationToken ct)
    {
        var userRows = _rawUsers.Select(u => new UserAccountRow(
            u.Id,
            u.DisplayName,
            u.Username,
            u.RoleId,
            u.RoleName,
            u.IsActive,
            u.IsActive ? "Hoạt động" : "Tạm khóa",
            Initials(u.DisplayName),
            u)).ToImmutableList();

        var roleRows = _rawRoles
            .Where(r => string.IsNullOrWhiteSpace(_roleSearch) || $"{r.Name} {r.Description}".Contains(_roleSearch.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .Select(r => new UserRoleRow(
                r.Id,
                r.Name,
                r.Description,
                r.IsActive,
                r.IsActive ? "Đang dùng" : "Tạm tắt",
                r.Claims.Count,
                GetAssignedAccountCount(r.Id),
                r))
            .ToImmutableList();

        var activeRoleChoices = _rawRoles
            .Where(r => r.IsActive)
            .Select(r => new RoleChoiceItem(r.Id, r.Name))
            .ToImmutableList();

        await Users.UpdateAsync(_ => userRows, ct);
        await Roles.UpdateAsync(_ => roleRows, ct);
        await ActiveRoleChoices.UpdateAsync(_ => activeRoleChoices, ct);
    }

    private static string Initials(string value)
        => string.Concat(value.Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeLast(2).Select(x => char.ToUpperInvariant(x[0])));
}
