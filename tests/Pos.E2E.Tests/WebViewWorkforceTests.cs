using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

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
        await Page.Locator("#schedule-note").FillAsync("Ca ngày nhân viên E2E");
        await Page.Locator("#schedule-reason").FillAsync("Xếp lịch nhân viên E2E");
        await Button(scheduleDialog, "Lưu lịch").ClickAsync();
        await Expect(Page.Locator("[data-schedule-id]").Filter(new() { HasText = "Ca ngày nhân viên E2E" })).ToContainTextAsync("Nhân viên E2E");

        await Page.Locator("#swap-first").ClickAsync();
        await Page.Locator("#swap-first-list [data-slot='combobox-item']").Filter(new() { HasText = "Quản trị E2E" }).First.ClickAsync();
        await ChooseCombobox("swap-second", "Nhân viên E2E");
        await Page.Locator("#swap-reason").FillAsync("Đổi ca UAT-29");
        await Button("Đổi ca").ClickAsync();
        await Expect(Page.GetByText("Đã đổi ca.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-schedule-id]").Filter(new() { HasText = "Ca qua đêm E2E" })).ToContainTextAsync("Nhân viên E2E");
        await Expect(Page.Locator("[data-schedule-id]").Filter(new() { HasText = "Ca ngày nhân viên E2E" })).ToContainTextAsync("Quản trị E2E");
        var swapAudit = Page.Locator("strong").Filter(new() { HasText = "ScheduleSwap" }).Locator("xpath=..");
        await Expect(swapAudit).ToContainTextAsync("Đổi ca UAT-29");
        await Expect(swapAudit).ToContainTextAsync("Quản trị E2E");

        await Page.Locator("[data-attendance-id]").First.GetByRole(AriaRole.Button, new() { Name = "Sửa" }).ClickAsync();
        await AssertConsistentTimeInputAsync("correct-in-time");
        await AssertConsistentTimeInputAsync("correct-out-time");
        var correctionDialog = Dialog("workforce-correction");
        await Button(correctionDialog, "Lưu sửa công").ClickAsync();
        await Expect(correctionDialog.GetByText("Lý do phải từ 3 đến 300 ký tự.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(correctionDialog.Locator("#correct-reason")).ToHaveAttributeAsync("aria-invalid", "true");
        await Page.Locator("#correct-reason").FillAsync("Bổ sung giờ ra chính xác");
        await Page.Locator("#correct-in-time").FillAsync("22:00");
        await Page.Locator("#correct-out-time").FillAsync("21:00");
        await Button(correctionDialog, "Lưu sửa công").ClickAsync();
        await Expect(correctionDialog.GetByText("Thời điểm ra phải sau thời điểm vào và khoảng chấm công không được quá 36 giờ.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(correctionDialog.Locator("#correct-out-time")).ToHaveAttributeAsync("aria-invalid", "true");
        await Page.Locator("#correct-out-time").FillAsync("23:00");
        await Button(correctionDialog, "Lưu sửa công").ClickAsync();
        await Expect(Page.GetByText("Đã sửa công và ghi audit.", new() { Exact = true })).ToBeVisibleAsync();
        var correctionAudit = Page.Locator("strong").Filter(new() { HasText = "Correct" }).Locator("xpath=..");
        await Expect(correctionAudit).ToContainTextAsync("Bổ sung giờ ra chính xác");
        await Expect(correctionAudit).ToContainTextAsync("Quản trị E2E");

        // Keep a real editor open at version N while a second store/session commits version N+1.
        // The UI must surface the stale-version conflict and must not persist its attempted value.
        var attendanceCard = Page.Locator("[data-attendance-id]").First;
        var attendanceId = await attendanceCard.GetAttributeAsync("data-attendance-id") ?? throw new AssertionException("Thiếu attendance id.");
        await attendanceCard.GetByRole(AriaRole.Button, new() { Name = "Sửa" }).ClickAsync();
        var databasePath = Path.Combine(App.DataDirectory, "pos.db3");
        var userStore = new SqliteUserStore(databasePath);
        var manager = (await userStore.AllAsync()).Single(user => user.Username == "admin-e2e");
        using (var secondSession = new SqliteWorkforceStore(databasePath))
        {
            var current = (await secondSession.AttendanceAsync(DateTimeOffset.Now.AddDays(-7), DateTimeOffset.Now.AddDays(1), manager))
                .Single(item => item.Id == attendanceId);
            var correctAuditCount = (await secondSession.AuditAsync(manager)).Count(audit => audit.Action == "Correct");
            await secondSession.CorrectAsync(current.Id, current.ClockedInAt, current.ClockedOutAt!.Value, current.Version, manager, "Phiên quản lý thứ hai UAT-29");
            await Page.Locator("#correct-out-time").FillAsync("23:30");
            await Page.Locator("#correct-reason").FillAsync("Phiên cũ không được ghi đè");
            await Button(correctionDialog, "Lưu sửa công").ClickAsync();
            await Expect(correctionDialog.GetByText("Dữ liệu đã thay đổi trên thiết bị khác; hãy tải lại trước khi sửa.", new() { Exact = true })).ToBeVisibleAsync();
            await Expect(correctionDialog).ToBeVisibleAsync();
            var unchanged = (await secondSession.AttendanceAsync(DateTimeOffset.Now.AddDays(-7), DateTimeOffset.Now.AddDays(1), manager))
                .Single(item => item.Id == attendanceId);
            Assert.That(unchanged.Version, Is.EqualTo(current.Version + 1));
            Assert.That(unchanged.ClockedOutAt, Is.EqualTo(current.ClockedOutAt));
            Assert.That((await secondSession.AuditAsync(manager)).Count(audit => audit.Action == "Correct"), Is.EqualTo(correctAuditCount + 1));
        }
        await Button(correctionDialog, "Hủy").ClickAsync();

        await Button("Làm mới").ClickAsync();
        var reportCard = Page.Locator("[data-report-user-id]").Filter(new() { HasText = "Quản trị E2E" });
        var displayedWorked = (await reportCard.Locator("p").First.InnerTextAsync()).Trim();
        Assert.That(displayedWorked, Does.Match(@"^\d+(\.\d+)? giờ$"));
        await Expect(reportCard).ToContainTextAsync("0 đơn");
        await Expect(reportCard).ToContainTextAsync("0 ₫");
        await Expect(reportCard).ToContainTextAsync("muộn");
        await Page.EvaluateAsync("() => { window.pos.downloadText = (name, text) => { window.__workforceCsv = { name, text }; }; }");
        await Button("Xuất CSV").ClickAsync();
        await Page.WaitForFunctionAsync("() => !!window.__workforceCsv?.text");
        var csv = await Page.EvaluateAsync<string>("() => window.__workforceCsv.text");
        Assert.That(csv, Does.StartWith("\uFEFFNhân viên,Giờ làm,Phút đi muộn,Số đơn,Doanh thu,Số lượt chấm công"));
        var managerCsv = csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Single(line => line.StartsWith("\"Quản trị E2E\","));
        var managerColumns = managerCsv.Split(',');
        Assert.That(displayedWorked, Is.EqualTo(managerColumns[1] + " giờ"));
        Assert.That(managerCsv, Does.EndWith(",0,0,1"));

        await Page.Locator("[data-attendance-id]").First.GetByRole(AriaRole.Button, new() { Name = "Sửa" }).ClickAsync();
        var oldDate = DateOnly.FromDateTime(DateTime.Today.AddDays(-2));
        await PickDate("correct-out-date", oldDate);
        await PickDate("correct-in-date", oldDate);
        await Page.Locator("#correct-reason").FillAsync("Chuẩn bị retention E2E");
        await Button(Dialog("workforce-correction"), "Lưu sửa công").ClickAsync();
        await Expect(Page.GetByText("Đã sửa công và ghi audit.", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Chấm vào").ClickAsync();
        await PickDateByDropdownAsync("retention-before", DateOnly.FromDateTime(DateTime.Today.AddDays(-1)));
        await Page.Locator("#retention-reason").FillAsync("Retention dữ liệu UAT E2E");
        await Button("Áp dụng retention").ClickAsync();
        await Expect(Page.GetByText("Đã xóa 1 lượt chấm công theo retention.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Bắt đầu nghỉ")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-attendance-id]")).ToHaveCountAsync(1);
        var retentionAudit = Page.Locator("strong").Filter(new() { HasText = "RetentionPurge" }).Locator("xpath=..");
        await Expect(retentionAudit).ToContainTextAsync("Retention dữ liệu UAT E2E");
        await Expect(retentionAudit).ToContainTextAsync("Quản trị E2E");
        await Button("Chấm ra").ClickAsync();

        await App.RestartAsync();
        await Login();
        await OpenWorkforceAsync();
        await Expect(Page.Locator("[data-schedule-id]").Filter(new() { HasText = "Ca qua đêm E2E" })).ToHaveCountAsync(1);
        await Expect(Page.Locator("[data-schedule-id]").Filter(new() { HasText = "Ca trùng E2E" })).ToHaveCountAsync(1);
        await Expect(Page.Locator("[data-schedule-id]").Filter(new() { HasText = "Ca ngày nhân viên E2E" })).ToHaveCountAsync(1);
        await Expect(Page.Locator("strong").Filter(new() { HasText = "RetentionPurge" })).ToBeVisibleAsync();
    }

    private async Task PickDateByDropdownAsync(string id, DateOnly date)
    {
        await Page.Locator("#" + id).ClickAsync();
        var panel = Page.Locator("#" + id + "-panel");
        await panel.Locator("select[aria-label='Chọn năm']").SelectOptionAsync(date.Year.ToString(), new() { Force = true });
        if (!await panel.IsVisibleAsync()) await Page.Locator("#" + id).ClickAsync();
        await panel.Locator("select[aria-label='Chọn tháng']").SelectOptionAsync(date.Month.ToString(), new() { Force = true });
        if (!await panel.IsVisibleAsync()) await Page.Locator("#" + id).ClickAsync();
        await panel.Locator($"input[value='{date:yyyy-MM-dd}']").Locator("xpath=..").ClickAsync();
    }

    private async Task CreateEmployeeAsync()
    {
        await Button("Thêm tài khoản").ClickAsync();
        var editor = Dialog("user-editor-dialog");
        var inputs = editor.Locator("input:not([type='hidden'])");
        await inputs.Nth(0).FillAsync("Nhân viên E2E");
        await inputs.Nth(1).FillAsync("employee-workforce-e2e");
        await inputs.Nth(2).FillAsync(Password);
        await inputs.Nth(3).FillAsync(Password);
        await editor.Locator("[data-slot='combobox-trigger']").ClickAsync();
        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = "Thu ngân" }).ClickAsync();
        await Button(editor, "Lưu tài khoản").ClickAsync();
        await Expect(editor).ToBeHiddenAsync();
    }

    private async Task AssertConsistentTimeInputAsync(string id)
    {
        var input = Page.Locator("#" + id);
        await Expect(input).ToHaveAttributeAsync("type", "time");
        await Expect(input).ToHaveAttributeAsync("step", "60");
        var classes = await input.GetAttributeAsync("class") ?? "";
        Assert.That(classes, Does.Contain("appearance-none").And.Contain("bg-background")
            .And.Contain("[&::-webkit-calendar-picker-indicator]:hidden"));
    }

    private async Task OpenWorkforceAsync()
    {
        await Page.GetByRole(AriaRole.Link, new() { Name = "Nhân sự", Exact = true }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Chấm công & lịch làm", Exact = true })).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }
}
