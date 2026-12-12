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
    DiningManage,
    KitchenManage,
    SettingsManage,
    UsersManage,
    RolesManage,
    CashDrawerOpen,
    ShiftsClose,
    ReceiptsReprint,
    InvoicesIssue,
    InvoicesManage,
    DiscountApply,
    DiscountOverrideLimit,
    PromotionsManage,
    PricingManage,
    PriceOverride,
    CustomersLookup,
    CustomersManage,
    LoyaltyRedeem,
    InventoryOverride,
    DataBackupManage,
    DataImportManage,
    FinancialCorrectionsView,
    FinancialCorrect,
    FinancialApprove,
    CashLedgerView,
    CashLedgerCreate,
    CashLedgerReverse,
    SupportDiagnostics,
    ReservationsView,
    ReservationsManage,
    ReservationsOverride,
    ReservationsDeposits,
    PaymentReconciliationView,
    PaymentReconciliationResolve,
    AttendanceClock,
    AttendanceView,
    AttendanceManage,
    ScheduleManage,
    WorkforceExport,
    CloudSyncManage,
    OnlineOrdersManage,
    WaiterAccess,
}

public enum WorkShift { Morning, Afternoon, Evening }

public enum WorkShiftSelectionSource { Automatic, Manual }
public enum WorkShiftBusinessDatePolicy { ShiftStartDate, CalendarDate }

public sealed record WorkShiftTemplate(
    string Id,
    WorkShift Shift,
    string Code,
    string Name,
    TimeOnly StartsAt,
    TimeOnly EndsAt,
    bool IsActive = true,
    int SortOrder = 0,
    string Note = "",
    WorkShiftBusinessDatePolicy BusinessDatePolicy = WorkShiftBusinessDatePolicy.ShiftStartDate,
    DateTimeOffset? CreatedAt = null,
    DateTimeOffset? UpdatedAt = null)
{
    public bool CrossesMidnight => EndsAt <= StartsAt;
    public int DurationMinutes => CrossesMidnight
        ? 24 * 60 - MinuteOfDay(StartsAt) + MinuteOfDay(EndsAt)
        : MinuteOfDay(EndsAt) - MinuteOfDay(StartsAt);

    public bool Contains(TimeOnly time) => CrossesMidnight
        ? time >= StartsAt || time < EndsAt
        : time >= StartsAt && time < EndsAt;

    public DateOnly BusinessDateFor(DateTime localDateTime) => BusinessDatePolicy == WorkShiftBusinessDatePolicy.ShiftStartDate
        && CrossesMidnight && TimeOnly.FromDateTime(localDateTime) < EndsAt
            ? DateOnly.FromDateTime(localDateTime.AddDays(-1))
            : DateOnly.FromDateTime(localDateTime);

    public static IReadOnlyList<WorkShiftTemplate> Defaults { get; } =
    [
        new("shift-morning", WorkShift.Morning, "morning", "Ca sáng", new TimeOnly(6, 30), new TimeOnly(14, 30), true, 10,
            CreatedAt: DateTimeOffset.UnixEpoch, UpdatedAt: DateTimeOffset.UnixEpoch),
        new("shift-afternoon", WorkShift.Afternoon, "afternoon", "Ca chiều", new TimeOnly(14, 30), new TimeOnly(22, 30), true, 20,
            CreatedAt: DateTimeOffset.UnixEpoch, UpdatedAt: DateTimeOffset.UnixEpoch),
        new("shift-evening", WorkShift.Evening, "evening", "Ca tối", new TimeOnly(22, 30), new TimeOnly(6, 30), true, 30,
            CreatedAt: DateTimeOffset.UnixEpoch, UpdatedAt: DateTimeOffset.UnixEpoch),
    ];

    internal static int MinuteOfDay(TimeOnly value) => value.Hour * 60 + value.Minute;
}

public sealed record WorkShiftSelection(
    WorkShiftTemplate? Template,
    WorkShiftSelectionSource Source,
    DateTimeOffset MatchedAt,
    DateOnly BusinessDate,
    string? Warning = null)
{
    public bool HasMatch => Template is not null;
}

public static class WorkShiftScheduler
{
    public static WorkShiftSelection SelectCurrent(IEnumerable<WorkShiftTemplate> templates, DateTimeOffset now)
    {
        var local = now.LocalDateTime;
        var time = TimeOnly.FromDateTime(local);
        var active = Validate(templates).Where(x => x.IsActive).OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToList();
        var matches = active.Where(x => x.Contains(time)).ToList();
        if (matches.Count == 0)
            return new(null, WorkShiftSelectionSource.Automatic, now, DateOnly.FromDateTime(local), "Không có ca phù hợp với giờ hiện tại.");
        var match = matches[0];
        return new(match, WorkShiftSelectionSource.Automatic, now, match.BusinessDateFor(local));
    }

