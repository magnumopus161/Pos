using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[NonParallelizable]
public sealed class WebViewWorkforceTests : WebViewFeatureFixture
{
    [Test]
    public async Task Attendance_break_restart_schedule_and_reasoned_correction_are_durable()
    {
        await Start("open-shift", "/workforce");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Chấm công & lịch làm" })).ToBeVisibleAsync();

        await Button("Chấm vào").ClickAsync();
        await Expect(Page.GetByText("Đã ghi chấm công.", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Bắt đầu nghỉ").ClickAsync();
        await Expect(Button("Kết thúc nghỉ")).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        await Navigate("/workforce");
        await Expect(Button("Kết thúc nghỉ")).ToBeVisibleAsync();
        await Button("Kết thúc nghỉ").ClickAsync();
        await Button("Chấm ra").ClickAsync();
        await Expect(Button("Chấm vào")).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-attendance-id]").First).ToContainTextAsync("Quản trị E2E");

        await Page.GetByRole(AriaRole.Button, new() { Name = "Xếp lịch" }).ClickAsync();
        await Page.Locator("#schedule-start-time").FillAsync("22:00");
        await Page.Locator("#schedule-end-time").FillAsync("23:30");
        await Page.Locator("#schedule-note").FillAsync("Ca tối E2E");
        await Page.Locator("#schedule-reason").FillAsync("Bố trí lịch kiểm thử");
        await Button("Lưu lịch").ClickAsync();
        await Expect(Page.GetByText("Đã lưu lịch làm.", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-schedule-id]").Filter(new() { HasText = "Ca tối E2E" })).ToBeVisibleAsync();

        await Page.Locator("[data-attendance-id]").First.GetByRole(AriaRole.Button, new() { Name = "Sửa" }).ClickAsync();
        await Page.WaitForFunctionAsync("() => document.querySelector('#correct-out-time')?.value?.length > 0");
        var currentOut = TimeOnly.Parse(await Page.Locator("#correct-out-time").InputValueAsync());
        await Page.Locator("#correct-out-time").FillAsync(currentOut.AddHours(1).ToString("HH:mm"));
        await Page.Locator("#correct-reason").FillAsync("Bổ sung giờ ra chính xác");
        await Button("Lưu sửa công").ClickAsync();
        await Expect(Page.GetByText("Đã sửa công và ghi audit.", new() { Exact = true })).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        await Navigate("/workforce");
        await Expect(Page.Locator("[data-schedule-id]").Filter(new() { HasText = "Ca tối E2E" })).ToBeVisibleAsync();
        await Expect(Page.Locator("[data-attendance-id]").First).ToContainTextAsync("Quản trị E2E");
    }
}
