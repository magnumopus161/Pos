using System.Security.Cryptography;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("users")]
internal sealed class UserRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Username { get; set; } = "";
    [Indexed(Unique = true)] public string NormalizedUsername { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int Role { get; set; } // legacy migration source only
    [Indexed] public string RoleId { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Permissions { get; set; } = ""; // legacy migration source only
    [Indexed] public bool IsActive { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("roles")]
internal sealed class RoleRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string NormalizedName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    [Indexed] public bool IsActive { get; set; }
    public string CreatedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("role_claims")]
internal sealed class RoleClaimRow
{
    [PrimaryKey, AutoIncrement] public int Key { get; set; }
    [Indexed("IX_role_claim", 1, Unique = true)] public string RoleId { get; set; } = "";
    [Indexed("IX_role_claim", 2, Unique = true)] public string ClaimKey { get; set; } = "";
}

[Table("user_claim_overrides")]
internal sealed class UserClaimOverrideRow
{
    [PrimaryKey, AutoIncrement] public int Key { get; set; }
    [Indexed("IX_user_claim", 1, Unique = true)] public string UserId { get; set; } = "";
    [Indexed("IX_user_claim", 2, Unique = true)] public string ClaimKey { get; set; } = "";
    public int Effect { get; set; }
}

[Table("work_sessions")]
internal sealed class WorkSessionRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string UserId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int Role { get; set; } // legacy
    public string RoleId { get; set; } = "";
    public string RoleName { get; set; } = "";
    [Indexed] public string BusinessDate { get; set; } = "";
    [Indexed] public int Shift { get; set; }
    public long OpeningCash { get; set; }
    public string OpenedAt { get; set; } = "";
}