    public static IReadOnlyList<WorkShiftTemplate> Validate(IEnumerable<WorkShiftTemplate> templates)
    {
        var source = templates.ToList();
        if (source.Count == 0) throw new InvalidOperationException("Phải cấu hình ít nhất một ca làm việc.");
        if (source.Any(x => string.IsNullOrWhiteSpace(x.Id))) throw new InvalidOperationException("ID ca làm việc là bắt buộc.");
        if (source.Any(x => string.IsNullOrWhiteSpace(x.Code))) throw new InvalidOperationException("Mã ca làm việc là bắt buộc.");
        if (source.Any(x => string.IsNullOrWhiteSpace(x.Name))) throw new InvalidOperationException("Tên ca làm việc là bắt buộc.");
        var list = source.Select(x => x with
        {
            Id = x.Id.Trim(), Code = x.Code.Trim().Normalize(NormalizationForm.FormKC),
            Name = x.Name.Trim().Normalize(NormalizationForm.FormKC), Note = x.Note.Trim()
        }).ToList();
        if (list.GroupBy(x => x.Id, StringComparer.Ordinal).Any(x => x.Count() > 1)) throw new InvalidOperationException("ID ca làm việc không được trùng.");
        if (list.GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase).Any(x => x.Count() > 1)) throw new InvalidOperationException("Mã ca làm việc không được trùng.");
        foreach (var shift in list)
        {
            if (shift.StartsAt == shift.EndsAt) throw new InvalidOperationException("Giờ bắt đầu và kết thúc ca không được trùng nhau.");
            if (shift.DurationMinutes <= 0 || shift.DurationMinutes > 24 * 60) throw new InvalidOperationException("Thời lượng ca làm việc không hợp lệ.");
        }
        var active = list.Where(x => x.IsActive).ToList();
        for (var i = 0; i < active.Count; i++)
        for (var j = i + 1; j < active.Count; j++)
            if (Overlaps(active[i], active[j])) throw new InvalidOperationException($"Ca {active[i].Name} bị chồng giờ với {active[j].Name}.");
        return list.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToList();
    }

    private static bool Overlaps(WorkShiftTemplate a, WorkShiftTemplate b) => Segments(a).Any(x => Segments(b).Any(y => x.Start < y.End && y.Start < x.End));
    private static IEnumerable<(int Start, int End)> Segments(WorkShiftTemplate shift)
    {
        var start = WorkShiftTemplate.MinuteOfDay(shift.StartsAt);
        var end = WorkShiftTemplate.MinuteOfDay(shift.EndsAt);
        if (end > start) return [(start, end)];
        return [(start, 24 * 60), (0, end)];
    }
}

