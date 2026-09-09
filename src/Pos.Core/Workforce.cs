using System.Globalization;
using System.Text;

namespace Pos.Core;

public enum AttendanceState { Working, OnBreak, Completed }

public sealed record AttendanceBreak(string Id, DateTimeOffset StartedAt, DateTimeOffset? EndedAt);

public sealed record AttendanceRecord(
    string Id,
    string UserId,
    string DisplayName,
    DateTimeOffset ClockedInAt,
    DateTimeOffset? ClockedOutAt,
    IReadOnlyList<AttendanceBreak> Breaks,
    string? ScheduledShiftId,
    AttendanceState State,
    int Version,
    string DeviceId,
    DateTimeOffset UpdatedAt)
{
    public TimeSpan WorkedDuration(DateTimeOffset now)
    {
        var end = ClockedOutAt ?? now;
        var breaks = Breaks.Sum(x => Math.Max(0, ((x.EndedAt ?? now) - x.StartedAt).TotalMinutes));
        return TimeSpan.FromMinutes(Math.Max(0, (end - ClockedInAt).TotalMinutes - breaks));
    }
}

public sealed record ScheduledWorkShift(
    string Id,
    string UserId,
    string DisplayName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string Note,
    int Version,
    string DeviceId,
    DateTimeOffset UpdatedAt)
{
    public bool CrossesMidnight => StartsAt.Date != EndsAt.Date;
    public bool Overlaps(ScheduledWorkShift other) => UserId == other.UserId && StartsAt < other.EndsAt && other.StartsAt < EndsAt;
}

public sealed record WorkforceAuditEvent(
    string Id, string Action, string EntityType, string EntityId, string ActorId, string ActorName,
    DateTimeOffset Timestamp, string Reason, string SafeSummary);

public sealed record ScheduleSaveResult(bool Success, ScheduledWorkShift? Shift = null, IReadOnlyList<ScheduledWorkShift>? Conflicts = null, string? Error = null)
{
    public static ScheduleSaveResult Fail(string error, IReadOnlyList<ScheduledWorkShift>? conflicts = null) => new(false, null, conflicts, error);
}

public sealed record WorkforceReportRow(
    string UserId, string DisplayName, TimeSpan Worked, int LateMinutes, int OrderCount, decimal Revenue, int AttendanceCount);

