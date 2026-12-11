using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record WorkforceChoiceItem(string Id, string Label);

public sealed partial record WorkforceSummaryCardRow(
    string UserId,
    string DisplayName,
    string WorkedHoursText,
    string MetricsText);

public sealed partial record WorkforceScheduleRow(
    string Id,
    string DisplayName,
    string WindowVersionText,
    bool CrossesMidnight,
    string Note,
    bool HasNote,
    ScheduledWorkShift Shift);

public sealed partial record WorkforceAttendanceRow(
    string Id,
    string DisplayName,
    string WindowWorkedText,
    bool CanCorrect,
    AttendanceRecord Record);

public sealed partial record WorkforceAuditRow(
    string Id,
    string SummaryLine);

[ReactiveBindable]
public sealed partial class WorkforceModel
{
    private readonly IWorkforceStore _workforce;
    private readonly WorkforceReportService _reports;
    private readonly IUserStore _users;
    private readonly IPosSession _auth;
    private readonly ISettingsStore _settings;

    private IReadOnlyList<UserAccount> _rawUsers = [];
    private IReadOnlyList<ScheduledWorkShift> _rawSchedule = [];
    private IReadOnlyList<WorkforceReportRow> _rawReport = [];
    private AttendanceRecord? _active;
    private AttendanceRecord? _correcting;

    public WorkforceModel(
        IWorkforceStore workforce,
        WorkforceReportService reports,
        IUserStore users,
        IPosSession auth,
        ISettingsStore settings)
    {
        _workforce = workforce ?? throw new ArgumentNullException(nameof(workforce));
        _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<bool> FeatureEnabled => State<bool>.Value(this, () => true);
    public IState<string> FeedbackMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeedbackIsError => State<bool>.Value(this, () => false);

    public IState<bool> CanView => State<bool>.Value(this, () => false);
    public IState<bool> CanManage => State<bool>.Value(this, () => false);
    public IState<bool> CanSchedule => State<bool>.Value(this, () => false);
    public IState<bool> CanExport => State<bool>.Value(this, () => false);

    // Personal clock
    public IState<string> ClockStatus => State<string>.Value(this, () => "Chưa chấm vào.");
    public IState<bool> CanClockIn => State<bool>.Value(this, () => true);
    public IState<bool> CanStartBreak => State<bool>.Value(this, () => false);
    public IState<bool> CanEndBreak => State<bool>.Value(this, () => false);
    public IState<bool> CanClockOut => State<bool>.Value(this, () => false);
    public IState<string> ActiveVersionWorkedText => State<string>.Value(this, () => string.Empty);

    // Manager filter
    public IState<string> FromDateInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today.AddDays(-7)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> ToDateInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today.AddDays(7)).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    [Value] public IState<IImmutableList<WorkforceChoiceItem>> UserChoices => State.Value(this, () => (IImmutableList<WorkforceChoiceItem>)ImmutableList<WorkforceChoiceItem>.Empty);
    [Value] public IState<IImmutableList<WorkforceChoiceItem>> ScheduleChoices => State.Value(this, () => (IImmutableList<WorkforceChoiceItem>)ImmutableList<WorkforceChoiceItem>.Empty);
    [Value] public IState<IImmutableList<WorkforceSummaryCardRow>> ReportCards => State.Value(this, () => (IImmutableList<WorkforceSummaryCardRow>)ImmutableList<WorkforceSummaryCardRow>.Empty);
    [Value] public IState<IImmutableList<WorkforceScheduleRow>> Schedules => State.Value(this, () => (IImmutableList<WorkforceScheduleRow>)ImmutableList<WorkforceScheduleRow>.Empty);
    [Value] public IState<IImmutableList<WorkforceAttendanceRow>> Attendance => State.Value(this, () => (IImmutableList<WorkforceAttendanceRow>)ImmutableList<WorkforceAttendanceRow>.Empty);
    [Value] public IState<IImmutableList<WorkforceAuditRow>> Audits => State.Value(this, () => (IImmutableList<WorkforceAuditRow>)ImmutableList<WorkforceAuditRow>.Empty);