public sealed record RoleRecord(
    string Id,
    string Name,
    string NormalizedName,
    string Description,
    bool IsActive,
    IReadOnlySet<PosPermission> Claims,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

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
    bool IsActive,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public IReadOnlySet<PosPermission> Permissions => RoleClaims
        .Where(PermissionClaimCatalog.IsKnown)
        .ToHashSet();

    public UserRole Role => RoleId == AccessPolicy.AdministratorRoleId ? UserRole.Administrator : UserRole.Cashier;

    public UserAccount(string id, string username, string normalizedUsername, string displayName, UserRole role,
        string passwordHash, IReadOnlySet<PosPermission> permissions, bool isActive, DateTimeOffset createdAt, DateTimeOffset updatedAt)
        : this(id, username, normalizedUsername, displayName,
            role == UserRole.Administrator ? AccessPolicy.AdministratorRoleId : AccessPolicy.CashierRoleId,
            role == UserRole.Administrator ? "Quản trị viên" : "Thu ngân", true, passwordHash,
            permissions, isActive, createdAt, updatedAt) { }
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
    DateTimeOffset OpenedAt,
    WorkSessionStatus Status = WorkSessionStatus.Open,
    DateTimeOffset? ClosedAt = null,
    string ClosedByUserId = "",
    string ShiftTemplateId = "",
    string ShiftCode = "",
    string ShiftName = "",
    TimeOnly? ShiftStartsAt = null,
    TimeOnly? ShiftEndsAt = null)
{
    public string ShiftDisplayName => string.IsNullOrWhiteSpace(ShiftName) ? AccessPolicy.ShiftLabel(Shift) : ShiftName;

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
    DateTimeOffset OpenedAt,
    WorkSessionStatus Status = WorkSessionStatus.Open,
    DateTimeOffset? ClosedAt = null,
    string ClosedByUserId = "",
    string ShiftTemplateId = "",
    string ShiftCode = "",
    string ShiftName = "",
    TimeOnly? ShiftStartsAt = null,
    TimeOnly? ShiftEndsAt = null)
{
    public string ShiftDisplayName => string.IsNullOrWhiteSpace(ShiftName) ? AccessPolicy.ShiftLabel(Shift) : ShiftName;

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

public interface IWorkSessionStore
{
    Task SaveAsync(WorkSession session);
    Task<WorkSession?> FindAsync(string id) => Task.FromResult<WorkSession?>(null);
    Task<WorkSession?> FindOpenForUserAsync(string userId) => Task.FromResult<WorkSession?>(null);
    Task MarkClosedAsync(string id, DateTimeOffset closedAt, string closedByUserId, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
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
        new(PosPermission.DiningManage, "Dining.Manage", "Vận hành", "Quản lý bàn và khu vực", "Tạo, sửa, lưu trữ, khôi phục và xóa khu vực hoặc bàn phục vụ."),
        new(PosPermission.KitchenManage, "Kitchen.Manage", "Vận hành", "Quản lý quầy bar/bếp", "Cấu hình quầy nhận món và truy cập màn hình vận hành bar/bếp."),
        new(PosPermission.SettingsManage, "Settings.Manage", "Quản trị", "Quản lý cài đặt", "Thay đổi cấu hình cửa hàng và hệ thống."),
        new(PosPermission.UsersManage, "Users.Manage", "Quản trị", "Quản lý tài khoản", "Tạo, khóa, gán vai trò và đặt lại mật khẩu."),
        new(PosPermission.RolesManage, "Roles.Manage", "Quản trị", "Quản lý vai trò", "Tạo vai trò và phân quyền cho vai trò."),
        new(PosPermission.CashDrawerOpen, "CashDrawer.Open", "Bán hàng", "Mở két thủ công", "Mở két ngoài luồng hoàn tất thanh toán và lưu dấu vết thao tác."),
        new(PosPermission.ShiftsClose, "Shifts.Close", "Bán hàng", "Kết ca", "Đối soát tiền mặt, chốt báo cáo ca và khóa phiên bán hàng hiện tại."),
        new(PosPermission.ReceiptsReprint, "Receipts.Reprint", "Bán hàng", "In lại hóa đơn", "In lại bill đã thanh toán từ lịch sử."),
        new(PosPermission.InvoicesIssue, "Invoices.Issue", "Hóa đơn điện tử", "Phát hành HĐĐT", "Nhập thông tin người mua, phát hành, kiểm tra và gửi lại HĐĐT."),
        new(PosPermission.InvoicesManage, "Invoices.Manage", "Hóa đơn điện tử", "Quản lý HĐĐT", "Cấu hình provider, xem lỗi kỹ thuật và xử lý nghiệp vụ HĐĐT."),
        new(PosPermission.DiscountApply, "Discount.Apply", "Bán hàng", "Áp dụng giảm giá", "Tạo hoặc gỡ giảm giá thủ công trong giới hạn được duyệt."),
        new(PosPermission.DiscountOverrideLimit, "Discount.OverrideLimit", "Bán hàng", "Duyệt vượt giới hạn giảm giá", "Phê duyệt một thao tác giảm giá vượt quyền của thu ngân."),
        new(PosPermission.PromotionsManage, "Promotions.Manage", "Khuyến mãi", "Quản lý khuyến mãi", "Cấu hình coupon, promotion, chính sách tích điểm và điều chỉnh điểm."),
        new(PosPermission.PricingManage, "Pricing.Manage", "Giá bán", "Quản lý bảng giá", "Tạo, xem trước và phát hành bảng giá cùng phụ thu theo kênh, chi nhánh và thời gian."),
        new(PosPermission.PriceOverride, "Pricing.Override", "Giá bán", "Override giá bán", "Đổi giá một dòng hàng với lý do và dấu vết kiểm toán."),
        new(PosPermission.CustomersLookup, "Customers.Lookup", "Khuyến mãi", "Tra cứu thành viên", "Tìm và gắn khách hàng thành viên theo số điện thoại."),
        new(PosPermission.CustomersManage, "Customers.Manage", "Khách hàng", "Quản lý khách hàng", "Tạo, sửa, lưu trữ hồ sơ khách hàng và xem lịch sử mua hàng."),
        new(PosPermission.LoyaltyRedeem, "Loyalty.Redeem", "Khuyến mãi", "Dùng điểm", "Dùng điểm tích lũy để giảm giá đơn hàng khi khách đồng ý."),
        new(PosPermission.InventoryOverride, "Inventory.Override", "Bán hàng", "Bán vượt tồn kho", "Cho phép bán khi thiếu nguyên liệu nếu cấu hình tồn âm được bật; movement kho ghi actor và order."),
        new(PosPermission.DataBackupManage, "Data.BackupManage", "Quản trị", "Sao lưu và khôi phục", "Tạo backup, export dữ liệu và chuẩn bị khôi phục có safety backup."),
        new(PosPermission.DataImportManage, "Data.ImportManage", "Quản trị", "Nhập dữ liệu và onboarding", "Preview, import, rollback dữ liệu danh mục/khách hàng/kho và xác nhận checklist go-live."),
        new(PosPermission.FinancialCorrectionsView, "FinancialCorrections.View", "Tài chính", "Xem hủy và hoàn tiền", "Xem bản điều chỉnh, đảo giao dịch và trạng thái hoàn tiền."),
        new(PosPermission.FinancialCorrect, "FinancialCorrections.Create", "Tài chính", "Hủy và hoàn tiền", "Tạo hủy giao dịch hoặc hoàn tiền toàn phần/một phần với lý do."),
        new(PosPermission.FinancialApprove, "FinancialCorrections.Approve", "Tài chính", "Duyệt hủy và hoàn tiền", "Phê duyệt thao tác sửa giao dịch nhạy cảm."),
        new(PosPermission.CashLedgerView, "CashLedger.View", "Sổ quỹ", "Xem sổ quỹ", "Xem lịch sử và xuất các movement tiền mặt theo ca."),
        new(PosPermission.CashLedgerCreate, "CashLedger.Create", "Sổ quỹ", "Tạo phiếu thu/chi", "Ghi nhận paid-in và paid-out ngoài bán hàng."),
        new(PosPermission.CashLedgerReverse, "CashLedger.Reverse", "Sổ quỹ", "Đảo phiếu quỹ", "Phê duyệt khoản lớn và đảo movement sai bằng bút toán tham chiếu."),
        new(PosPermission.SupportDiagnostics, "Support.Diagnostics", "Hỗ trợ", "Kiểm tra thiết bị và xuất chẩn đoán", "Chạy kiểm tra phần cứng/network và xuất diagnostic bundle đã che dữ liệu nhạy cảm."),
        new(PosPermission.ReservationsView, "Reservations.View", "Đặt bàn", "Xem booking", "Xem timeline, waitlist và dữ liệu khách đã che số điện thoại."),
        new(PosPermission.ReservationsManage, "Reservations.Manage", "Đặt bàn", "Quản lý booking", "Tạo, sửa, chuyển trạng thái, check-in và gán bàn cho booking/waitlist."),
        new(PosPermission.ReservationsOverride, "Reservations.Override", "Đặt bàn", "Ghi đè xung đột", "Ghi đè booking chồng bàn/giờ với lý do và audit bắt buộc."),
        new(PosPermission.ReservationsDeposits, "Reservations.Deposits", "Đặt bàn", "Quản lý tiền cọc", "Thu, hoàn, áp dụng hoặc khấu trừ tiền cọc booking theo sổ liability."),
    new(PosPermission.PaymentReconciliationView, "Payments.Reconciliation.View", "Thanh toán", "Xem đối soát provider", "Xem tổng hợp và sai lệch thanh toán theo ngày từ provider."),
    new(PosPermission.PaymentReconciliationResolve, "Payments.Reconciliation.Resolve", "Thanh toán", "Xử lý sai lệch đối soát", "Ghi nhận kết quả điều tra sai lệch với lý do và audit bắt buộc."),
        new(PosPermission.AttendanceClock, "Workforce.Attendance.Clock", "Nhân sự", "Chấm công cá nhân", "Chấm vào, nghỉ, tiếp tục và chấm ra cho chính tài khoản đang đăng nhập."),
        new(PosPermission.AttendanceView, "Workforce.Attendance.View", "Nhân sự", "Xem chấm công và lịch", "Xem lịch làm, giờ công và hiệu suất vận hành trong phạm vi cửa hàng."),
        new(PosPermission.AttendanceManage, "Workforce.Attendance.Manage", "Nhân sự", "Sửa công", "Sửa giờ công, áp dụng retention và xem audit với lý do bắt buộc."),
        new(PosPermission.ScheduleManage, "Workforce.Schedule.Manage", "Nhân sự", "Xếp và đổi ca", "Tạo lịch, xác nhận trùng lịch và đổi ca có kiểm soát phiên bản."),
        new(PosPermission.WorkforceExport, "Workforce.Export", "Nhân sự", "Xuất báo cáo nhân sự", "Xuất dữ liệu giờ làm và hiệu suất được phân quyền."),
        new(PosPermission.CloudSyncManage, "CloudSync.Manage", "Quản trị", "Quản lý đồng bộ cloud", "Cấu hình endpoint, mã cửa hàng, secret reference và theo dõi trạng thái đồng bộ."),
        new(PosPermission.OnlineOrdersManage, "OnlineOrders.Manage", "Đơn hàng", "Quản lý đơn online", "Mapping catalog, xử lý ngoại lệ và chuyển trạng thái đơn delivery/online."),
        new(PosPermission.WaiterAccess, "Waiter.Access", "Bán hàng", "Thiết bị phục vụ LAN", "Ghép nối thiết bị nhân viên, xem bàn/thực đơn và cập nhật bill chưa thanh toán qua LAN an toàn."),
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
    public const int MaxDisplayNameLength = 100;
    public const int MaxUsernameLength = 64;
    public const int MaxRoleNameLength = 80;
    public const int MaxRoleDescriptionLength = 500;
    public static IReadOnlySet<PosPermission> CashierDefaults { get; } = new HashSet<PosPermission> { PosPermission.SalesAccess, PosPermission.SalesCheckout, PosPermission.ShiftsClose };
    public static IReadOnlySet<PosPermission> Defaults(UserRole role) => role == UserRole.Administrator ? PermissionClaimCatalog.EveryPermission : CashierDefaults;
    public static string RoleLabel(UserRole role) => role == UserRole.Administrator ? "Quản trị viên" : "Thu ngân";
    public static string ShiftLabel(WorkShift shift) => shift switch { WorkShift.Morning => "Ca sáng", WorkShift.Afternoon => "Ca chiều", _ => "Ca tối" };
    public static string CleanUsername(string value) => value.Trim().Normalize(NormalizationForm.FormKC);
    public static string NormalizeUsername(string value) => CleanUsername(value).ToUpperInvariant();
    public static string CleanRoleName(string value) => value.Trim().Normalize(NormalizationForm.FormKC);
    public static string NormalizeRoleName(string value) => CleanRoleName(value).ToUpperInvariant();
}

/// <summary>
/// Role-neutral session contract consumed by the application shell. A LAN client implementation
/// must obtain every identity, shift and permission snapshot from the server and fail closed when stale.
/// </summary>
public interface IPosSession
{
    UserAccount? User { get; }
    WorkSession? WorkSession { get; }
    bool IsAuthenticated { get; }
    bool HasOpenShift { get; }
    string HomePath { get; }
    event Action? Changed;
    Task<bool> NeedsSetupAsync();
    Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password);
    Task<(bool Success, string? Error)> LoginAsync(string username, string password);
    Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash, DateOnly? businessDate = null);
    Task<(bool Success, string? Error)> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null);
    bool HasPermission(PosPermission permission);
    void RememberRequestedPath(string path);
    string TakeDestination();
    void Logout();
    Task RefreshAsync();
}

