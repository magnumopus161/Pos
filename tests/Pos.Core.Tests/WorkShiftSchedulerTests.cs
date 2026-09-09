using Pos.Core;

namespace Pos.Core.Tests;

public class WorkShiftSchedulerTests
{
    [Fact]
    public void SelectCurrent_chooses_configured_active_shift_for_current_time()
    {
        var templates = new[]
        {
            new WorkShiftTemplate("morning", WorkShift.Morning, "morning", "Ca sáng", new TimeOnly(6, 0), new TimeOnly(10, 0), true, 10),
            new WorkShiftTemplate("lunch", WorkShift.Afternoon, "lunch", "Ca trưa", new TimeOnly(10, 0), new TimeOnly(14, 0), true, 20),
            new WorkShiftTemplate("evening", WorkShift.Evening, "evening", "Ca tối", new TimeOnly(14, 0), new TimeOnly(22, 0), true, 30),
        };

        var selection = WorkShiftScheduler.SelectCurrent(templates, Local(2026, 9, 7, 11, 30));

        Assert.True(selection.HasMatch);
        Assert.Equal("Ca trưa", selection.Template!.Name);
        Assert.Equal(WorkShift.Afternoon, selection.Template.Shift);
        Assert.Equal(new DateOnly(2026, 9, 7), selection.BusinessDate);
    }

    [Fact]
    public void Validate_rejects_overlapping_active_shifts()
    {
        var templates = new[]
        {
            new WorkShiftTemplate("morning", WorkShift.Morning, "morning", "Ca sáng", new TimeOnly(6, 0), new TimeOnly(12, 0), true, 10),
            new WorkShiftTemplate("lunch", WorkShift.Afternoon, "lunch", "Ca trưa", new TimeOnly(11, 0), new TimeOnly(15, 0), true, 20),
        };

        var ex = Assert.Throws<InvalidOperationException>(() => WorkShiftScheduler.Validate(templates));
        Assert.Contains("chồng giờ", ex.Message);
    }

    [Fact]
    public void SelectCurrent_ignores_inactive_shifts_and_reports_no_match()
    {
        var templates = new[]
        {
            new WorkShiftTemplate("morning", WorkShift.Morning, "morning", "Ca sáng", new TimeOnly(6, 0), new TimeOnly(12, 0), false, 10),
        };

        var selection = WorkShiftScheduler.SelectCurrent(templates, Local(2026, 9, 7, 8, 0));

        Assert.False(selection.HasMatch);
        Assert.Equal("Không có ca phù hợp với giờ hiện tại.", selection.Warning);
    }

    [Fact]
    public void Overnight_shift_after_midnight_uses_previous_business_date()
    {
        var templates = new[]
        {
            new WorkShiftTemplate("night", WorkShift.Evening, "night", "Ca đêm", new TimeOnly(22, 0), new TimeOnly(6, 0), true, 10),
            new WorkShiftTemplate("day", WorkShift.Morning, "day", "Ca ngày", new TimeOnly(6, 0), new TimeOnly(22, 0), true, 20),
        };

        var selection = WorkShiftScheduler.SelectCurrent(templates, Local(2026, 9, 7, 1, 0));

        Assert.True(selection.HasMatch);
        Assert.Equal("Ca đêm", selection.Template!.Name);
        Assert.Equal(new DateOnly(2026, 9, 6), selection.BusinessDate);
    }

    [Fact]
    public void Selection_uses_inclusive_start_and_exclusive_end_boundaries()
    {
        var templates = new[]
        {
            new WorkShiftTemplate("first", WorkShift.Morning, "first", "Ca một", new TimeOnly(6, 0), new TimeOnly(10, 0)),
            new WorkShiftTemplate("second", WorkShift.Morning, "second", "Ca hai", new TimeOnly(10, 0), new TimeOnly(14, 0)),
        };

        Assert.Equal("first", WorkShiftScheduler.SelectCurrent(templates, Local(2026, 9, 7, 6, 0)).Template!.Id);
        Assert.Equal("second", WorkShiftScheduler.SelectCurrent(templates, Local(2026, 9, 7, 10, 0)).Template!.Id);
        Assert.False(WorkShiftScheduler.SelectCurrent(templates, Local(2026, 9, 7, 14, 0)).HasMatch);
    }

    [Fact]
    public void Validation_normalizes_text_and_calendar_date_policy_keeps_current_date_after_midnight()
    {
        var template = new WorkShiftTemplate(" night ", WorkShift.Evening, " NIGHT ", " Ca đêm ",
            new TimeOnly(22, 0), new TimeOnly(6, 0), Note: " bàn giao ",
            BusinessDatePolicy: WorkShiftBusinessDatePolicy.CalendarDate);

        var validated = Assert.Single(WorkShiftScheduler.Validate([template]));
        var selection = WorkShiftScheduler.SelectCurrent([validated], Local(2026, 9, 7, 1, 0));

        Assert.Equal("night", validated.Id);
        Assert.Equal("NIGHT", validated.Code);
        Assert.Equal("Ca đêm", validated.Name);
        Assert.Equal("bàn giao", validated.Note);
        Assert.Equal(new DateOnly(2026, 9, 7), selection.BusinessDate);
    }

    private static DateTimeOffset Local(int year, int month, int day, int hour, int minute)
    {
        var local = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, TimeZoneInfo.Local.GetUtcOffset(local));
    }
}
