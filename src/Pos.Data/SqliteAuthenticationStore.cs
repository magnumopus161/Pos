using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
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

[Table("authentication_migrations")]
internal sealed class AuthenticationMigrationRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string AppliedAt { get; set; } = "";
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
    [Indexed] public string ShiftTemplateId { get; set; } = "";
    [Indexed] public string ShiftCode { get; set; } = "";
    public string ShiftName { get; set; } = "";
    public string ShiftStartsAt { get; set; } = "";
    public string ShiftEndsAt { get; set; } = "";
    public long OpeningCash { get; set; }
    public string OpenedAt { get; set; } = "";
    public int Status { get; set; }
    public string? ClosedAt { get; set; }
    public string ClosedByUserId { get; set; } = "";
}

[Table("close_shift_reports")]
internal sealed class CloseShiftReportRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed(Unique = true)] public string WorkSessionId { get; set; } = "";
    [Indexed] public string BusinessDate { get; set; } = "";
    public int Shift { get; set; }
    public string ShiftTemplateId { get; set; } = "";
    public string ShiftCode { get; set; } = "";
    public string ShiftName { get; set; } = "";
    public string ShiftStartsAt { get; set; } = "";
    public string ShiftEndsAt { get; set; } = "";
    public string CashierId { get; set; } = "";
    public string CashierName { get; set; } = "";
    public string RoleId { get; set; } = "";
    public string RoleName { get; set; } = "";
    public string OpenedAt { get; set; } = "";
    public string ClosedAt { get; set; } = "";
    public string ClosedByUserId { get; set; } = "";
    public string ClosedByName { get; set; } = "";
    public long OpeningCash { get; set; }
    public long SystemCash { get; set; }
    public long ActualCash { get; set; }
    public long CashDifference { get; set; }
    public int PaidOrderCount { get; set; }
    public int CancelledOrderCount { get; set; }
    public int RefundedOrderCount { get; set; }
    public decimal GrossRevenue { get; set; }
    public decimal NetRevenue { get; set; }
    public string PaymentTotalsJson { get; set; } = "";
    public string LinesJson { get; set; } = "[]";
    public string Note { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public int CalculationVersion { get; set; }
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
            await _db.CreateTableAsync<AuthenticationMigrationRow>();
            await MigrateLegacyAsync();
            await _db.ExecuteAsync("DROP TABLE IF EXISTS user_claim_overrides");
            _ready = true;
        }
        finally { _initializing.Release(); }
    }

    private async Task MigrateLegacyAsync()
    {
        await _db.RunInTransactionAsync(connection =>
        {
            var users = connection.Table<UserRow>().ToList();
            if (users.Count == 0)
            {
                ApplyPermissionMigrations(connection, users);
                return;
            }
            EnsureSeedRoles(connection);
            foreach (var user in users.Where(x => string.IsNullOrWhiteSpace(x.RoleId)))
            {
                var administrator = user.Role == 1;
                user.RoleId = administrator ? AccessPolicy.AdministratorRoleId : AccessPolicy.CashierRoleId;
                connection.Update(user);
            }
            ApplyPermissionMigrations(connection, users);
            RepairAssignedSeedAdministratorRole(connection, users);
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
        return new(row.Id, row.Username, row.NormalizedUsername, row.DisplayName, row.RoleId,
            role?.Name ?? "Vai trò không tồn tại", role?.IsActive == true, row.PasswordHash, roleClaims,
            row.IsActive, ParseDate(row.CreatedAt), ParseDate(row.UpdatedAt));
    }

    private async Task<RoleRecord> HydrateRoleAsync(RoleRow row) => new(row.Id, row.Name, row.NormalizedName, row.Description,
        row.IsActive, await ClaimsForAsync(row.Id), ParseDate(row.CreatedAt), ParseDate(row.UpdatedAt));

    private async Task<HashSet<PosPermission>> ClaimsForAsync(string roleId)
    {
        var rows = await _db.Table<RoleClaimRow>().Where(x => x.RoleId == roleId).ToListAsync();
        return ParseClaims(rows.Select(x => x.ClaimKey));
    }

    private static void ApplyPermissionMigrations(SQLiteConnection connection, IReadOnlyList<UserRow> users)
    {
        // Roles that had every permission before a new permission was introduced were full
        // administrator roles. Grant additive claims to those roles without broadening custom roles.
        GrantNewClaimsToEligibleRoles(connection, users, "20260905-add-cash-drawer-open",
            new HashSet<PosPermission> { PosPermission.CashDrawerOpen, PosPermission.ReceiptsReprint, PosPermission.InvoicesIssue, PosPermission.InvoicesManage, PosPermission.ShiftsClose },
            new HashSet<PosPermission> { PosPermission.CashDrawerOpen },
            new HashSet<PosPermission>());
        GrantNewClaimsToEligibleRoles(connection, users, "20260905-add-receipt-invoice-permissions",
            new HashSet<PosPermission> { PosPermission.ReceiptsReprint, PosPermission.InvoicesIssue, PosPermission.InvoicesManage, PosPermission.ShiftsClose },
            new HashSet<PosPermission> { PosPermission.ReceiptsReprint, PosPermission.InvoicesIssue, PosPermission.InvoicesManage },
            new HashSet<PosPermission>());
        GrantNewClaimsToEligibleRoles(connection, users, "20260905-add-shift-close",
            new HashSet<PosPermission> { PosPermission.ShiftsClose },
            new HashSet<PosPermission> { PosPermission.ShiftsClose },
            new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.SalesCheckout });
        GrantNewClaimsToEligibleRoles(connection, users, "20260906-add-discount-loyalty-permissions",
            new HashSet<PosPermission> { PosPermission.DiscountApply, PosPermission.DiscountOverrideLimit, PosPermission.PromotionsManage, PosPermission.CustomersLookup, PosPermission.LoyaltyRedeem },
            new HashSet<PosPermission> { PosPermission.DiscountApply, PosPermission.DiscountOverrideLimit, PosPermission.PromotionsManage, PosPermission.CustomersLookup, PosPermission.LoyaltyRedeem },
            new HashSet<PosPermission>());
        GrantNewClaimsToEligibleRoles(connection, users, "20260906-add-inventory-override-permission",
            new HashSet<PosPermission> { PosPermission.SettingsManage, PosPermission.InventoryOverride },
            new HashSet<PosPermission> { PosPermission.InventoryOverride },
            new HashSet<PosPermission> { PosPermission.SettingsManage });
        GrantNewClaimsToEligibleRoles(connection, users, "20260908-add-pricing-permissions",
            new HashSet<PosPermission> { PosPermission.PricingManage, PosPermission.PriceOverride },
            new HashSet<PosPermission> { PosPermission.PricingManage, PosPermission.PriceOverride },
            new HashSet<PosPermission>());
        GrantNewClaimsToEligibleRoles(connection, users, "20260908-add-data-import-permission",
            new HashSet<PosPermission> { PosPermission.DataImportManage },
            new HashSet<PosPermission> { PosPermission.DataImportManage },
            new HashSet<PosPermission>());
        // Upgrade persisted full-access and SettingsManage roles. Cashier defaults deliberately remain sales-only.
        var reservationClaims = new HashSet<PosPermission> { PosPermission.ReservationsView, PosPermission.ReservationsManage, PosPermission.ReservationsOverride, PosPermission.ReservationsDeposits };
        var reservationManagers = new HashSet<PosPermission> { PosPermission.SettingsManage };
        GrantNewClaimsToEligibleRoles(connection, users, "20260908-add-reservation-permissions",
            reservationClaims, reservationClaims, reservationManagers);
        // Correct development databases that may have recorded an earlier malformed eligibility migration.
        GrantNewClaimsToEligibleRoles(connection, users, "20260908-repair-reservation-permissions",
            reservationClaims, reservationClaims, reservationManagers);
        var reconciliationClaims = new HashSet<PosPermission> { PosPermission.PaymentReconciliationView, PosPermission.PaymentReconciliationResolve };
        GrantNewClaimsToEligibleRoles(connection, users, "20260908-add-payment-reconciliation-permissions",
            reconciliationClaims, reconciliationClaims, new HashSet<PosPermission> { PosPermission.SettingsManage });
        GrantNewClaimsToEligibleRoles(connection, users, "20260909-add-attendance-clock-permission",
            new HashSet<PosPermission> { PosPermission.AttendanceClock },
            new HashSet<PosPermission> { PosPermission.AttendanceClock },
            new HashSet<PosPermission> { PosPermission.SalesAccess });
        var workforceManagerClaims = new HashSet<PosPermission> { PosPermission.AttendanceClock, PosPermission.AttendanceView, PosPermission.AttendanceManage, PosPermission.ScheduleManage, PosPermission.WorkforceExport };
        GrantNewClaimsToEligibleRoles(connection, users, "20260909-add-workforce-manager-permissions",
            workforceManagerClaims, workforceManagerClaims, new HashSet<PosPermission> { PosPermission.SettingsManage });
        var cloudClaims = new HashSet<PosPermission> { PosPermission.CloudSyncManage };
        GrantNewClaimsToEligibleRoles(connection, users, "20260908-add-cloud-sync-permission",
            cloudClaims, cloudClaims, new HashSet<PosPermission> { PosPermission.SettingsManage });
        var onlineOrderClaims = new HashSet<PosPermission> { PosPermission.OnlineOrdersManage };
        GrantNewClaimsToEligibleRoles(connection, users, "20260909-add-online-orders-permission",
            onlineOrderClaims, onlineOrderClaims, new HashSet<PosPermission> { PosPermission.SettingsManage });
        GrantNewClaimsToEligibleRoles(connection, users, "20260909-add-waiter-access-permission",
            new HashSet<PosPermission> { PosPermission.WaiterAccess },
            new HashSet<PosPermission> { PosPermission.WaiterAccess },
            new HashSet<PosPermission> { PosPermission.SettingsManage });
    }

    private static void GrantNewClaimsToEligibleRoles(SQLiteConnection connection, IReadOnlyList<UserRow> users,
        string migrationId, IReadOnlySet<PosPermission> eligibilityNewClaims, IReadOnlySet<PosPermission> claimsToGrant,
        IReadOnlySet<PosPermission> roleEligibility)
    {
        if (connection.Find<AuthenticationMigrationRow>(migrationId) is not null) return;

        var previousFullSet = PermissionClaimCatalog.EveryPermission
            .Where(permission => !eligibilityNewClaims.Contains(permission))
            .ToHashSet();
        var eligibleRoleIds = users.Where(user => user.IsActive)
            .Select(user => user.RoleId)
            .Where(roleId => !string.IsNullOrWhiteSpace(roleId))
            .Distinct(StringComparer.Ordinal)
            .Where(roleId => connection.Find<RoleRow>(roleId)?.IsActive == true)
            .Where(roleId =>
            {
                var claims = ClaimsFor(connection, roleId);
                return claims.IsSupersetOf(previousFullSet) || (roleEligibility.Count > 0 && roleEligibility.IsSubsetOf(claims));
            })
            .ToList();

        foreach (var roleId in eligibleRoleIds)
        {
            foreach (var permission in claimsToGrant)
            {
                var key = PermissionClaimCatalog.Key(permission);
                if (!connection.Table<RoleClaimRow>().Any(row => row.RoleId == roleId && row.ClaimKey == key))
                    connection.Insert(new RoleClaimRow { RoleId = roleId, ClaimKey = key });
            }
        }
        connection.Insert(new AuthenticationMigrationRow { Id = migrationId, AppliedAt = DateTimeOffset.Now.ToString("O") });
    }

    private static void RepairAssignedSeedAdministratorRole(SQLiteConnection connection, IReadOnlyList<UserRow> users)
    {
        // Older builds persisted migration markers before later permission constants existed. If
        // that database already has an active user assigned to the built-in administrator role,
        // keep the seed administrator role aligned with the current full permission catalog so
        // startup does not strand the shop with no full administrator.
        if (!users.Any(user => user.IsActive && user.RoleId == AccessPolicy.AdministratorRoleId)) return;
        if (connection.Find<RoleRow>(AccessPolicy.AdministratorRoleId)?.IsActive != true) return;

        foreach (var permission in PermissionClaimCatalog.EveryPermission)
        {
            var key = PermissionClaimCatalog.Key(permission);
            if (!connection.Table<RoleClaimRow>().Any(row => row.RoleId == AccessPolicy.AdministratorRoleId && row.ClaimKey == key))
                connection.Insert(new RoleClaimRow { RoleId = AccessPolicy.AdministratorRoleId, ClaimKey = key });
        }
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

    private static void PersistUser(SQLiteConnection connection, UserAccount user) => connection.InsertOrReplace(ToRow(user));

    private static bool HasFullAdministrator(SQLiteConnection connection) => connection.Table<UserRow>().ToList()
        .Any(user => user.IsActive && Effective(connection, user).SetEquals(PermissionClaimCatalog.EveryPermission));

    private static HashSet<PosPermission> Effective(SQLiteConnection connection, UserRow user)
    {
        var role = connection.Find<RoleRow>(user.RoleId);
        if (role?.IsActive != true) return [];
        return ClaimsFor(connection, role.Id);
    }

    private static HashSet<PosPermission> Effective(SQLiteConnection connection, UserAccount user)
    {
        var role = connection.Find<RoleRow>(user.RoleId);
        if (role?.IsActive != true) return [];
        return ClaimsFor(connection, role.Id);
    }

    private static HashSet<PosPermission> ClaimsFor(SQLiteConnection connection, string roleId) =>
        ParseClaims(connection.Table<RoleClaimRow>().Where(x => x.RoleId == roleId).ToList().Select(x => x.ClaimKey));
    private static HashSet<PosPermission> ParseClaims(IEnumerable<string> keys) => keys.Select(key => PermissionClaimCatalog.TryParse(key, out var value) ? (PosPermission?)value : null).Where(x => x.HasValue).Select(x => x!.Value).ToHashSet();
    private static DateTimeOffset ParseDate(string value) => DateTimeOffset.TryParse(value, out var result) ? result : DateTimeOffset.Now;
    private static UserRow ToRow(UserAccount user) => new() { Id = user.Id, Username = user.Username, NormalizedUsername = user.NormalizedUsername, DisplayName = user.DisplayName, RoleId = user.RoleId, PasswordHash = user.PasswordHash, IsActive = user.IsActive, CreatedAt = user.CreatedAt.ToString("O"), UpdatedAt = user.UpdatedAt.ToString("O") };
    private static RoleRow ToRow(RoleRecord role) => new() { Id = role.Id, Name = role.Name, NormalizedName = role.NormalizedName, Description = role.Description, IsActive = role.IsActive, CreatedAt = role.CreatedAt.ToString("O"), UpdatedAt = role.UpdatedAt.ToString("O") };
    private sealed class RollbackMutationException : Exception;
}

public sealed class SqliteWorkSessionStore(string databasePath) : IWorkSessionStore, IWorkSessionReportStore, ICloseShiftStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;
    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<WorkSessionRow>();
        await _db.CreateTableAsync<CloseShiftReportRow>();
        await SqliteCashLedgerStore.EnsureSchemaAsync(_db);
        _ready = true;
    }

    public async Task SaveAsync(WorkSession session)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            connection.Insert(ToRow(session));
            SqliteCashLedgerStore.InsertIgnore(connection, new CashMovement(Guid.NewGuid().ToString("N"),
                CashMovementType.OpeningCash, session.OpeningCash, "Đầu ca", "Tiền mặt đầu ca",
                session.UserId, session.DisplayName, session.Id, session.OpenedAt,
                IdempotencyKey: $"cash-opening:{session.Id}"));
        });
    }

    public async Task<WorkSession?> FindAsync(string id)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<WorkSessionRow>(id);
        return row is null ? null : ToSession(row);
    }

    public async Task<WorkSession?> FindOpenForUserAsync(string userId)
    {
        await ReadyAsync();
        var rows = await _db.Table<WorkSessionRow>()
            .Where(row => row.UserId == userId && row.Status == (int)WorkSessionStatus.Open)
            .OrderByDescending(row => row.OpenedAt)
            .ToListAsync();
        return rows.Count == 0 ? null : ToSession(rows[0]);
    }

    public async Task MarkClosedAsync(string id, DateTimeOffset closedAt, string closedByUserId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<WorkSessionRow>(id) ?? throw new InvalidOperationException("Ca làm việc không tồn tại.");
        if ((WorkSessionStatus)row.Status == WorkSessionStatus.Closed) return;
        row.Status = (int)WorkSessionStatus.Closed;
        row.ClosedAt = closedAt.ToString("O");
        row.ClosedByUserId = closedByUserId;
        await _db.UpdateAsync(row);
    }

    public async Task<IReadOnlyList<WorkSessionReport>> ByBusinessDateAsync(DateOnly businessDate)
    {
        await ReadyAsync();
        var key = businessDate.ToString("yyyy-MM-dd");
        var rows = await _db.Table<WorkSessionRow>().Where(x => x.BusinessDate == key).OrderBy(x => x.OpenedAt).ToListAsync();
        return [.. rows.Select(x => new WorkSessionReport(x.Id, x.UserId, x.DisplayName, x.RoleId,
            string.IsNullOrWhiteSpace(x.RoleName) ? "Dữ liệu cũ" : x.RoleName,
            DateOnly.ParseExact(x.BusinessDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            Enum.IsDefined(typeof(WorkShift), x.Shift) ? (WorkShift)x.Shift : WorkShift.Morning, x.OpeningCash, DateTimeOffset.Parse(x.OpenedAt),
            Enum.IsDefined(typeof(WorkSessionStatus), x.Status) ? (WorkSessionStatus)x.Status : WorkSessionStatus.Open,
            DateTimeOffset.TryParse(x.ClosedAt, out var closedAt) ? closedAt : null,
            x.ClosedByUserId, x.ShiftTemplateId, x.ShiftCode, x.ShiftName,
            ParseTime(x.ShiftStartsAt), ParseTime(x.ShiftEndsAt)))];
    }

    public async Task<CloseShiftReport?> FindBySessionAsync(string workSessionId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var row = await _db.Table<CloseShiftReportRow>().Where(x => x.WorkSessionId == workSessionId).FirstOrDefaultAsync();
        return row is null ? null : ToReport(row);
    }

    public async Task<IReadOnlyList<CloseShiftReport>> ByBusinessDateAsync(DateOnly businessDate, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var key = businessDate.ToString("yyyy-MM-dd");
        var rows = await _db.Table<CloseShiftReportRow>().Where(x => x.BusinessDate == key).OrderByDescending(x => x.ClosedAt).ToListAsync();
        return [.. rows.Select(ToReport)];
    }

    public async Task<CloseShiftReport> SaveClosedAsync(CloseShiftReport report, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var session = connection.Find<WorkSessionRow>(report.WorkSessionId) ?? throw new InvalidOperationException("Ca làm việc không tồn tại.");
            if ((WorkSessionStatus)session.Status == WorkSessionStatus.Closed)
            {
                if (connection.Table<CloseShiftReportRow>().Any(x => x.WorkSessionId == report.WorkSessionId)) return;
                throw new InvalidOperationException("Ca đã được kết bởi thao tác khác.");
            }
            if (connection.Table<CloseShiftReportRow>().Any(x => x.WorkSessionId == report.WorkSessionId)) return;
            connection.Insert(ToRow(report));
            SqliteCashLedgerStore.InsertIgnore(connection, new CashMovement(Guid.NewGuid().ToString("N"),
                CashMovementType.ClosingCount, report.ActualCash, "Kết ca", "Kiểm đếm tiền mặt khi kết ca",
                report.ClosedByUserId, report.ClosedByName, report.WorkSessionId, report.ClosedAt,
                IdempotencyKey: $"cash-closing:{report.WorkSessionId}"));
            session.Status = (int)WorkSessionStatus.Closed;
            session.ClosedAt = report.ClosedAt.ToString("O");
            session.ClosedByUserId = report.ClosedByUserId;
            connection.Update(session);
        });
        return await FindBySessionAsync(report.WorkSessionId, cancellationToken) ?? report;
    }

    private static WorkSessionRow ToRow(WorkSession session) => new()
    {
        Id = session.Id,
        UserId = session.UserId,
        DisplayName = session.DisplayName,
        RoleId = session.RoleId,
        RoleName = session.RoleName,
        BusinessDate = session.BusinessDate.ToString("yyyy-MM-dd"),
        Shift = (int)session.Shift,
        ShiftTemplateId = session.ShiftTemplateId,
        ShiftCode = session.ShiftCode,
        ShiftName = session.ShiftName,
        ShiftStartsAt = FormatTime(session.ShiftStartsAt),
        ShiftEndsAt = FormatTime(session.ShiftEndsAt),
        OpeningCash = session.OpeningCash,
        OpenedAt = session.OpenedAt.ToString("O"),
        Status = (int)session.Status,
        ClosedAt = session.ClosedAt?.ToString("O"),
        ClosedByUserId = session.ClosedByUserId
    };

    private static WorkSession ToSession(WorkSessionRow x) => new(x.Id, x.UserId, x.DisplayName, x.RoleId,
        string.IsNullOrWhiteSpace(x.RoleName) ? "Dữ liệu cũ" : x.RoleName,
        DateOnly.ParseExact(x.BusinessDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        Enum.IsDefined(typeof(WorkShift), x.Shift) ? (WorkShift)x.Shift : WorkShift.Morning, x.OpeningCash, DateTimeOffset.Parse(x.OpenedAt),
        Enum.IsDefined(typeof(WorkSessionStatus), x.Status) ? (WorkSessionStatus)x.Status : WorkSessionStatus.Open,
        DateTimeOffset.TryParse(x.ClosedAt, out var closedAt) ? closedAt : null,
        x.ClosedByUserId, x.ShiftTemplateId, x.ShiftCode, x.ShiftName,
        ParseTime(x.ShiftStartsAt), ParseTime(x.ShiftEndsAt));

    private static CloseShiftReportRow ToRow(CloseShiftReport report) => new()
    {
        Id = report.Id,
        WorkSessionId = report.WorkSessionId,
        BusinessDate = report.BusinessDate.ToString("yyyy-MM-dd"),
        Shift = (int)report.Shift,
        ShiftTemplateId = report.ShiftTemplateId,
        ShiftCode = report.ShiftCode,
        ShiftName = report.ShiftName,
        ShiftStartsAt = FormatTime(report.ShiftStartsAt),
        ShiftEndsAt = FormatTime(report.ShiftEndsAt),
        CashierId = report.CashierId,
        CashierName = report.CashierName,
        RoleId = report.RoleId,
        RoleName = report.RoleName,
        OpenedAt = report.OpenedAt.ToString("O"),
        ClosedAt = report.ClosedAt.ToString("O"),
        ClosedByUserId = report.ClosedByUserId,
        ClosedByName = report.ClosedByName,
        OpeningCash = report.OpeningCash,
        SystemCash = report.SystemCash,
        ActualCash = report.ActualCash,
        CashDifference = report.CashDifference,
        PaidOrderCount = report.PaidOrderCount,
        CancelledOrderCount = report.CancelledOrderCount,
        RefundedOrderCount = report.RefundedOrderCount,
        GrossRevenue = report.GrossRevenue,
        NetRevenue = report.NetRevenue,
        PaymentTotalsJson = JsonSerializer.Serialize(report.PaymentTotals),
        LinesJson = JsonSerializer.Serialize(report.Lines),
        Note = report.Note,
        CreatedAt = report.CreatedAt.ToString("O"),
        CalculationVersion = report.CalculationVersion
    };

    private static CloseShiftReport ToReport(CloseShiftReportRow row) => new(row.Id, row.WorkSessionId,
        DateOnly.ParseExact(row.BusinessDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        Enum.IsDefined(typeof(WorkShift), row.Shift) ? (WorkShift)row.Shift : WorkShift.Morning,
        row.CashierId, row.CashierName, row.RoleId, row.RoleName, DateTimeOffset.Parse(row.OpenedAt), DateTimeOffset.Parse(row.ClosedAt),
        row.ClosedByUserId, row.ClosedByName, row.OpeningCash, row.SystemCash, row.ActualCash, row.CashDifference,
        row.PaidOrderCount, row.CancelledOrderCount, row.RefundedOrderCount, row.GrossRevenue, row.NetRevenue,
        ReadPaymentTotals(row.PaymentTotalsJson),
        ReadCloseShiftLines(row.LinesJson), row.Note, DateTimeOffset.Parse(row.CreatedAt), row.CalculationVersion,
        row.ShiftTemplateId, row.ShiftCode, row.ShiftName, ParseTime(row.ShiftStartsAt), ParseTime(row.ShiftEndsAt));

    private static ShiftPaymentTotals ReadPaymentTotals(string json)
    {
        var totals = JsonSerializer.Deserialize<ShiftPaymentTotals>(json) ?? new ShiftPaymentTotals(0, 0, 0, 0);
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        if (document.RootElement.TryGetProperty("EWallet", out var removedWallet) && removedWallet.TryGetDecimal(out var amount))
            totals = totals with { QrTransfer = totals.QrTransfer + amount };
        return totals;
    }

    private static IReadOnlyList<CloseShiftOrderLine> ReadCloseShiftLines(string json)
    {
        var root = JsonNode.Parse(string.IsNullOrWhiteSpace(json) ? "[]" : json)?.AsArray() ?? [];
        foreach (var line in root.OfType<JsonObject>())
        {
            if (line["Method"]?.GetValue<int>() == 3) line["Method"] = (int)PaymentMethod.QrTransfer;
            if (line["Payments"] is not JsonObject payments) continue;
            var removedAmount = payments["EWallet"]?.GetValue<decimal>() ?? 0m;
            if (removedAmount != 0m)
                payments["QrTransfer"] = (payments["QrTransfer"]?.GetValue<decimal>() ?? 0m) + removedAmount;
            payments.Remove("EWallet");
        }
        return root.Deserialize<List<CloseShiftOrderLine>>() ?? [];
    }

    private static string FormatTime(TimeOnly? value) => value?.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture) ?? "";
    private static TimeOnly? ParseTime(string value) => TimeOnly.TryParseExact(value, "HH:mm", System.Globalization.CultureInfo.InvariantCulture,
        System.Globalization.DateTimeStyles.None, out var parsed) ? parsed : null;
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