/// <summary>In-memory identity of one process; reopening the app always asks for a login.</summary>
public sealed class AuthSession(IUserStore users, IWorkSessionStore workSessions, IPasswordHasher passwords, ILoginThrottle? loginThrottle = null) : IPosSession
{
    public const long MaxOpeningCash = 999_999_999_999;
    public const string GenericLoginFailure = "Tên đăng nhập hoặc mật khẩu không đúng.";
    public const string InactiveLoginFailure = "Tài khoản đã bị vô hiệu hóa. Vui lòng liên hệ quản trị viên.";
    private readonly ILoginThrottle _loginThrottle = loginThrottle ?? new LocalLoginThrottle();
    private UserAccount? _user;
    private WorkSession? _workSession;
    private ClaimsPrincipal _principal = new(new ClaimsIdentity());

    // While a LAN Server request runs under PosRequestActorScope, every existing Authorized* wrapper and
    // service that consults this session sees the remote actor, never the Server UI's signed-in user.
    public UserAccount? User
    {
        get => PosRequestActorScope.Current is { } remote ? remote.User : _user;
        private set => _user = value;
    }
    public WorkSession? WorkSession
    {
        get => PosRequestActorScope.Current is { } remote ? remote.WorkSession : _workSession;
        private set => _workSession = value;
    }
    public ClaimsPrincipal Principal
    {
        get => PosRequestActorScope.Current is { } remote ? remote.Principal : _principal;
        private set => _principal = value;
    }
    public string? RequestedPath { get; private set; }
    public bool IsAuthenticated => User is not null;
    public bool HasOpenShift => WorkSession?.Status == WorkSessionStatus.Open;
    public event Action? Changed;

