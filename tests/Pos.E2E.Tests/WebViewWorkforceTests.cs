using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests;

[NonParallelizable]
public sealed class WebViewWorkforceTests : WebViewFeatureFixture
{
    [Test]
    public async Task Attendance_break_restart_schedule_and_reasoned_correction_are_durable()
    {
        await Start("open-shift", "/users");
        await CreateEmployeeAsync();
        await OpenWorkforceAsync();

        await Button("Chấm vào").ClickAsync();
        await Expect(Page.GetByText("Đã ghi chấm công.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Chấm vào")).ToHaveCountAsync(0);
        await Button("Bắt đầu nghỉ").ClickAsync();
        await Expect(Button("Kết thúc nghỉ")).ToBeVisibleAsync();
        await Expect(Button("Chấm ra")).ToHaveCountAsync(0);

        await App.RestartAsync();
        await Login();
        await OpenWorkforceAsync();
        await Expect(Button("Kết thúc nghỉ")).ToBeVisibleAsync();
        await Button("Kết thúc nghỉ").ClickAsync();
        await Button("Chấm ra").ClickAsync();
        await Expect(Button("Chấm vào")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-attendance-id]").First).ToContainTextAsync("Quản trị E2E");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Xếp lịch" }).ClickAsync();
        await AssertConsistentTimeInputAsync("schedule-start-time");
        await AssertConsistentTimeInputAsync("schedule-end-time");
        var scheduleDialog = Dialog("workforce-schedule-editor");
        await Button(scheduleDialog, "Lưu lịch").ClickAsync();
        await Expect(scheduleDialog).ToBeVisibleAsync();
        await Expect(scheduleDialog.GetByText("Lý do phải từ 3 đến 300 ký tự.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(scheduleDialog.Locator("#schedule-reason")).ToHaveAttributeAsync("aria-invalid", "true");
        await Page.Locator("#schedule-reason").FillAsync("Bố trí lịch kiểm thử");
        await Page.Locator("#schedule-start-time").FillAsync("22:00");
        await Page.Locator("#schedule-end-time").FillAsync("21:00");
        await Button(scheduleDialog, "Lưu lịch").ClickAsync();
        await Expect(scheduleDialog.GetByText("Thời điểm kết thúc phải sau thời điểm bắt đầu và ca không được quá 24 giờ.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(scheduleDialog.Locator("#schedule-end-time")).ToHaveAttributeAsync("aria-invalid", "true");
        var tomorrow = DateOnly.FromDateTime(DateTime.Today.AddDays(1));
        await PickDate("schedule-end-date", tomorrow);
        await Page.Locator("#schedule-end-time").FillAsync("06:00");
        await Page.Locator("#schedule-note").FillAsync("Ca qua đêm E2E");
        await Button(scheduleDialog, "Lưu lịch").ClickAsync();
        await Expect(Page.GetByText("Đã lưu lịch làm.", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Làm mới").ClickAsync();
        var overnightSchedules = Page.Locator("[data-schedule-id]").Filter(new() { HasText = "Ca qua đêm E2E" });
        await Expect(overnightSchedules).ToHaveCountAsync(1);
        await Expect(overnightSchedules.First.GetByText("Qua đêm", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(overnightSchedules.First).ToContainTextAsync("22:00");
        await Expect(overnightSchedules.First).ToContainTextAsync("06:00");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Xếp lịch" }).ClickAsync();
        await Page.Locator("#schedule-reason").FillAsync("Ghi đè lịch trùng E2E");
        await Page.Locator("#schedule-start-time").FillAsync("22:00");
        await PickDate("schedule-end-date", tomorrow);
        await Page.Locator("#schedule-end-time").FillAsync("06:00");
        await Page.Locator("#schedule-note").FillAsync("Ca trùng E2E");
        await Button(scheduleDialog, "Lưu lịch").ClickAsync();
        await Expect(scheduleDialog.GetByText("Lịch trùng với 1 ca khác. Chỉ ghi đè khi đã xác minh.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-schedule-id]")).ToHaveCountAsync(1);
        await Button(scheduleDialog, "Ghi đè lịch trùng").ClickAsync();
        await Expect(Page.GetByText("Đã lưu lịch làm.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-schedule-id]")).ToHaveCountAsync(2);
        var overlapAudit = Page.Locator("strong").Filter(new() { HasText = "ScheduleOverlapOverride" }).Locator("xpath=..");
        await Expect(overlapAudit).ToContainTextAsync("Ghi đè lịch trùng E2E");
        await Expect(overlapAudit).ToContainTextAsync("Quản trị E2E");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Xếp lịch" }).ClickAsync();
        await ChooseCombobox("schedule-user", "Nhân viên E2E");
        await Page.Locator("#schedule-start-time").FillAsync("08:00");
        await Page.Locator("#schedule-end-time").FillAsync("16:00");
        await Button(scheduleDialog, "Lưu lịch").ClickAsync();
        await Expect(Page.GetByText("Đã lưu lịch làm.", new() { Exact = true })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Workforce_management_and_clock_in_out_are_persistent()
    {
        await Start("open-shift", "/users");
        await CreateEmployeeAsync("Test Staff", "test@e2e.local");
        await OpenWorkforceAsync();

        await Button("Chấm vào").ClickAsync();
        await Expect(Page.GetByText("Đã ghi chấm công.", new() { Exact = true })).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        await OpenWorkforceAsync();
        await Expect(Page.GetByText("Test Staff")).ToBeVisibleAsync();
    }
}