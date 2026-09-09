using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("attendance_records")]
internal sealed class AttendanceRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string UserId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    [Indexed] public string ClockedInAt { get; set; } = "";
    [Indexed] public string ClockedOutAt { get; set; } = "";
    public string BreaksJson { get; set; } = "[]";
    public string ScheduledShiftId { get; set; } = "";
    [Indexed] public int State { get; set; }
    public int Version { get; set; }
    public string DeviceId { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("scheduled_work_shifts")]
internal sealed class ScheduledWorkShiftRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string UserId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    [Indexed] public string StartsAt { get; set; } = "";
    [Indexed] public string EndsAt { get; set; } = "";
    public string Note { get; set; } = "";
    public int Version { get; set; }
    public string DeviceId { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
}

[Table("workforce_audit_events")]
internal sealed class WorkforceAuditRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string Action { get; set; } = "";
    [Indexed] public string EntityType { get; set; } = "";
    [Indexed] public string EntityId { get; set; } = "";
    [Indexed] public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    [Indexed] public string Timestamp { get; set; } = "";
    public string Reason { get; set; } = "";
    public string SafeSummary { get; set; } = "";
}

public sealed class SqliteWorkforceStore(string databasePath) : IWorkforceStore, IDisposable
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<AttendanceRecord?> ActiveAsync(string userId, CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        var rows = await _db.Table<AttendanceRow>().Where(x => x.UserId == userId && x.State != (int)AttendanceState.Completed).ToListAsync();
        return rows.OrderByDescending(x => x.ClockedInAt).Select(FromRow).FirstOrDefault();
    }

    public async Task<AttendanceRecord> ClockInAsync(UserAccount actor, DateTimeOffset timestamp, string deviceId, CancellationToken cancellationToken = default)
    {
        WorkforceRules.Require(actor, PosPermission.AttendanceClock, "Tài khoản không có quyền chấm công.");
        await ReadyAsync();
        var schedule = (await ScheduleInternalAsync(timestamp.AddHours(-24), timestamp.AddHours(24)))
            .Where(x => x.UserId == actor.Id && timestamp >= x.StartsAt.AddHours(-4) && timestamp <= x.EndsAt).OrderBy(x => Math.Abs((x.StartsAt - timestamp).TotalMinutes)).FirstOrDefault();
        var record = new AttendanceRecord(Guid.NewGuid().ToString("N"), actor.Id, actor.DisplayName, timestamp, null, [], schedule?.Id,
            AttendanceState.Working, 1, string.IsNullOrWhiteSpace(deviceId) ? Environment.MachineName : deviceId.Trim(), timestamp);
        try
        {
            await _db.RunInTransactionAsync(connection =>
            {
                if (connection.Table<AttendanceRow>().Any(x => x.UserId == actor.Id && x.State != (int)AttendanceState.Completed))
                    throw new InvalidOperationException("Nhân viên đã chấm vào và chưa chấm ra.");
                connection.Insert(ToRow(record));
                connection.Insert(Audit("ClockIn", "Attendance", record.Id, actor, timestamp, "Tự chấm công", $"Vào ca {timestamp:dd/MM HH:mm}"));
            });
        }
        catch (SQLiteException ex) when (ex.Result == SQLite3.Result.Constraint) { throw new InvalidOperationException("Không thể ghi chấm công trùng."); }
        return record;
    }

    public Task<AttendanceRecord> StartBreakAsync(UserAccount actor, DateTimeOffset timestamp, CancellationToken cancellationToken = default) =>
        MutateActiveAsync(actor, timestamp, "BreakStart", record => record.State != AttendanceState.Working
            ? throw new InvalidOperationException("Chỉ có thể bắt đầu nghỉ khi đang làm việc.")
            : record with { Breaks = [.. record.Breaks, new AttendanceBreak(Guid.NewGuid().ToString("N"), timestamp, null)], State = AttendanceState.OnBreak }, "Bắt đầu nghỉ");

    public Task<AttendanceRecord> EndBreakAsync(UserAccount actor, DateTimeOffset timestamp, CancellationToken cancellationToken = default) =>
        MutateActiveAsync(actor, timestamp, "BreakEnd", record => record.State != AttendanceState.OnBreak || record.Breaks.LastOrDefault()?.EndedAt is not null
            ? throw new InvalidOperationException("Không có lượt nghỉ đang mở.")
            : record with { Breaks = [.. record.Breaks.Take(record.Breaks.Count - 1), record.Breaks[^1] with { EndedAt = timestamp }], State = AttendanceState.Working }, "Kết thúc nghỉ");

    public Task<AttendanceRecord> ClockOutAsync(UserAccount actor, DateTimeOffset timestamp, CancellationToken cancellationToken = default) =>
        MutateActiveAsync(actor, timestamp, "ClockOut", record => record.State == AttendanceState.OnBreak
            ? throw new InvalidOperationException("Hãy kết thúc giờ nghỉ trước khi chấm ra.")
            : timestamp <= record.ClockedInAt ? throw new InvalidOperationException("Giờ chấm ra phải sau giờ chấm vào.")
            : record with { ClockedOutAt = timestamp, State = AttendanceState.Completed }, "Chấm ra");

    public async Task<AttendanceRecord> CorrectAsync(string attendanceId, DateTimeOffset clockIn, DateTimeOffset clockOut, int expectedVersion, UserAccount actor, string reason, CancellationToken cancellationToken = default)
    {
        WorkforceRules.Require(actor, PosPermission.AttendanceManage, "Tài khoản không có quyền sửa công.");
        reason = WorkforceRules.Reason(reason);
        if (clockOut <= clockIn || clockOut - clockIn > TimeSpan.FromHours(36)) throw new InvalidOperationException("Khoảng chấm công không hợp lệ.");
        await ReadyAsync();
        AttendanceRecord? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<AttendanceRow>(attendanceId) ?? throw new InvalidOperationException("Không tìm thấy lượt chấm công.");
            if (row.Version != expectedVersion) throw new InvalidOperationException("Dữ liệu đã thay đổi trên thiết bị khác; hãy tải lại trước khi sửa.");
            var current = FromRow(row);
            result = current with { ClockedInAt = clockIn, ClockedOutAt = clockOut, State = AttendanceState.Completed, Version = current.Version + 1, UpdatedAt = DateTimeOffset.Now };
            connection.Update(ToRow(result));
            connection.Insert(Audit("Correct", "Attendance", attendanceId, actor, result.UpdatedAt, reason, $"Sửa công {current.ClockedInAt:O} → {clockIn:O}; {current.ClockedOutAt:O} → {clockOut:O}"));
        });
        return result!;
    }

    public async Task<IReadOnlyList<AttendanceRecord>> AttendanceAsync(DateTimeOffset from, DateTimeOffset to, UserAccount actor, CancellationToken cancellationToken = default)
    {
        WorkforceRules.Require(actor, PosPermission.AttendanceView, "Tài khoản không có quyền xem dữ liệu nhân sự.");
        if (to <= from || to - from > TimeSpan.FromDays(367)) throw new InvalidOperationException("Khoảng tra cứu không hợp lệ.");
        await ReadyAsync();
        var rows = await _db.Table<AttendanceRow>().ToListAsync();
        return rows.Select(FromRow).Where(x => x.ClockedInAt < to && (x.ClockedOutAt is null || x.ClockedOutAt >= from))
            .OrderByDescending(x => x.ClockedInAt).ToList();
    }

    public async Task<ScheduleSaveResult> SaveScheduleAsync(ScheduledWorkShift shift, int? expectedVersion, UserAccount actor, string reason, bool overrideOverlap = false, CancellationToken cancellationToken = default)
    {
        WorkforceRules.Require(actor, PosPermission.ScheduleManage, "Tài khoản không có quyền xếp lịch.");
        reason = WorkforceRules.Reason(reason);
        shift = WorkforceRules.Validate(shift);
        await ReadyAsync();
        var conflicts = (await ScheduleInternalAsync(shift.StartsAt.AddDays(-1), shift.EndsAt.AddDays(1))).Where(x => x.Id != shift.Id && x.Overlaps(shift)).ToList();
        if (conflicts.Count > 0 && !overrideOverlap) return ScheduleSaveResult.Fail("Lịch bị trùng; cần xác nhận ghi đè kèm lý do.", conflicts);
        ScheduledWorkShift? saved = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var existing = connection.Find<ScheduledWorkShiftRow>(shift.Id);
            if (existing is not null && expectedVersion != existing.Version) throw new InvalidOperationException("Lịch đã thay đổi trên thiết bị khác; hãy tải lại.");
            if (existing is null && expectedVersion is not null) throw new InvalidOperationException("Lịch không còn tồn tại.");
            saved = shift with { Version = (existing?.Version ?? 0) + 1, UpdatedAt = DateTimeOffset.Now };
            connection.InsertOrReplace(ToRow(saved));
            connection.Insert(Audit(conflicts.Count > 0 ? "ScheduleOverlapOverride" : existing is null ? "ScheduleCreate" : "ScheduleUpdate", "Schedule", saved.Id, actor, saved.UpdatedAt, reason, $"{saved.DisplayName} · {saved.StartsAt:dd/MM HH:mm}-{saved.EndsAt:dd/MM HH:mm}"));
        });
        return new(true, saved, conflicts);
    }

    public async Task<ScheduleSaveResult> SwapAsync(string firstId, int firstVersion, string secondId, int secondVersion, UserAccount actor, string reason, bool overrideOverlap = false, CancellationToken cancellationToken = default)
    {
        WorkforceRules.Require(actor, PosPermission.ScheduleManage, "Tài khoản không có quyền đổi ca.");
        reason = WorkforceRules.Reason(reason);
        await ReadyAsync();
        var all = await ScheduleInternalAsync(DateTimeOffset.MinValue, DateTimeOffset.MaxValue);
        var first = all.FirstOrDefault(x => x.Id == firstId) ?? throw new InvalidOperationException("Không tìm thấy ca thứ nhất.");
        var second = all.FirstOrDefault(x => x.Id == secondId) ?? throw new InvalidOperationException("Không tìm thấy ca thứ hai.");
        if (first.Id == second.Id || first.UserId == second.UserId) throw new InvalidOperationException("Hãy chọn hai ca của hai nhân viên khác nhau.");
        if (first.Version != firstVersion || second.Version != secondVersion) throw new InvalidOperationException("Lịch đã thay đổi; hãy tải lại trước khi đổi ca.");
        var swappedFirst = first with { UserId = second.UserId, DisplayName = second.DisplayName };
        var swappedSecond = second with { UserId = first.UserId, DisplayName = first.DisplayName };
        var conflicts = all.Where(x => x.Id != firstId && x.Id != secondId && (x.Overlaps(swappedFirst) || x.Overlaps(swappedSecond))).ToList();
        if (conflicts.Count > 0 && !overrideOverlap) return ScheduleSaveResult.Fail("Đổi ca gây trùng lịch; cần xác nhận ghi đè.", conflicts);
        var now = DateTimeOffset.Now;
        await _db.RunInTransactionAsync(connection =>
        {
            var a = connection.Find<ScheduledWorkShiftRow>(firstId); var b = connection.Find<ScheduledWorkShiftRow>(secondId);
            if (a?.Version != firstVersion || b?.Version != secondVersion) throw new InvalidOperationException("Lịch đã thay đổi; hãy tải lại.");
            connection.Update(ToRow(swappedFirst with { Version = firstVersion + 1, UpdatedAt = now }));
            connection.Update(ToRow(swappedSecond with { Version = secondVersion + 1, UpdatedAt = now }));
            connection.Insert(Audit(conflicts.Count > 0 ? "ScheduleSwapOverride" : "ScheduleSwap", "Schedule", $"{firstId}:{secondId}", actor, now, reason, $"{first.DisplayName} ⇄ {second.DisplayName}"));
        });
        return new(true, null, conflicts);
    }

    public async Task<IReadOnlyList<ScheduledWorkShift>> ScheduleAsync(DateTimeOffset from, DateTimeOffset to, UserAccount actor, CancellationToken cancellationToken = default)
    {
        WorkforceRules.Require(actor, PosPermission.AttendanceView, "Tài khoản không có quyền xem lịch nhân sự.");
        await ReadyAsync();
        return await ScheduleInternalAsync(from, to);
    }

    public async Task<IReadOnlyList<WorkforceAuditEvent>> AuditAsync(UserAccount actor, int limit = 100, CancellationToken cancellationToken = default)
    {
        WorkforceRules.Require(actor, PosPermission.AttendanceManage, "Tài khoản không có quyền xem audit nhân sự.");
        await ReadyAsync();
        var rows = await _db.Table<WorkforceAuditRow>().OrderByDescending(x => x.Timestamp).Take(Math.Clamp(limit, 1, 500)).ToListAsync();
        return rows.Select(FromRow).ToList();
    }

    public async Task<int> PurgeAsync(DateTimeOffset before, UserAccount actor, string reason, CancellationToken cancellationToken = default)
    {
        WorkforceRules.Require(actor, PosPermission.AttendanceManage, "Tài khoản không có quyền áp dụng retention.");
        reason = WorkforceRules.Reason(reason);
        await ReadyAsync();
        var rows = (await _db.Table<AttendanceRow>().Where(x => x.State == (int)AttendanceState.Completed && x.ClockedOutAt != "").ToListAsync())
            .Where(x => DateTimeOffset.Parse(x.ClockedOutAt) < before).ToList();
        if (rows.Count == 0) return 0;
        await _db.RunInTransactionAsync(connection =>
        {
            foreach (var row in rows) connection.Delete(row);
            connection.Insert(Audit("RetentionPurge", "Attendance", "batch", actor, DateTimeOffset.Now, reason, $"Đã xóa {rows.Count} lượt trước {before:yyyy-MM-dd}"));
        });
        return rows.Count;
    }

    private async Task<AttendanceRecord> MutateActiveAsync(UserAccount actor, DateTimeOffset timestamp, string action, Func<AttendanceRecord, AttendanceRecord> mutation, string summary)
    {
        WorkforceRules.Require(actor, PosPermission.AttendanceClock, "Tài khoản không có quyền chấm công.");
        await ReadyAsync();
        AttendanceRecord? result = null;
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Table<AttendanceRow>().Where(x => x.UserId == actor.Id && x.State != (int)AttendanceState.Completed).OrderByDescending(x => x.ClockedInAt).FirstOrDefault()
                ?? throw new InvalidOperationException("Chưa có lượt chấm công đang mở.");
            var current = FromRow(row);
            result = mutation(current) with { Version = current.Version + 1, UpdatedAt = timestamp };
            connection.Update(ToRow(result));
            connection.Insert(Audit(action, "Attendance", result.Id, actor, timestamp, "Tự chấm công", summary));
        });
        return result!;
    }

    private async Task<IReadOnlyList<ScheduledWorkShift>> ScheduleInternalAsync(DateTimeOffset from, DateTimeOffset to)
    {
        var rows = await _db.Table<ScheduledWorkShiftRow>().ToListAsync();
        return rows.Select(FromRow).Where(x => x.StartsAt < to && x.EndsAt > from).OrderBy(x => x.StartsAt).ToList();
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<AttendanceRow>();
        await _db.CreateTableAsync<ScheduledWorkShiftRow>();
        await _db.CreateTableAsync<WorkforceAuditRow>();
        _ready = true;
    }

    private static AttendanceRow ToRow(AttendanceRecord x) => new() { Id = x.Id, UserId = x.UserId, DisplayName = x.DisplayName, ClockedInAt = x.ClockedInAt.ToString("O"), ClockedOutAt = x.ClockedOutAt?.ToString("O") ?? "", BreaksJson = JsonSerializer.Serialize(x.Breaks), ScheduledShiftId = x.ScheduledShiftId ?? "", State = (int)x.State, Version = x.Version, DeviceId = x.DeviceId, UpdatedAt = x.UpdatedAt.ToString("O") };
    private static AttendanceRecord FromRow(AttendanceRow x) => new(x.Id, x.UserId, x.DisplayName, DateTimeOffset.Parse(x.ClockedInAt), string.IsNullOrEmpty(x.ClockedOutAt) ? null : DateTimeOffset.Parse(x.ClockedOutAt), JsonSerializer.Deserialize<List<AttendanceBreak>>(x.BreaksJson) ?? [], string.IsNullOrEmpty(x.ScheduledShiftId) ? null : x.ScheduledShiftId, (AttendanceState)x.State, x.Version, x.DeviceId, DateTimeOffset.Parse(x.UpdatedAt));
    private static ScheduledWorkShiftRow ToRow(ScheduledWorkShift x) => new() { Id = x.Id, UserId = x.UserId, DisplayName = x.DisplayName, StartsAt = x.StartsAt.ToString("O"), EndsAt = x.EndsAt.ToString("O"), Note = x.Note, Version = x.Version, DeviceId = x.DeviceId, UpdatedAt = x.UpdatedAt.ToString("O") };
    private static ScheduledWorkShift FromRow(ScheduledWorkShiftRow x) => new(x.Id, x.UserId, x.DisplayName, DateTimeOffset.Parse(x.StartsAt), DateTimeOffset.Parse(x.EndsAt), x.Note, x.Version, x.DeviceId, DateTimeOffset.Parse(x.UpdatedAt));
    private static WorkforceAuditRow Audit(string action, string type, string id, UserAccount actor, DateTimeOffset at, string reason, string summary) => new() { Id = Guid.NewGuid().ToString("N"), Action = action, EntityType = type, EntityId = id, ActorId = actor.Id, ActorName = actor.DisplayName, Timestamp = at.ToString("O"), Reason = reason, SafeSummary = summary };
    private static WorkforceAuditEvent FromRow(WorkforceAuditRow x) => new(x.Id, x.Action, x.EntityType, x.EntityId, x.ActorId, x.ActorName, DateTimeOffset.Parse(x.Timestamp), x.Reason, x.SafeSummary);
    public void Dispose() => _db.CloseAsync().GetAwaiter().GetResult();
}