    // Bumped on every identity change (login, logout). Async work started for one identity compares it
    // after each await so a late reply cannot write into, or sign out, whoever is current by then.
    private long _identityGeneration;
    public long IdentityGeneration => Interlocked.Read(ref _identityGeneration);
    private void AdvanceIdentity() => Interlocked.Increment(ref _identityGeneration);

    public async Task<bool> NeedsSetupAsync() => await users.CountAsync() == 0;

    private static void RejectInRemoteScope()
    {
        if (PosRequestActorScope.Current is not null)
            throw new InvalidOperationException("Phiên của máy khách LAN không được thay đổi đăng nhập trên máy chủ.");
    }

    public async Task<(bool Success, string? Error)> SetupAdministratorAsync(string displayName, string username, string password)
    {
        RejectInRemoteScope();
        if (await users.CountAsync() != 0) return (false, "Thiết lập ban đầu đã hoàn tất.");
        var validation = ValidateCredentials(displayName, username, password);
        if (validation is not null) return (false, validation);
        var now = DateTimeOffset.Now;
        var account = new UserAccount(Guid.NewGuid().ToString("N"), AccessPolicy.CleanUsername(username), AccessPolicy.NormalizeUsername(username),
            displayName.Trim().Normalize(NormalizationForm.FormKC), AccessPolicy.AdministratorRoleId, "Quản trị viên", true,
            passwords.Hash(password), PermissionClaimCatalog.EveryPermission, true, now, now);
        return await users.TryCreateFirstAsync(account) ? (true, null) : (false, "Thiết lập ban đầu đã hoàn tất.");
    }