public interface IWorkforceStore
{
    Task<AttendanceRecord?> ActiveAsync(string userId, CancellationToken cancellationToken = default);
    Task<AttendanceRecord> ClockInAsync(UserAccount actor, DateTimeOffset timestamp, string deviceId, CancellationToken cancellationToken = default);
    Task<AttendanceRecord> StartBreakAsync(UserAccount actor, DateTimeOffset timestamp, CancellationToken cancellationToken = default);
    Task<AttendanceRecord> EndBreakAsync(UserAccount actor, DateTimeOffset timestamp, CancellationToken cancellationToken = default);
    Task<AttendanceRecord> ClockOutAsync(UserAccount actor, DateTimeOffset timestamp, CancellationToken cancellationToken = default);
    Task<AttendanceRecord> CorrectAsync(string attendanceId, DateTimeOffset clockIn, DateTimeOffset clockOut, int expectedVersion, UserAccount actor, string reason, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AttendanceRecord>> AttendanceAsync(DateTimeOffset from, DateTimeOffset to, UserAccount actor, CancellationToken cancellationToken = default);
    Task<ScheduleSaveResult> SaveScheduleAsync(ScheduledWorkShift shift, int? expectedVersion, UserAccount actor, string reason, bool overrideOverlap = false, CancellationToken cancellationToken = default);
    Task<ScheduleSaveResult> SwapAsync(string firstId, int firstVersion, string secondId, int secondVersion, UserAccount actor, string reason, bool overrideOverlap = false, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ScheduledWorkShift>> ScheduleAsync(DateTimeOffset from, DateTimeOffset to, UserAccount actor, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WorkforceAuditEvent>> AuditAsync(UserAccount actor, int limit = 100, CancellationToken cancellationToken = default);
    Task<int> PurgeAsync(DateTimeOffset before, UserAccount actor, string reason, CancellationToken cancellationToken = default);
}

public sealed class WorkforceReportService(IWorkforceStore workforce, IOrderStore orders, TimeProvider? clock = null)
{
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    public async Task<IReadOnlyList<WorkforceReportRow>> BuildAsync(DateOnly from, DateOnly to, UserAccount actor, CancellationToken cancellationToken = default)
    {
        if (to < from || to.DayNumber - from.DayNumber > 366) throw new InvalidOperationException("Khoảng báo cáo phải từ 1 đến 366 ngày.");
        var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue), TimeZoneInfo.Local.GetUtcOffset(from.ToDateTime(TimeOnly.MinValue)));
        var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeZoneInfo.Local.GetUtcOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue)));
        var attendance = await workforce.AttendanceAsync(start, end, actor, cancellationToken);
        var schedule = await workforce.ScheduleAsync(start.AddDays(-1), end.AddDays(1), actor, cancellationToken);
        var allOrders = new List<Order>();
        for (var day = from; day <= to; day = day.AddDays(1)) allOrders.AddRange(await orders.ByDateAsync(day));
        return attendance.GroupBy(x => new { x.UserId, x.DisplayName }).Select(group =>
        {
            var records = group.ToList();
            var intervals = records.Select(x => (Start: x.ClockedInAt, End: x.ClockedOutAt ?? _clock.GetUtcNow())).ToList();
            var matchedOrders = allOrders.Where(x => x.CashierId == group.Key.UserId && intervals.Any(i => x.PlacedAt >= i.Start && x.PlacedAt <= i.End)).DistinctBy(x => x.Code).ToList();
            var late = records.Sum(record =>
            {
                var planned = !string.IsNullOrWhiteSpace(record.ScheduledShiftId)
                    ? schedule.FirstOrDefault(x => x.Id == record.ScheduledShiftId)
                    : schedule.Where(x => x.UserId == record.UserId && x.StartsAt.Date == record.ClockedInAt.Date)
                        .OrderBy(x => Math.Abs((x.StartsAt - record.ClockedInAt).TotalMinutes)).FirstOrDefault();
                return planned is null ? 0 : Math.Max(0, (int)Math.Floor((record.ClockedInAt - planned.StartsAt).TotalMinutes));
            });
            return new WorkforceReportRow(group.Key.UserId, group.Key.DisplayName,
                TimeSpan.FromMinutes(records.Sum(x => x.WorkedDuration(_clock.GetUtcNow()).TotalMinutes)), late,
                matchedOrders.Count, matchedOrders.Where(x => x.Status == OrderStatus.Paid).Sum(x => x.Total), records.Count);
        }).OrderBy(x => x.DisplayName).ToList();
    }

    public static string ExportCsv(IEnumerable<WorkforceReportRow> rows, UserAccount actor)
    {
        if (!actor.Permissions.Contains(PosPermission.WorkforceExport)) throw new UnauthorizedAccessException("Tài khoản không có quyền xuất dữ liệu nhân sự.");
        static string Cell(string value) => $"\"{value.Replace("\"", "\"\"")}\"";
        var sb = new StringBuilder("Nhân viên,Giờ làm,Phút đi muộn,Số đơn,Doanh thu,Số lượt chấm công\r\n");
        foreach (var row in rows) sb.AppendLine(string.Join(',', Cell(row.DisplayName), row.Worked.TotalHours.ToString("0.##", CultureInfo.InvariantCulture), row.LateMinutes, row.OrderCount, row.Revenue.ToString("0", CultureInfo.InvariantCulture), row.AttendanceCount));
        return sb.ToString();
    }
}

public static class WorkforceRules
{
    public static void Require(UserAccount actor, PosPermission permission, string message)
    {
        if (!actor.IsActive || !actor.RoleIsActive || !actor.Permissions.Contains(permission)) throw new UnauthorizedAccessException(message);
    }

    public static string Reason(string reason)
    {
        var value = reason.Trim();
        if (value.Length < 3 || value.Length > 300) throw new InvalidOperationException("Lý do phải từ 3 đến 300 ký tự.");
        return value;
    }

    public static ScheduledWorkShift Validate(ScheduledWorkShift shift)
    {
        if (string.IsNullOrWhiteSpace(shift.UserId) || string.IsNullOrWhiteSpace(shift.DisplayName)) throw new InvalidOperationException("Nhân viên là bắt buộc.");
        if (shift.EndsAt <= shift.StartsAt || shift.EndsAt - shift.StartsAt > TimeSpan.FromHours(24)) throw new InvalidOperationException("Ca lịch phải có thời lượng lớn hơn 0 và không quá 24 giờ.");
        return shift with { Note = shift.Note.Trim(), Version = Math.Max(1, shift.Version), DeviceId = string.IsNullOrWhiteSpace(shift.DeviceId) ? Environment.MachineName : shift.DeviceId.Trim() };
    }
}