public sealed class SqliteUserStore(string databasePath) : IUserStore, IRoleStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private readonly SemaphoreSlim _initializing = new(1, 1);
    private bool _ready;

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _initializing.WaitAsync();
        try
        {
            if (_ready) return;
            await _db.ExecuteAsync("PRAGMA foreign_keys = ON");
            await _db.CreateTableAsync<UserRow>();
            await _db.CreateTableAsync<RoleRow>();
            await _db.CreateTableAsync<RoleClaimRow>();
            await _db.CreateTableAsync<UserClaimOverrideRow>();
            await MigrateLegacyAsync();
            _ready = true;
        }
        finally { _initializing.Release(); }
    }

    private async Task MigrateLegacyAsync()
    {
        await _db.RunInTransactionAsync(connection =>
        {
            var users = connection.Table<UserRow>().ToList();
            if (users.Count == 0) return;
            EnsureSeedRoles(connection);
            foreach (var user in users.Where(x => string.IsNullOrWhiteSpace(x.RoleId)))
            {
                var administrator = user.Role == 1;
                user.RoleId = administrator ? AccessPolicy.AdministratorRoleId : AccessPolicy.CashierRoleId;
                connection.Update(user);
                var defaults = administrator ? PermissionClaimCatalog.EveryPermission : AccessPolicy.CashierDefaults;
                var legacy = ParseLegacyPermissions(user.Permissions);
                if (administrator && Enum.GetValues<PosPermission>().Where(x => x != PosPermission.RolesManage).All(legacy.Contains))
                    legacy.Add(PosPermission.RolesManage);
                foreach (var permission in legacy.Except(defaults)) InsertOverride(connection, user.Id, permission, ClaimOverrideEffect.Allow);
                foreach (var permission in defaults.Except(legacy)) InsertOverride(connection, user.Id, permission, ClaimOverrideEffect.Deny);
            }
            if (users.Count > 0 && !HasFullAdministrator(connection))
                throw new InvalidOperationException("Di chuyển quyền thất bại: hệ thống không còn quản trị viên đầy đủ.");
        });
    }

    public async Task<int> CountAsync() { await ReadyAsync(); return await _db.Table<UserRow>().CountAsync(); }

    public async Task<IReadOnlyList<UserAccount>> AllAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<UserRow>().OrderBy(x => x.DisplayName).ToListAsync();
        var result = new List<UserAccount>();
        foreach (var row in rows) result.Add(await HydrateAsync(row));
        return result;
    }

    public async Task<UserAccount?> FindByUsernameAsync(string normalizedUsername)
    {
        await ReadyAsync();
        var row = await _db.Table<UserRow>().FirstOrDefaultAsync(x => x.NormalizedUsername == normalizedUsername);
        return row is null ? null : await HydrateAsync(row);
    }

    async Task<UserAccount?> IUserStore.FindByIdAsync(string id)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<UserRow>(id);
        return row is null ? null : await HydrateAsync(row);
    }

    public async Task<bool> TryCreateFirstAsync(UserAccount user)
    {
        await ReadyAsync();
        var created = false;
        await _db.RunInTransactionAsync(connection =>
        {
            if (connection.Table<UserRow>().Count() != 0) return;
            EnsureSeedRoles(connection);
            connection.Insert(ToRow(user));
            created = true;
        });
        return created;
    }

    public async Task SaveAsync(UserAccount user)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection => PersistUser(connection, user));
    }

    public async Task<AdministrationResult> SaveManagedAsync(UserAccount user, string actorId, IReadOnlySet<PosPermission> actorClaims)
    {
        await ReadyAsync();
        AdministrationResult result = AdministrationResult.Ok();
        try
        {
            await _db.RunInTransactionAsync(connection =>
            {
                if (!actorClaims.Contains(PosPermission.UsersManage)) { result = AdministrationResult.Fail("Tài khoản không có quyền quản lý người dùng."); return; }
                var role = connection.Find<RoleRow>(user.RoleId);
                if (role?.IsActive != true) { result = AdministrationResult.Fail("Vai trò không tồn tại hoặc đang bị vô hiệu hóa."); return; }
                if (connection.Table<UserRow>().Any(x => x.NormalizedUsername == user.NormalizedUsername && x.Id != user.Id))
                { result = AdministrationResult.Fail("Tên đăng nhập đã tồn tại."); return; }
                var effective = Effective(connection, user);
                if (user.Id == actorId && (!user.IsActive || !effective.Contains(PosPermission.UsersManage) || !effective.Contains(PosPermission.RolesManage)))
                { result = AdministrationResult.Fail("Không thể tự vô hiệu hóa hoặc gỡ quyền quản trị của tài khoản đang đăng nhập."); return; }
                PersistUser(connection, user);
                if (!HasFullAdministrator(connection))
                { result = AdministrationResult.Fail("Hệ thống phải luôn còn ít nhất một quản trị viên đầy đủ."); throw new RollbackMutationException(); }
            });
        }
        catch (RollbackMutationException) { }
        return result;
    }

    async Task<IReadOnlyList<RoleRecord>> IRoleStore.AllAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<RoleRow>().OrderBy(x => x.Name).ToListAsync();
        var result = new List<RoleRecord>();
        foreach (var row in rows) result.Add(await HydrateRoleAsync(row));
        return result;
    }

    async Task<RoleRecord?> IRoleStore.FindByIdAsync(string id)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<RoleRow>(id);
        return row is null ? null : await HydrateRoleAsync(row);
    }

    public async Task<int> AssignedAccountCountAsync(string roleId)
    { await ReadyAsync(); return await _db.Table<UserRow>().CountAsync(x => x.RoleId == roleId); }

    public async Task<AdministrationResult> SaveManagedAsync(RoleRecord role, string actorId, IReadOnlySet<PosPermission> actorClaims, bool confirmAccessReduction)
    {
        await ReadyAsync();
        AdministrationResult result = AdministrationResult.Ok();
        try
        {
            await _db.RunInTransactionAsync(connection =>
            {
                if (!actorClaims.Contains(PosPermission.RolesManage)) { result = AdministrationResult.Fail("Tài khoản không có quyền quản lý vai trò."); return; }
                if (connection.Table<RoleRow>().Any(x => x.NormalizedName == role.NormalizedName && x.Id != role.Id))
                { result = AdministrationResult.Fail("Tên vai trò đã tồn tại."); return; }
                var existingClaims = ClaimsFor(connection, role.Id);
                var assigned = connection.Table<UserRow>().Count(x => x.RoleId == role.Id);
                var removesAccess = !role.IsActive || existingClaims.Except(role.Claims).Any();
                if (assigned > 0 && removesAccess && !confirmAccessReduction)
                { result = AdministrationResult.Fail($"Thay đổi ảnh hưởng {assigned} tài khoản. Vui lòng xác nhận trước khi lưu."); return; }
                connection.InsertOrReplace(ToRow(role));
                connection.Execute("DELETE FROM role_claims WHERE RoleId = ?", role.Id);
                foreach (var permission in role.Claims.Where(PermissionClaimCatalog.IsKnown))
                    connection.Insert(new RoleClaimRow { RoleId = role.Id, ClaimKey = PermissionClaimCatalog.Key(permission) });
                var actor = connection.Find<UserRow>(actorId);
                if (actor is null || !Effective(connection, actor).Contains(PosPermission.UsersManage) || !Effective(connection, actor).Contains(PosPermission.RolesManage))
                { result = AdministrationResult.Fail("Không thể gỡ quyền quản trị của tài khoản đang đăng nhập."); throw new RollbackMutationException(); }
                if (!HasFullAdministrator(connection))
                { result = AdministrationResult.Fail("Hệ thống phải luôn còn ít nhất một quản trị viên đầy đủ."); throw new RollbackMutationException(); }
            });
        }
        catch (RollbackMutationException) { }
        return result;
    }

    public async Task<AdministrationResult> DeleteManagedAsync(string roleId, string actorId, IReadOnlySet<PosPermission> actorClaims)
    {
        await ReadyAsync();
        AdministrationResult result = AdministrationResult.Ok();
        await _db.RunInTransactionAsync(connection =>
        {
            if (!actorClaims.Contains(PosPermission.RolesManage)) { result = AdministrationResult.Fail("Tài khoản không có quyền quản lý vai trò."); return; }
            if (connection.Table<UserRow>().Any(x => x.RoleId == roleId)) { result = AdministrationResult.Fail("Không thể xóa vai trò đang được tài khoản sử dụng."); return; }
            var hasWorkSessions = connection.GetTableInfo("work_sessions").Count > 0 &&
                connection.ExecuteScalar<int>("SELECT COUNT(*) FROM work_sessions WHERE RoleId = ?", roleId) > 0;
            var hasOrders = connection.GetTableInfo("orders").Any(x => x.Name == "RoleId") &&
                connection.ExecuteScalar<int>("SELECT COUNT(*) FROM orders WHERE RoleId = ?", roleId) > 0;
            if (hasWorkSessions || hasOrders) { result = AdministrationResult.Fail("Không thể xóa vai trò đã được dùng trong dữ liệu kiểm toán."); return; }
            if (connection.Delete<RoleRow>(roleId) == 0) { result = AdministrationResult.Fail("Vai trò không tồn tại."); return; }
            connection.Execute("DELETE FROM role_claims WHERE RoleId = ?", roleId);
        });
        return result;
    }

    private async Task<UserAccount> HydrateAsync(UserRow row)
    {
        var role = await _db.FindAsync<RoleRow>(row.RoleId);
        var roleClaims = role is null ? new HashSet<PosPermission>() : await ClaimsForAsync(role.Id);
        var overrides = await _db.Table<UserClaimOverrideRow>().Where(x => x.UserId == row.Id).ToListAsync();
        var allows = ParseOverrides(overrides, ClaimOverrideEffect.Allow);
        var denies = ParseOverrides(overrides, ClaimOverrideEffect.Deny);
        return new(row.Id, row.Username, row.NormalizedUsername, row.DisplayName, row.RoleId,
            role?.Name ?? "Vai trò không tồn tại", role?.IsActive == true, row.PasswordHash, roleClaims, allows, denies,
            row.IsActive, ParseDate(row.CreatedAt), ParseDate(row.UpdatedAt));
    }

    private async Task<RoleRecord> HydrateRoleAsync(RoleRow row) => new(row.Id, row.Name, row.NormalizedName, row.Description,
        row.IsActive, await ClaimsForAsync(row.Id), ParseDate(row.CreatedAt), ParseDate(row.UpdatedAt));

    private async Task<HashSet<PosPermission>> ClaimsForAsync(string roleId)
    {
        var rows = await _db.Table<RoleClaimRow>().Where(x => x.RoleId == roleId).ToListAsync();
        return ParseClaims(rows.Select(x => x.ClaimKey));
    }

    private static void EnsureSeedRoles(SQLiteConnection connection)
    {
        var now = DateTimeOffset.Now.ToString("O");
        if (connection.Find<RoleRow>(AccessPolicy.CashierRoleId) is null)
        {
            connection.Insert(new RoleRow { Id = AccessPolicy.CashierRoleId, Name = "Thu ngân", NormalizedName = AccessPolicy.NormalizeRoleName("Thu ngân"), Description = "Bán hàng và thanh toán tại quầy.", IsActive = true, CreatedAt = now, UpdatedAt = now });
            foreach (var p in AccessPolicy.CashierDefaults) connection.Insert(new RoleClaimRow { RoleId = AccessPolicy.CashierRoleId, ClaimKey = PermissionClaimCatalog.Key(p) });
        }
        if (connection.Find<RoleRow>(AccessPolicy.AdministratorRoleId) is null)
        {
            connection.Insert(new RoleRow { Id = AccessPolicy.AdministratorRoleId, Name = "Quản trị viên", NormalizedName = AccessPolicy.NormalizeRoleName("Quản trị viên"), Description = "Toàn quyền quản trị hệ thống.", IsActive = true, CreatedAt = now, UpdatedAt = now });
            foreach (var p in PermissionClaimCatalog.EveryPermission) connection.Insert(new RoleClaimRow { RoleId = AccessPolicy.AdministratorRoleId, ClaimKey = PermissionClaimCatalog.Key(p) });
        }
    }

    private static void PersistUser(SQLiteConnection connection, UserAccount user)
    {
        connection.InsertOrReplace(ToRow(user));
        connection.Execute("DELETE FROM user_claim_overrides WHERE UserId = ?", user.Id);
        foreach (var permission in user.AllowedClaims) InsertOverride(connection, user.Id, permission, ClaimOverrideEffect.Allow);
        foreach (var permission in user.DeniedClaims) InsertOverride(connection, user.Id, permission, ClaimOverrideEffect.Deny);
    }

    private static void InsertOverride(SQLiteConnection connection, string userId, PosPermission permission, ClaimOverrideEffect effect)
    {
        if (PermissionClaimCatalog.IsKnown(permission))
            connection.Execute("INSERT OR REPLACE INTO user_claim_overrides (UserId, ClaimKey, Effect) VALUES (?, ?, ?)",
                userId, PermissionClaimCatalog.Key(permission), (int)effect);
    }

    private static bool HasFullAdministrator(SQLiteConnection connection) => connection.Table<UserRow>().ToList()
        .Any(user => user.IsActive && Effective(connection, user).SetEquals(PermissionClaimCatalog.EveryPermission));

    private static HashSet<PosPermission> Effective(SQLiteConnection connection, UserRow user)
    {
        var role = connection.Find<RoleRow>(user.RoleId);
        if (role?.IsActive != true) return [];
        var result = ClaimsFor(connection, role.Id);
        var overrides = connection.Table<UserClaimOverrideRow>().Where(x => x.UserId == user.Id).ToList();
        result.UnionWith(ParseOverrides(overrides, ClaimOverrideEffect.Allow));
        result.ExceptWith(ParseOverrides(overrides, ClaimOverrideEffect.Deny));
        return result;
    }

    private static HashSet<PosPermission> Effective(SQLiteConnection connection, UserAccount user)
    {
        var role = connection.Find<RoleRow>(user.RoleId);
        if (role?.IsActive != true) return [];
        var result = ClaimsFor(connection, role.Id);
        result.UnionWith(user.AllowedClaims); result.ExceptWith(user.DeniedClaims); return result;
    }

    private static HashSet<PosPermission> ClaimsFor(SQLiteConnection connection, string roleId) =>
        ParseClaims(connection.Table<RoleClaimRow>().Where(x => x.RoleId == roleId).ToList().Select(x => x.ClaimKey));
    private static HashSet<PosPermission> ParseClaims(IEnumerable<string> keys) => keys.Select(key => PermissionClaimCatalog.TryParse(key, out var value) ? (PosPermission?)value : null).Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();
    private static HashSet<PosPermission> ParseOverrides(IEnumerable<UserClaimOverrideRow> rows, ClaimOverrideEffect effect) => ParseClaims(rows.Where(x => x.Effect == (int)effect).Select(x => x.ClaimKey));
    private static HashSet<PosPermission> ParseLegacyPermissions(string value) => value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(x => Enum.TryParse<PosPermission>(x, out var p) ? (PosPermission?)p : null).Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();
    private static DateTimeOffset ParseDate(string value) => DateTimeOffset.TryParse(value, out var result) ? result : DateTimeOffset.Now;
    private static UserRow ToRow(UserAccount user) => new() { Id = user.Id, Username = user.Username, NormalizedUsername = user.NormalizedUsername, DisplayName = user.DisplayName, RoleId = user.RoleId, PasswordHash = user.PasswordHash, IsActive = user.IsActive, CreatedAt = user.CreatedAt.ToString("O"), UpdatedAt = user.UpdatedAt.ToString("O") };
    private static RoleRow ToRow(RoleRecord role) => new() { Id = role.Id, Name = role.Name, NormalizedName = role.NormalizedName, Description = role.Description, IsActive = role.IsActive, CreatedAt = role.CreatedAt.ToString("O"), UpdatedAt = role.UpdatedAt.ToString("O") };
    private sealed class RollbackMutationException : Exception;
}

