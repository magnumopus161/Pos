using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class WorkforceTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"pos-workforce-{Guid.NewGuid():N}.db3");
    private readonly UserAccount _manager = User("manager", PosPermission.AttendanceClock, PosPermission.AttendanceView, PosPermission.AttendanceManage, PosPermission.ScheduleManage, PosPermission.WorkforceExport);

    [Fact]
    public async Task Clock_break_out_is_separate_from_cashier_work_session_and_durable()
    {
        using var store = new SqliteWorkforceStore(_path);
        var start = new DateTimeOffset(2026, 9, 9, 8, 0, 0, TimeSpan.FromHours(7));
        var clockedIn = await store.ClockInAsync(_manager, start, "POS-01");
        Assert.Null(clockedIn.ScheduledShiftId);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ClockInAsync(_manager, start.AddMinutes(1), "POS-01"));
        var paused = await store.StartBreakAsync(_manager, start.AddHours(2));
        Assert.Equal(AttendanceState.OnBreak, paused.State);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ClockOutAsync(_manager, start.AddHours(2.5)));
        await store.EndBreakAsync(_manager, start.AddHours(2.5));
        var completed = await store.ClockOutAsync(_manager, start.AddHours(8));
        Assert.Equal(AttendanceState.Completed, completed.State);
        Assert.Equal(7.5, completed.WorkedDuration(start.AddHours(8)).TotalHours);
        using var reopened = new SqliteWorkforceStore(_path);
        Assert.Null(await reopened.ActiveAsync(_manager.Id));
        Assert.Equal(4, (await store.AuditAsync(_manager)).Count);
    }

    [Fact]
    public async Task Correction_requires_permission_reason_and_expected_version()
    {
        using var store = new SqliteWorkforceStore(_path);
        var start = DateTimeOffset.Now.AddHours(-9);
        await store.ClockInAsync(_manager, start, "POS-01");
        var completed = await store.ClockOutAsync(_manager, start.AddHours(8));
        var cashier = User("cashier", PosPermission.AttendanceClock);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => store.CorrectAsync(completed.Id, start, start.AddHours(9), completed.Version, cashier, "Quên chấm ra"));
        var corrected = await store.CorrectAsync(completed.Id, start, start.AddHours(9), completed.Version, _manager, "Quên chấm ra");
        Assert.Equal(completed.Version + 1, corrected.Version);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CorrectAsync(completed.Id, start, start.AddHours(10), completed.Version, _manager, "Sửa lại"));
        Assert.Contains(await store.AuditAsync(_manager), x => x.Action == "Correct" && x.Reason == "Quên chấm ra");
    }

    [Fact]
    public async Task Overnight_schedule_warns_on_overlap_and_override_is_audited()
    {
        using var store = new SqliteWorkforceStore(_path);
        var start = new DateTimeOffset(2026, 9, 9, 22, 0, 0, TimeSpan.FromHours(7));
        var first = Shift("a", _manager, start, start.AddHours(8));
        Assert.True((await store.SaveScheduleAsync(first, null, _manager, "Xếp lịch tuần")).Success);
        var conflicting = Shift("b", _manager, start.AddHours(2), start.AddHours(6));
        var preview = await store.SaveScheduleAsync(conflicting, null, _manager, "Bổ sung lịch");
        Assert.False(preview.Success);
        Assert.Single(preview.Conflicts!);
        var saved = await store.SaveScheduleAsync(conflicting, null, _manager, "Quản lý xác nhận trùng", true);
        Assert.True(saved.Success);
        Assert.True(first.CrossesMidnight);
        Assert.Contains(await store.AuditAsync(_manager), x => x.Action == "ScheduleOverlapOverride");
    }

    [Fact]
    public async Task Swap_is_atomic_version_checked_and_retention_preserves_audit()
    {
        var other = User("other", PosPermission.AttendanceClock);
        using var store = new SqliteWorkforceStore(_path);
        var day = DateTimeOffset.Now.Date.AddDays(1);
        var a = (await store.SaveScheduleAsync(Shift("a", _manager, day.AddHours(8), day.AddHours(16)), null, _manager, "Lịch tuần")).Shift!;
        var b = (await store.SaveScheduleAsync(Shift("b", other, day.AddHours(16), day.AddHours(23)), null, _manager, "Lịch tuần")).Shift!;
        Assert.True((await store.SwapAsync(a.Id, a.Version, b.Id, b.Version, _manager, "Hai nhân viên đồng ý")).Success);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SwapAsync(a.Id, a.Version, b.Id, b.Version, _manager, "Lặp lại"));

        var old = DateTimeOffset.Now.AddDays(-100);
        await store.ClockInAsync(_manager, old, "POS-01");
        await store.ClockOutAsync(_manager, old.AddHours(8));
        Assert.Equal(1, await store.PurgeAsync(DateTimeOffset.Now.AddDays(-90), _manager, "Chính sách lưu 90 ngày"));
        Assert.Contains(await store.AuditAsync(_manager), x => x.Action == "RetentionPurge");
    }

    [Fact]
    public async Task Report_attributes_lateness_orders_and_revenue_only_inside_attendance()
    {
        using var store = new SqliteWorkforceStore(_path);
        var start = new DateTimeOffset(2026, 9, 9, 8, 0, 0, TimeSpan.FromHours(7));
        await store.SaveScheduleAsync(Shift("report-shift", _manager, start, start.AddHours(8)), null, _manager, "Lịch báo cáo");
        await store.ClockInAsync(_manager, start.AddMinutes(10), "POS-01");
        await store.ClockOutAsync(_manager, start.AddHours(8));
        var cart = new Cart();
        cart.Add(new Product("p", "Cà phê", 100_000m, "Đồ uống"));
        var inside = Order.From(cart, "ORD-IN", start.AddHours(1), PaymentMethod.Cash, cart.Total, cashier: _manager);
        var outside = Order.From(cart, "ORD-OUT", start.AddHours(9), PaymentMethod.Cash, cart.Total, cashier: _manager);
        var service = new WorkforceReportService(store, new MemoryOrders([inside, outside]), new FixedClock(start.AddHours(10)));

        var row = Assert.Single(await service.BuildAsync(new DateOnly(2026, 9, 9), new DateOnly(2026, 9, 9), _manager));
        Assert.Equal(10, row.LateMinutes);
        Assert.Equal(1, row.OrderCount);
        Assert.Equal(inside.Total, row.Revenue);
        Assert.Equal(TimeSpan.FromMinutes(470), row.Worked);
    }

    [Fact]
    public void Csv_export_has_no_payroll_inference_and_requires_permission()
    {
        var rows = new[] { new WorkforceReportRow("u", "Nguyễn An", TimeSpan.FromHours(8), 5, 12, 1_200_000m, 1) };
        var csv = WorkforceReportService.ExportCsv(rows, _manager);
        Assert.Contains("Nguyễn An", csv);
        Assert.DoesNotContain("lương", csv, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<UnauthorizedAccessException>(() => WorkforceReportService.ExportCsv(rows, User("viewer", PosPermission.AttendanceView)));
    }

    private sealed class MemoryOrders(IReadOnlyList<Order> values) : IOrderStore
    {
        public Task<string> NextCodeAsync() => Task.FromResult("ORD-NEXT");
        public Task SaveAsync(Order order) => Task.CompletedTask;
        public Task<IReadOnlyList<Order>> ByDateAsync(DateOnly date) => Task.FromResult<IReadOnlyList<Order>>(values.Where(x => DateOnly.FromDateTime(x.PlacedAt.LocalDateTime) == date).ToList());
        public Task<int> CountByDateAsync(DateOnly date) => Task.FromResult(values.Count(x => DateOnly.FromDateTime(x.PlacedAt.LocalDateTime) == date));
    }
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider { public override DateTimeOffset GetUtcNow() => now; }
    private static ScheduledWorkShift Shift(string id, UserAccount user, DateTimeOffset start, DateTimeOffset end) => new(id, user.Id, user.DisplayName, start, end, "", 1, "POS-01", DateTimeOffset.Now);
    private static UserAccount User(string id, params PosPermission[] permissions) => new(id, id, id.ToUpperInvariant(), id, UserRole.Administrator, "hash", permissions.ToHashSet(), true, DateTimeOffset.Now, DateTimeOffset.Now);
    public void Dispose() { if (File.Exists(_path)) File.Delete(_path); }
}