    public async Task<(bool Success, string? Error)> LoginAsync(string username, string password)
    {
        RejectInRemoteScope();
        var validation = ValidateLoginInput(username, password);
        if (validation is not null) return (false, validation);
        var normalized = AccessPolicy.NormalizeUsername(username);
        if (_loginThrottle.GetState(normalized).IsLocked) return (false, GenericLoginFailure);
        // Reserve ownership before the first await. The latest login invocation (or logout)
        // invalidates earlier lookups, including password-rehash and shift-store replies.
        var generation = Interlocked.Increment(ref _identityGeneration);
        var account = await users.FindByUsernameAsync(normalized);
        if (generation != IdentityGeneration) return (false, GenericLoginFailure);
        if (account is null || !passwords.Verify(password, account.PasswordHash))
        {
            _loginThrottle.RecordFailure(normalized);
            return (false, GenericLoginFailure);
        }
        _loginThrottle.Reset(normalized);
        if (!account.IsActive || !account.RoleIsActive)
            return (false, InactiveLoginFailure);
        if (passwords.NeedsRehash(account.PasswordHash))
        {
            account = account with { PasswordHash = passwords.Hash(password), UpdatedAt = DateTimeOffset.Now };
            await users.SaveAsync(account);
            if (generation != IdentityGeneration) return (false, GenericLoginFailure);
        }
        SetIdentity(account);
        WorkSession = null;
        var openShift = await workSessions.FindOpenForUserAsync(account.Id);
        // Another logout/login ran while the shift was being read; this attempt no longer owns the session.
        if (generation != IdentityGeneration) return (false, GenericLoginFailure);
        WorkSession = openShift;
        Changed?.Invoke();
        return (true, null);
    }

    public Task<(bool Success, string? Error)> OpenShiftAsync(WorkShift shift, long openingCash, DateOnly? businessDate = null)
    {
        var template = WorkShiftTemplate.Defaults.First(x => x.Shift == shift);
        return OpenShiftAsync(template, openingCash, businessDate);
    }

    public async Task<(bool Success, string? Error)> OpenShiftAsync(WorkShiftTemplate template, long openingCash, DateOnly? businessDate = null)
    {
        if (User is null) return (false, "Phiên đăng nhập đã hết hạn.");
        if (openingCash < 0) return (false, "Tiền mặt đầu ca không được nhỏ hơn 0 ₫.");
        if (openingCash > MaxOpeningCash) return (false, $"Tiền mặt đầu ca không được vượt quá {Money.Format(MaxOpeningCash)}.");
        if (WorkSession is not null) return (true, null);
        WorkShiftTemplate validated;
        try { validated = WorkShiftScheduler.Validate([template]).Single(); }
        catch (InvalidOperationException ex) { return (false, ex.Message); }
        if (!validated.IsActive) return (false, "Ca làm việc đã tạm ngưng.");
        var now = DateTimeOffset.Now;
        var opened = new WorkSession(Guid.NewGuid().ToString("N"), User.Id, User.DisplayName, User.RoleId, User.RoleName,
            businessDate ?? validated.BusinessDateFor(now.LocalDateTime), validated.Shift, openingCash, now,
            ShiftTemplateId: validated.Id, ShiftCode: validated.Code, ShiftName: validated.Name,
            ShiftStartsAt: validated.StartsAt, ShiftEndsAt: validated.EndsAt);
        if (PosRequestActorScope.Current is not null)
        {
            // A remote actor opens its own persisted shift; the Server UI identity is untouched.
            // The Client re-reads its session snapshot after this request.
            if (await workSessions.FindOpenForUserAsync(User.Id) is not null) return (true, null);
            await workSessions.SaveAsync(opened);
            return (true, null);
        }
        WorkSession = opened;
        await workSessions.SaveAsync(WorkSession);
        Changed?.Invoke();
        return (true, null);
    }

    public bool HasPermission(PosPermission permission) => User?.IsActive == true && User.RoleIsActive &&
        Principal.HasClaim("permission", PermissionClaimCatalog.Key(permission));

    public bool VerifyCurrentPassword(string password) => User?.IsActive == true
        && User.RoleIsActive
        && !string.IsNullOrWhiteSpace(password)
        && passwords.Verify(password, User.PasswordHash);

