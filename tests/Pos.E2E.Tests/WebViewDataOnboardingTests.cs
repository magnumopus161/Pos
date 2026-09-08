using System.Text;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewDataOnboardingTests : WebViewFeatureFixture
{
    [Test]
    public async Task Csv_preview_commit_restart_and_batch_rollback_are_atomic()
    {
        const string csv = "#beans-and-bills-import,1,category\nkey,name,active\ne2e-drink,Danh mục import E2E,true\n";
        await Start(route: "/data-onboarding");
        await Upload("categories.csv", csv);
        await Button("Preview / dry-run").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("Chưa có dữ liệu nào được ghi");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "e2e-drink" })).ToContainTextAsync("Tạo");
        await Button("Ghi toàn bộ batch").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("Đã commit batch");

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/data-onboarding");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Lịch sử batch", Exact = true }).ClickAsync();
        var batch = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "categories.csv" });
        await Expect(batch).ToContainTextAsync("Đã commit");
        await batch.GetByRole(AriaRole.Button, new() { Name = "Rollback", Exact = true }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("Đã rollback toàn bộ batch");
        await Expect(batch).ToContainTextAsync("Đã rollback");

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Import CSV", Exact = true }).ClickAsync();
        await Upload("categories-again.csv", csv);
        await Button("Preview / dry-run").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "e2e-drink" })).ToContainTextAsync("Tạo");
    }

    [Test]
    public async Task Invalid_row_blocks_the_whole_import_and_checklist_has_actionable_blockers()
    {
        const string csv = "#beans-and-bills-import,1,category\nkey,name,active\ne2e-valid,Danh mục hợp lệ,true\ne2e-invalid,,true\n";
        await Start(route: "/data-onboarding");
        await Upload("invalid.csv", csv);
        await Button("Preview / dry-run").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("toàn bộ commit đang bị chặn");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "e2e-invalid" })).ToContainTextAsync("Thiếu tên danh mục");
        await Expect(Button("Ghi toàn bộ batch")).ToBeDisabledAsync();

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Checklist go-live", Exact = true }).ClickAsync();
        await Expect(Page.GetByText("Máy in hóa đơn", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Điểm đến backup", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Xác nhận sẵn sàng")).ToBeDisabledAsync();
    }

    private Task Upload(string name, string csv) => Page.Locator("#import-file").SetInputFilesAsync(new FilePayload
    {
        Name = name,
        MimeType = "text/csv",
        Buffer = Encoding.UTF8.GetBytes(csv),
    });
}