public sealed class SqliteWorkSessionStore(string databasePath) : IWorkSessionStore, IWorkSessionReportStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;
    private async Task ReadyAsync() { if (_ready) return; await _db.CreateTableAsync<WorkSessionRow>(); _ready = true; }
    public async Task SaveAsync(WorkSession session)
    {
        await ReadyAsync();
        await _db.InsertAsync(new WorkSessionRow { Id = session.Id, UserId = session.UserId, DisplayName = session.DisplayName,
            RoleId = session.RoleId, RoleName = session.RoleName, BusinessDate = session.BusinessDate.ToString("yyyy-MM-dd"), Shift = (int)session.Shift,
            OpeningCash = session.OpeningCash, OpenedAt = session.OpenedAt.ToString("O") });
    }
    public async Task<IReadOnlyList<WorkSessionReport>> ByBusinessDateAsync(DateOnly businessDate)
    {
        await ReadyAsync();
        var key = businessDate.ToString("yyyy-MM-dd");
        var rows = await _db.Table<WorkSessionRow>().Where(x => x.BusinessDate == key).OrderBy(x => x.OpenedAt).ToListAsync();
        return [.. rows.Select(x => new WorkSessionReport(x.Id, x.UserId, x.DisplayName, x.RoleId,
            string.IsNullOrWhiteSpace(x.RoleName) ? "Dữ liệu cũ" : x.RoleName,
            DateOnly.ParseExact(x.BusinessDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            Enum.IsDefined(typeof(WorkShift), x.Shift) ? (WorkShift)x.Shift : WorkShift.Morning, x.OpeningCash, DateTimeOffset.Parse(x.OpenedAt)))];
    }
}

public sealed class Pbkdf2PasswordHasher : IPasswordHasher
{
    private const string Algorithm = "pbkdf2-sha256"; private const int Iterations = 210_000; private const int SaltSize = 16; private const int HashSize = 32;
    public string Hash(string password) { var salt = RandomNumberGenerator.GetBytes(SaltSize); var hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashSize); return $"{Algorithm}${Iterations}${Convert.ToBase64String(salt)}${Convert.ToBase64String(hash)}"; }
    public bool Verify(string password, string encodedHash)
    {
        try { var p = encodedHash.Split('$'); if (p.Length != 4 || p[0] != Algorithm || !int.TryParse(p[1], out var iterations)) return false; var expected = Convert.FromBase64String(p[3]); return CryptographicOperations.FixedTimeEquals(Rfc2898DeriveBytes.Pbkdf2(password, Convert.FromBase64String(p[2]), iterations, HashAlgorithmName.SHA256, expected.Length), expected); }
        catch (FormatException) { return false; }
    }
    public bool NeedsRehash(string encodedHash) { var p = encodedHash.Split('$'); return p.Length != 4 || p[0] != Algorithm || !int.TryParse(p[1], out var i) || i != Iterations; }
}