    // Swap shifts
    public IState<bool> CanShowSwap => State<bool>.Value(this, () => false);
    public IState<string> SwapFirstInput => State<string>.Value(this, () => string.Empty);
    public IState<string> SwapSecondInput => State<string>.Value(this, () => string.Empty);
    public IState<string> SwapReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> PendingSwapConflict => State<bool>.Value(this, () => false);
    public IState<string> SwapButtonText => State<string>.Value(this, () => "Đổi ca");

    // Retention purge
    public IState<string> RetentionBeforeInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).AddYears(-2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> RetentionReasonInput => State<string>.Value(this, () => string.Empty);

    // Schedule editor overlay
    public IState<bool> IsScheduleEditorOpen => State<bool>.Value(this, () => false);
    public IState<string> ScheduleUserInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ScheduleStartDateInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> ScheduleStartTimeInput => State<string>.Value(this, () => "08:00");
    public IState<string> ScheduleEndDateInput => State<string>.Value(this, () => DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    public IState<string> ScheduleEndTimeInput => State<string>.Value(this, () => "16:00");
    public IState<string> ScheduleNoteInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ScheduleReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> PendingScheduleConflict => State<bool>.Value(this, () => false);
    public IState<string> ScheduleConflictText => State<string>.Value(this, () => string.Empty);
    public IState<string> ScheduleUserError => State<string>.Value(this, () => string.Empty);
    public IState<string> ScheduleStartDateError => State<string>.Value(this, () => string.Empty);
    public IState<string> ScheduleStartTimeError => State<string>.Value(this, () => string.Empty);
    public IState<string> ScheduleEndDateError => State<string>.Value(this, () => string.Empty);
    public IState<string> ScheduleEndTimeError => State<string>.Value(this, () => string.Empty);
    public IState<string> ScheduleReasonError => State<string>.Value(this, () => string.Empty);
    public IState<string> ScheduleFormError => State<string>.Value(this, () => string.Empty);

    // Attendance correction overlay
    public IState<bool> IsCorrectionOpen => State<bool>.Value(this, () => false);
    public IState<string> CorrectInDateInput => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectInTimeInput => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectOutDateInput => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectOutTimeInput => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectReasonInput => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectInDateError => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectInTimeError => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectOutDateError => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectOutTimeError => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectReasonError => State<string>.Value(this, () => string.Empty);
    public IState<string> CorrectFormError => State<string>.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        var toggles = await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false);
        await FeatureEnabled.SetAsync(toggles.WorkforceEnabled, ct);

        await CanView.SetAsync(_auth.HasPermission(PosPermission.AttendanceView), ct);
        await CanManage.SetAsync(_auth.HasPermission(PosPermission.AttendanceManage), ct);
        await CanSchedule.SetAsync(_auth.HasPermission(PosPermission.ScheduleManage), ct);
        await CanExport.SetAsync(_auth.HasPermission(PosPermission.WorkforceExport), ct);

        _rawUsers = await _users.AllAsync().ConfigureAwait(false);
        var activeUsers = _rawUsers.Where(x => x.IsActive).Select(x => new WorkforceChoiceItem(x.Id, x.DisplayName)).ToImmutableList();
        await UserChoices.UpdateAsync(_ => activeUsers, ct);
        await LoadAsync(ct);
    }

    public async ValueTask LoadAsync(CancellationToken ct = default)
    {
        if (_auth.User is null) return;
        try
        {
            _active = await _workforce.ActiveAsync(_auth.User.Id, ct).ConfigureAwait(false);
            await UpdateClockStateAsync(ct);
            if (_auth.HasPermission(PosPermission.AttendanceView))
                await LoadManagerDataCoreAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async ValueTask LoadManagerDataAsync(CancellationToken ct = default)
        => await LoadManagerDataCoreAsync(ct);

    private async Task LoadManagerDataCoreAsync(CancellationToken ct)
    {
        if (_auth.User is null || !_auth.HasPermission(PosPermission.AttendanceView)) return;
        try
        {
            DateOnly from = default, to = default;
            if (!DateOnly.TryParse(await FromDateInput, CultureInfo.InvariantCulture, out from)
                || !DateOnly.TryParse(await ToDateInput, CultureInfo.InvariantCulture, out to))
                throw new InvalidOperationException("Khoảng ngày không hợp lệ.");

            var fromAt = At(from, TimeOnly.MinValue);
            var toAt = At(to.AddDays(1), TimeOnly.MinValue);

            var rawAttendance = await _workforce.AttendanceAsync(fromAt, toAt, _auth.User, ct).ConfigureAwait(false);
            _rawSchedule = await _workforce.ScheduleAsync(fromAt, toAt, _auth.User, ct).ConfigureAwait(false);
            _rawReport = await _reports.BuildAsync(from, to, _auth.User, ct).ConfigureAwait(false);
            var rawAudits = _auth.HasPermission(PosPermission.AttendanceManage)
                ? await _workforce.AuditAsync(_auth.User, cancellationToken: ct).ConfigureAwait(false)
                : [];

            var canManage = _auth.HasPermission(PosPermission.AttendanceManage);
            var canSchedule = _auth.HasPermission(PosPermission.ScheduleManage);

            await ReportCards.UpdateAsync(_ => _rawReport.Select(r => new WorkforceSummaryCardRow(
                r.UserId,
                r.DisplayName,
                $"{r.Worked.TotalHours:0.##} giờ",
                $"{r.OrderCount} đơn · {Money.Format(r.Revenue)} · muộn {r.LateMinutes} phút")).ToImmutableList(), ct);

            await Schedules.UpdateAsync(_ => _rawSchedule.Select(s => new WorkforceScheduleRow(
                s.Id,
                s.DisplayName,
                $"{s.StartsAt.ToLocalTime():dd/MM HH:mm} → {s.EndsAt.ToLocalTime():dd/MM HH:mm} · v{s.Version}",
                s.CrossesMidnight,
                s.Note,
                !string.IsNullOrWhiteSpace(s.Note),
                s)).ToImmutableList(), ct);

            await Attendance.UpdateAsync(_ => rawAttendance.Select(a => new WorkforceAttendanceRow(
                a.Id,
                a.DisplayName,
                $"{a.ClockedInAt.ToLocalTime():dd/MM HH:mm} → {(a.ClockedOutAt?.ToLocalTime().ToString("dd/MM HH:mm") ?? "Đang mở")} · {WorkedText(a)}",
                canManage && a.ClockedOutAt is not null,
                a)).ToImmutableList(), ct);

            await Audits.UpdateAsync(_ => rawAudits.Select(a => new WorkforceAuditRow(
                a.Id,
                $"{a.Action} · {a.Timestamp.ToLocalTime():dd/MM/yyyy HH:mm} · {a.ActorName} — {a.SafeSummary}" +
                (string.IsNullOrWhiteSpace(a.Reason) ? string.Empty : $" · {a.Reason}"))).ToImmutableList(), ct);

            var schChoices = _rawSchedule.Select(x => new WorkforceChoiceItem(x.Id, $"{x.DisplayName} · {x.StartsAt.ToLocalTime():dd/MM HH:mm}")).ToImmutableList();
            await ScheduleChoices.UpdateAsync(_ => schChoices, ct);
            await CanShowSwap.SetAsync(canSchedule && _rawSchedule.Count >= 2, ct);
            if (schChoices.Count >= 2)
            {
                if (string.IsNullOrEmpty(await SwapFirstInput)) await SwapFirstInput.UpdateAsync(_ => schChoices[0].Id, ct);
                if (string.IsNullOrEmpty(await SwapSecondInput)) await SwapSecondInput.UpdateAsync(_ => schChoices[1].Id, ct);
            }
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // Clock actions
    public ValueTask ClockInAsync(CancellationToken ct = default)
        => RunClockAsync(() => _workforce.ClockInAsync(_auth.User!, DateTimeOffset.Now, Environment.MachineName, ct), ct);

    public ValueTask StartBreakAsync(CancellationToken ct = default)
        => RunClockAsync(() => _workforce.StartBreakAsync(_auth.User!, DateTimeOffset.Now, ct), ct);

    public ValueTask EndBreakAsync(CancellationToken ct = default)
        => RunClockAsync(() => _workforce.EndBreakAsync(_auth.User!, DateTimeOffset.Now, ct), ct);

    public ValueTask ClockOutAsync(CancellationToken ct = default)
        => RunClockAsync(() => _workforce.ClockOutAsync(_auth.User!, DateTimeOffset.Now, ct), ct);

    private async ValueTask RunClockAsync(Func<Task<AttendanceRecord>> action, CancellationToken ct)
    {
        if (_auth.User is null) return;
        try
        {
            var updated = await action().ConfigureAwait(false);
            _active = updated.State == AttendanceState.Completed ? null : updated;
            await UpdateClockStateAsync(ct);
            await SetFeedbackAsync("Đã ghi chấm công.", isError: false, ct);
            if (_auth.HasPermission(PosPermission.AttendanceView))
                await LoadManagerDataCoreAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    private async Task UpdateClockStateAsync(CancellationToken ct)
    {
        if (_active is null)
        {
            await ClockStatus.UpdateAsync(_ => "Chưa chấm vào.", ct);
            await CanClockIn.SetAsync(true, ct);
            await CanStartBreak.SetAsync(false, ct);
            await CanEndBreak.SetAsync(false, ct);
            await CanClockOut.SetAsync(false, ct);
            await ActiveVersionWorkedText.UpdateAsync(_ => string.Empty, ct);
            return;
        }

        var status = _active.State == AttendanceState.OnBreak
            ? (_active.Breaks.LastOrDefault() is { } pause ? $"Đang nghỉ từ {pause.StartedAt.ToLocalTime():HH:mm}." : "Đang nghỉ.")
            : $"Đang làm từ {_active.ClockedInAt.ToLocalTime():dd/MM HH:mm}.";

        await ClockStatus.UpdateAsync(_ => status, ct);
        await CanClockIn.SetAsync(false, ct);
        await CanStartBreak.SetAsync(_active.State == AttendanceState.Working, ct);
        await CanEndBreak.SetAsync(_active.State == AttendanceState.OnBreak, ct);
        await CanClockOut.SetAsync(_active.State == AttendanceState.Working, ct);
        await ActiveVersionWorkedText.UpdateAsync(_ => $"Phiên bản {_active.Version} · {WorkedText(_active)}", ct);
    }

    // Schedule editor
    public async ValueTask BeginScheduleAsync(CancellationToken ct = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        await ScheduleUserInput.UpdateAsync(_ => _auth.User?.Id ?? string.Empty, ct);
        await ScheduleStartDateInput.UpdateAsync(_ => today, ct);
        await ScheduleEndDateInput.UpdateAsync(_ => today, ct);
        await ScheduleStartTimeInput.UpdateAsync(_ => "08:00", ct);
        await ScheduleEndTimeInput.UpdateAsync(_ => "16:00", ct);
        await ScheduleNoteInput.UpdateAsync(_ => string.Empty, ct);
        await ScheduleReasonInput.UpdateAsync(_ => string.Empty, ct);
        await ClearScheduleErrorsAsync(ct);
        await PendingScheduleConflict.SetAsync(false, ct);
        await ScheduleConflictText.UpdateAsync(_ => string.Empty, ct);
        await IsScheduleEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseScheduleAsync(CancellationToken ct = default)
        => await IsScheduleEditorOpen.SetAsync(false, ct);

    public async ValueTask SaveScheduleAsync(CancellationToken ct = default)
        => await SaveScheduleCoreAsync(overwrite: false, ct);

    public async ValueTask SaveScheduleOverwriteAsync(CancellationToken ct = default)
        => await SaveScheduleCoreAsync(overwrite: true, ct);

    private async Task SaveScheduleCoreAsync(bool overwrite, CancellationToken ct)
    {
        await ClearScheduleErrorsAsync(ct);
        var userId = await ScheduleUserInput ?? string.Empty;
        var user = _rawUsers.FirstOrDefault(x => x.Id == userId);

        DateOnly startDate = default, endDate = default;
        TimeOnly startTime = default, endTime = default;
        var hasStartDate = DateOnly.TryParse(await ScheduleStartDateInput, CultureInfo.InvariantCulture, out startDate);
        var hasStartTime = TimeOnly.TryParse(await ScheduleStartTimeInput, CultureInfo.InvariantCulture, out startTime);
        var hasEndDate = DateOnly.TryParse(await ScheduleEndDateInput, CultureInfo.InvariantCulture, out endDate);
        var hasEndTime = TimeOnly.TryParse(await ScheduleEndTimeInput, CultureInfo.InvariantCulture, out endTime);
        var reason = (await ScheduleReasonInput ?? string.Empty).Trim();

        var hasError = false;
        if (user is null) { await ScheduleUserError.UpdateAsync(_ => "Vui lòng chọn nhân viên.", ct); hasError = true; }
        if (!hasStartDate) { await ScheduleStartDateError.UpdateAsync(_ => "Vui lòng chọn ngày bắt đầu.", ct); hasError = true; }
        if (!hasStartTime) { await ScheduleStartTimeError.UpdateAsync(_ => "Vui lòng nhập giờ bắt đầu hợp lệ.", ct); hasError = true; }
        if (!hasEndDate) { await ScheduleEndDateError.UpdateAsync(_ => "Vui lòng chọn ngày kết thúc.", ct); hasError = true; }
        if (!hasEndTime) { await ScheduleEndTimeError.UpdateAsync(_ => "Vui lòng nhập giờ kết thúc hợp lệ.", ct); hasError = true; }
        if (reason.Length is < 3 or > 300) { await ScheduleReasonError.UpdateAsync(_ => "Lý do phải từ 3 đến 300 ký tự.", ct); hasError = true; }

        if (hasStartDate && hasStartTime && hasEndDate && hasEndTime)
        {
            var duration = At(endDate, endTime) - At(startDate, startTime);
            if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(24))
            {
                await ScheduleEndTimeError.UpdateAsync(_ => "Thời điểm kết thúc phải sau thời điểm bắt đầu và ca không được quá 24 giờ.", ct);
                hasError = true;
            }
        }
        if (hasError || user is null || _auth.User is null) return;

        try
        {
            var shift = new ScheduledWorkShift(
                Guid.NewGuid().ToString("N"),
                user.Id,
                user.DisplayName,
                At(startDate, startTime),
                At(endDate, endTime),
                await ScheduleNoteInput ?? string.Empty,
                1,
                Environment.MachineName,
                DateTimeOffset.Now);

            var result = await _workforce.SaveScheduleAsync(shift, null, _auth.User, reason, overwrite, ct).ConfigureAwait(false);
            if (!result.Success)
            {
                var conflictCount = result.Conflicts?.Count ?? 0;
                await PendingScheduleConflict.SetAsync(conflictCount > 0, ct);
                await ScheduleConflictText.UpdateAsync(_ => conflictCount > 0
                    ? $"Lịch trùng với {conflictCount} ca khác. Chỉ ghi đè khi đã xác minh."
                    : string.Empty, ct);
                await ScheduleFormError.UpdateAsync(_ => conflictCount > 0 ? string.Empty : (result.Error ?? "Không lưu được lịch."), ct);
                return;
            }

            await PendingScheduleConflict.SetAsync(false, ct);
            await IsScheduleEditorOpen.SetAsync(false, ct);
            await SetFeedbackAsync("Đã lưu lịch làm.", isError: false, ct);
            await LoadManagerDataCoreAsync(ct);
        }
        catch (Exception ex) { await ScheduleFormError.UpdateAsync(_ => ex.Message, ct); }
    }

    // Swap
    public async ValueTask SwapAsync(CancellationToken ct = default)
    {
        if (_auth.User is null) return;
        try
        {
            var overwrite = await PendingSwapConflict;
            var firstId = await SwapFirstInput ?? string.Empty;
            var secondId = await SwapSecondInput ?? string.Empty;
            var first = _rawSchedule.FirstOrDefault(x => x.Id == firstId) ?? throw new InvalidOperationException("Vui lòng chọn ca thứ nhất.");
            var second = _rawSchedule.FirstOrDefault(x => x.Id == secondId) ?? throw new InvalidOperationException("Vui lòng chọn ca thứ hai.");
            var result = await _workforce.SwapAsync(first.Id, first.Version, second.Id, second.Version, _auth.User, await SwapReasonInput ?? string.Empty, overwrite, ct).ConfigureAwait(false);
            if (!result.Success)
            {
                await PendingSwapConflict.SetAsync(true, ct);
                await SwapButtonText.UpdateAsync(_ => "Xác nhận đổi ca trùng", ct);
                await SetFeedbackAsync(result.Error ?? "Ca đổi bị trùng.", isError: true, ct);
                return;
            }
            await PendingSwapConflict.SetAsync(false, ct);
            await SwapButtonText.UpdateAsync(_ => "Đổi ca", ct);
            await SwapReasonInput.UpdateAsync(_ => string.Empty, ct);
            await SetFeedbackAsync("Đã đổi ca.", isError: false, ct);
            await LoadManagerDataCoreAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    // Attendance correction
    public async ValueTask BeginCorrectionAsync(WorkforceAttendanceRow row, CancellationToken ct = default)
    {
        var item = row.Record;
        _correcting = item;
        await ClearCorrectionErrorsAsync(ct);
        await CorrectInDateInput.UpdateAsync(_ => item.ClockedInAt.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), ct);
        await CorrectInTimeInput.UpdateAsync(_ => item.ClockedInAt.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture), ct);
        await CorrectOutDateInput.UpdateAsync(_ => item.ClockedOutAt?.ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty, ct);
        await CorrectOutTimeInput.UpdateAsync(_ => item.ClockedOutAt?.ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture) ?? string.Empty, ct);
        await CorrectReasonInput.UpdateAsync(_ => string.Empty, ct);
        await IsCorrectionOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseCorrectionAsync(CancellationToken ct = default)
    {
        _correcting = null;
        await IsCorrectionOpen.SetAsync(false, ct);
    }

    public async ValueTask CorrectAsync(CancellationToken ct = default)
    {
        await ClearCorrectionErrorsAsync(ct);
        DateOnly inDate = default, outDate = default;
        TimeOnly inTime = default, outTime = default;
        var hasInDate = DateOnly.TryParse(await CorrectInDateInput, CultureInfo.InvariantCulture, out inDate);
        var hasInTime = TimeOnly.TryParse(await CorrectInTimeInput, CultureInfo.InvariantCulture, out inTime);
        var hasOutDate = DateOnly.TryParse(await CorrectOutDateInput, CultureInfo.InvariantCulture, out outDate);
        var hasOutTime = TimeOnly.TryParse(await CorrectOutTimeInput, CultureInfo.InvariantCulture, out outTime);
        var reason = (await CorrectReasonInput ?? string.Empty).Trim();

        var hasError = false;
        if (!hasInDate) { await CorrectInDateError.UpdateAsync(_ => "Vui lòng chọn ngày vào.", ct); hasError = true; }
        if (!hasInTime) { await CorrectInTimeError.UpdateAsync(_ => "Vui lòng nhập giờ vào hợp lệ.", ct); hasError = true; }
        if (!hasOutDate) { await CorrectOutDateError.UpdateAsync(_ => "Vui lòng chọn ngày ra.", ct); hasError = true; }
        if (!hasOutTime) { await CorrectOutTimeError.UpdateAsync(_ => "Vui lòng nhập giờ ra hợp lệ.", ct); hasError = true; }
        if (reason.Length is < 3 or > 300) { await CorrectReasonError.UpdateAsync(_ => "Lý do phải từ 3 đến 300 ký tự.", ct); hasError = true; }
        if (hasInDate && hasInTime && hasOutDate && hasOutTime)
        {
            var duration = At(outDate, outTime) - At(inDate, inTime);
            if (duration <= TimeSpan.Zero || duration > TimeSpan.FromHours(36))
            {
                await CorrectOutTimeError.UpdateAsync(_ => "Thời điểm ra phải sau thời điểm vào và khoảng chấm công không được quá 36 giờ.", ct);
                hasError = true;
            }
        }
        if (hasError) return;
        if (_correcting is null || _auth.User is null)
        {
            await CorrectFormError.UpdateAsync(_ => "Không tìm thấy lượt chấm công cần sửa.", ct);
            return;
        }

        try
        {
            await _workforce.CorrectAsync(_correcting.Id, At(inDate, inTime), At(outDate, outTime), _correcting.Version, _auth.User, reason, ct).ConfigureAwait(false);
            _correcting = null;
            await IsCorrectionOpen.SetAsync(false, ct);
            await SetFeedbackAsync("Đã sửa công và ghi audit.", isError: false, ct);
            await LoadManagerDataCoreAsync(ct);
        }
        catch (Exception ex) { await CorrectFormError.UpdateAsync(_ => ex.Message, ct); }
    }

    // Purge & CSV Export
    public async ValueTask PurgeAsync(CancellationToken ct = default)
    {
        if (_auth.User is null) return;
        try
        {
            DateOnly before = default;
            if (!DateOnly.TryParse(await RetentionBeforeInput, CultureInfo.InvariantCulture, out before))
                throw new InvalidOperationException("Ngày retention không hợp lệ.");
            var count = await _workforce.PurgeAsync(At(before, TimeOnly.MinValue), _auth.User, await RetentionReasonInput ?? string.Empty, ct).ConfigureAwait(false);
            await SetFeedbackAsync($"Đã xóa {count} lượt chấm công theo retention.", isError: false, ct);
            await LoadManagerDataCoreAsync(ct);
        }
        catch (Exception ex) { await SetFeedbackAsync(ex.Message, isError: true, ct); }
    }

    public async Task<(string FileName, string Content)> BuildCsvExportAsync()
    {
        if (_auth.User is null) throw new UnauthorizedAccessException("Cần đăng nhập.");
        var from = DateOnly.TryParse(await FromDateInput, CultureInfo.InvariantCulture, out var f) ? f : DateOnly.FromDateTime(DateTime.Today.AddDays(-7));
        var to = DateOnly.TryParse(await ToDateInput, CultureInfo.InvariantCulture, out var t) ? t : DateOnly.FromDateTime(DateTime.Today.AddDays(7));
        var rows = _rawReport.Count == 0 && _auth.HasPermission(PosPermission.AttendanceView)
            ? await _reports.BuildAsync(from, to, _auth.User).ConfigureAwait(false)
            : _rawReport;
        var csv = "\uFEFF" + WorkforceReportService.ExportCsv(rows, _auth.User);
        return ($"nhan-su-{from:yyyy-MM-dd}-{to:yyyy-MM-dd}.csv", csv);
    }

    private async Task ClearScheduleErrorsAsync(CancellationToken ct)
    {
        await ScheduleUserError.UpdateAsync(_ => string.Empty, ct);
        await ScheduleStartDateError.UpdateAsync(_ => string.Empty, ct);
        await ScheduleStartTimeError.UpdateAsync(_ => string.Empty, ct);
        await ScheduleEndDateError.UpdateAsync(_ => string.Empty, ct);
        await ScheduleEndTimeError.UpdateAsync(_ => string.Empty, ct);
        await ScheduleReasonError.UpdateAsync(_ => string.Empty, ct);
        await ScheduleFormError.UpdateAsync(_ => string.Empty, ct);
    }

    private async Task ClearCorrectionErrorsAsync(CancellationToken ct)
    {
        await CorrectInDateError.UpdateAsync(_ => string.Empty, ct);
        await CorrectInTimeError.UpdateAsync(_ => string.Empty, ct);
        await CorrectOutDateError.UpdateAsync(_ => string.Empty, ct);
        await CorrectOutTimeError.UpdateAsync(_ => string.Empty, ct);
        await CorrectReasonError.UpdateAsync(_ => string.Empty, ct);
        await CorrectFormError.UpdateAsync(_ => string.Empty, ct);
    }

    private static DateTimeOffset At(DateOnly date, TimeOnly time)
    {
        var value = date.ToDateTime(time);
        return new DateTimeOffset(value, TimeZoneInfo.Local.GetUtcOffset(value));
    }

    private static string WorkedText(AttendanceRecord value)
        => $"{value.WorkedDuration(DateTimeOffset.Now).TotalHours:0.##} giờ";

    private async Task SetFeedbackAsync(string message, bool isError, CancellationToken ct)
    {
        await FeedbackIsError.SetAsync(isError, ct);
        await FeedbackMessage.UpdateAsync(_ => message, ct);
    }
}