    public void RememberRequestedPath(string path) { if (path.StartsWith('/') && !path.StartsWith("//", StringComparison.Ordinal)) RequestedPath = path; }
    public string TakeDestination() { var result = RequestedPath; RequestedPath = null; return string.IsNullOrWhiteSpace(result) ? HomePath : result; }
    public string HomePath => HasPermission(PosPermission.SalesAccess) ? "/" : HasPermission(PosPermission.ReportsOrders) ? "/orders" :
        HasPermission(PosPermission.ReportsHistory) ? "/history" : HasPermission(PosPermission.CatalogManage) ? "/menu-management" :
        HasPermission(PosPermission.DataImportManage) ? "/data-onboarding" : HasPermission(PosPermission.AttendanceClock) ? "/workforce" : HasPermission(PosPermission.SettingsManage) ? "/settings" :
        HasPermission(PosPermission.UsersManage) || HasPermission(PosPermission.RolesManage) ? "/users" : "/access-denied";

    public void ClearWorkSessionIf(string workSessionId)
    {
        // Always the Server UI's own state: a remote close of the same persisted shift must
        // also release a Server UI that still holds it. The remote actor re-reads its session.
        if (_workSession?.Id != workSessionId) return;
        _workSession = null;
        Changed?.Invoke();
    }

    public void Logout()
    {
        RejectInRemoteScope();
        AdvanceIdentity();
        User = null; WorkSession = null; RequestedPath = null; Principal = new(new ClaimsIdentity()); Changed?.Invoke();
    }

    public async Task RefreshAsync()
    {
        // The remote actor was resolved fresh from persistent stores for this request.
        if (PosRequestActorScope.Current is not null) return;
        var signedIn = User;
        if (signedIn is null) return;
        var generation = IdentityGeneration;
        var current = await users.FindByIdAsync(signedIn.Id);
        // The reply belongs to the identity that asked; a logout or different actor invalidates it.
        if (generation != IdentityGeneration || User is null) return;
        if (current?.IsActive != true || !current.RoleIsActive) { Logout(); return; }
        // Permissions are snapshotted until the next login. Identity details must update at once
        // so the shell/sidebar does not keep the old name after the user edits the signed-in account.
        var refreshed = signedIn with
        {
            Username = current.Username,
            NormalizedUsername = current.NormalizedUsername,
            DisplayName = current.DisplayName,
            IsActive = current.IsActive,
            RoleIsActive = current.RoleIsActive,
            RoleName = current.RoleName
        };
        // Routine route admission rereads the account. Preserve the actor snapshot and avoid a false
        // identity change when nothing visible or authorization-relevant has actually changed.
        if (refreshed == signedIn) return;
        SetIdentity(refreshed);
        Changed?.Invoke();
    }

    private void SetIdentity(UserAccount account)
    {
        User = account;
        Principal = BuildPrincipal(account, "LocalPassword");
    }

    internal static ClaimsPrincipal BuildPrincipal(UserAccount account, string authenticationType)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, account.Id), new(ClaimTypes.Name, account.DisplayName),
            new("account_id", account.Id), new("role_id", account.RoleId), new("role_name", account.RoleName),
        };
        claims.AddRange(account.Permissions.Where(PermissionClaimCatalog.IsKnown)
            .Select(permission => new Claim("permission", PermissionClaimCatalog.Key(permission))));
        return new(new ClaimsIdentity(claims, authenticationType, ClaimTypes.Name, "role_name"));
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
        if (displayName.Trim().Normalize(NormalizationForm.FormKC).Length > AccessPolicy.MaxDisplayNameLength)
            return $"Tên hiển thị không được vượt quá {AccessPolicy.MaxDisplayNameLength} ký tự.";
        var cleanUsername = AccessPolicy.CleanUsername(username);
        if (string.IsNullOrWhiteSpace(cleanUsername) || cleanUsername.Length < 3) return "Tên đăng nhập phải có ít nhất 3 ký tự.";
        if (cleanUsername.Length > AccessPolicy.MaxUsernameLength)
            return $"Tên đăng nhập không được vượt quá {AccessPolicy.MaxUsernameLength} ký tự.";
        if (string.IsNullOrWhiteSpace(password)) return "Vui lòng nhập mật khẩu.";
        return null;
    }
}

public sealed class UserAdministration : IUserAdministration
{
    private readonly IUserStore users;
    private readonly IRoleStore roles;
    private readonly IPasswordHasher passwords;
    private readonly AuthSession auth;

    public UserAdministration(IUserStore users, IRoleStore roles, IPasswordHasher passwords, AuthSession auth)
    { this.users = users; this.roles = roles; this.passwords = passwords; this.auth = auth; }

