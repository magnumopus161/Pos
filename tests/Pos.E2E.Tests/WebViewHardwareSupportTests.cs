using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewHardwareSupportTests : WebViewFeatureFixture
{
    private ILocator UserEditor => Dialog("user-editor-dialog");

    [Test]
    public async Task Device_checks_are_bounded_retryable_and_survive_restart_with_correlation_ids()
    {
        await Start("open-shift", "/hardware-support");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Kiểm tra thiết bị" })).ToBeVisibleAsync();

        await Button("In thử hóa đơn").ClickAsync();
        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("Máy in hóa đơn đã nhận.*Mã đối chiếu"))).ToBeVisibleAsync();
        var receiptRow = Page.GetByLabel("Kết quả kiểm tra thiết bị").Locator(":scope > div").First;
        await Expect(receiptRow).ToContainTextAsync("Thành công");

        await Button("In thử tem").ClickAsync();
        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("Máy in tem đang tắt.*Mã đối chiếu"))).ToBeVisibleAsync();
        await Button("Thử mở két").ClickAsync();
        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("Két tiền chưa được cấu hình.*Mã đối chiếu"))).ToBeVisibleAsync();

        await Page.Locator("#support-network-host").FillAsync("");
        await Page.Locator("#support-network-port").FillAsync("9100");
        await Button("Kiểm tra mạng").ClickAsync();
        await Expect(Page.GetByText(new System.Text.RegularExpressions.Regex("Không thể hoàn tất kiểm tra thiết bị.*Mã đối chiếu"))).ToBeVisibleAsync();
        await Button("Kiểm tra mạng").ClickAsync();
        await Expect(Page.GetByLabel("Kết quả kiểm tra thiết bị").Locator(":scope > div")).ToHaveCountAsync(5);

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/hardware-support");
        await Expect(Page.GetByLabel("Kết quả kiểm tra thiết bị").Locator(":scope > div")).ToHaveCountAsync(5);
    }

    [Test]
    public async Task Cashier_cannot_see_or_open_hardware_support()
    {
        await Start("open-shift", "/users");
        await Button("Thêm tài khoản").ClickAsync();
        var inputs = UserEditor.Locator("input:not([type='hidden'])");
        await inputs.Nth(0).FillAsync("Thu ngân thiết bị");
        await inputs.Nth(1).FillAsync("cashier-hardware");
        await inputs.Nth(2).FillAsync(Password);
        await inputs.Nth(3).FillAsync(Password);
        await UserEditor.Locator("[data-slot='combobox-trigger']").ClickAsync();
        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = "Thu ngân" }).ClickAsync();
        await Button(UserEditor, "Lưu tài khoản").ClickAsync();
        await Expect(UserEditor).ToBeHiddenAsync();

        await Navigate("/logout");
        await Login("cashier-hardware");
        await OpenShift();
        await Expect(Page.GetByRole(AriaRole.Link, new() { Name = "Kiểm tra thiết bị", Exact = true })).ToHaveCountAsync(0);
        await Navigate("/hardware-support");
        await Expect(Page.GetByText("Không có quyền truy cập", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
    }

    [Test]
    public async Task Diagnostic_export_and_narrow_layout_keep_truthful_certification_guidance()
    {
        await Start("open-shift", "/hardware-support");
        await Page.SetViewportSizeAsync(390, 844);
        await Expect(Page.GetByText("Not certified", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Xuất gói chẩn đoán").ClickAsync();
        await Expect(Page.GetByText("Đã tạo gói chẩn đoán đã che dữ liệu nhạy cảm.")).ToBeVisibleAsync();
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }
}