    public Task<IReadOnlyList<UserAccount>> AllAsync() { EnsureAuthorized(); return users.AllAsync(); }
    public Task<IReadOnlyList<RoleRecord>> ActiveRolesAsync() { EnsureAuthorized(); return ActiveRolesCore(); }
    private async Task<IReadOnlyList<RoleRecord>> ActiveRolesCore() => (await roles.AllAsync()).Where(x => x.IsActive).ToList();

    public async Task<AdministrationResult> SaveAsync(string? id, string displayName, string username, string? password,
        string roleId, bool active)
    {
        EnsureAuthorized();
        var all = await users.AllAsync();
        var existing = id is null ? null : all.FirstOrDefault(x => x.Id == id);
        var role = await roles.FindByIdAsync(roleId);
        if (role?.IsActive != true) return AdministrationResult.Fail("Vai trò không tồn tại hoặc đang bị vô hiệu hóa.");
        var normalized = AccessPolicy.NormalizeUsername(username);
        if (all.Any(x => x.NormalizedUsername == normalized && x.Id != id)) return AdministrationResult.Fail("Tên đăng nhập đã tồn tại.");
        var validation = AuthSession.ValidateCredentials(displayName, username, existing is null ? password ?? "" : string.IsNullOrEmpty(password) ? "unchanged-password" : password);
        if (validation is not null) return AdministrationResult.Fail(validation);
        var now = DateTimeOffset.Now;
        var account = new UserAccount(existing?.Id ?? Guid.NewGuid().ToString("N"), AccessPolicy.CleanUsername(username), normalized,
            displayName.Trim().Normalize(NormalizationForm.FormKC), role.Id, role.Name, role.IsActive,
            string.IsNullOrEmpty(password) ? existing!.PasswordHash : passwords.Hash(password), role.Claims,
            active, existing?.CreatedAt ?? now, now);
        var result = await users.SaveManagedAsync(account, auth.User!.Id, auth.User.Permissions);
        if (result.Success && account.Id == auth.User.Id) await auth.RefreshAsync();
        return result;
    }

    private void EnsureAuthorized() { if (!auth.HasPermission(PosPermission.UsersManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý người dùng."); }
}

public sealed class RoleAdministration(IRoleStore roles, AuthSession auth) : IRoleAdministration
{
    public Task<IReadOnlyList<RoleRecord>> AllAsync() { EnsureAuthorized(); return roles.AllAsync(); }
    public Task<int> AssignedAccountCountAsync(string roleId) { EnsureAuthorized(); return roles.AssignedAccountCountAsync(roleId); }

    public async Task<AdministrationResult> SaveAsync(string? id, string name, string description, bool active,
        IReadOnlySet<PosPermission> claims, bool confirmAccessReduction = false)
    {
        EnsureAuthorized();
        var clean = AccessPolicy.CleanRoleName(name);
        if (string.IsNullOrWhiteSpace(clean)) return AdministrationResult.Fail("Vui lòng nhập tên vai trò.");
        if (clean.Length > AccessPolicy.MaxRoleNameLength)
            return AdministrationResult.Fail($"Tên vai trò không được vượt quá {AccessPolicy.MaxRoleNameLength} ký tự.");
        var cleanDescription = description.Trim().Normalize(NormalizationForm.FormKC);
        if (cleanDescription.Length > AccessPolicy.MaxRoleDescriptionLength)
            return AdministrationResult.Fail($"Mô tả vai trò không được vượt quá {AccessPolicy.MaxRoleDescriptionLength} ký tự.");
        if (claims.Count == 0) return AdministrationResult.Fail("Vui lòng chọn ít nhất một quyền cho vai trò.");
        if (claims.Any(x => !PermissionClaimCatalog.IsKnown(x))) return AdministrationResult.Fail("Danh sách quyền chứa claim không được hỗ trợ.");
        var existing = id is null ? null : await roles.FindByIdAsync(id);
        if (claims.Except(existing?.Claims ?? new HashSet<PosPermission>()).Except(auth.User!.Permissions).Any())
            return AdministrationResult.Fail("Bạn không thể cấp quyền mà mình không có.");
        var now = DateTimeOffset.Now;
        var role = new RoleRecord(existing?.Id ?? Guid.NewGuid().ToString("N"), clean, AccessPolicy.NormalizeRoleName(clean),
            cleanDescription, active, claims.ToHashSet(), existing?.CreatedAt ?? now, now);
        return await roles.SaveManagedAsync(role, auth.User!.Id, auth.User.Permissions, confirmAccessReduction);
    }

    public Task<AdministrationResult> DeleteAsync(string roleId)
    {
        EnsureAuthorized();
        return roles.DeleteManagedAsync(roleId, auth.User!.Id, auth.User.Permissions);
    }

    private void EnsureAuthorized() { if (!auth.HasPermission(PosPermission.RolesManage)) throw new UnauthorizedAccessException("Tài khoản không có quyền quản lý vai trò."); }
}
