using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[NonParallelizable]
public sealed class WebViewBranchReportTests : WebViewFeatureFixture
{
    [Test]
    public async Task Offline_branch_pack_exports_rejects_tampering_deduplicates_and_survives_restart()
    {
        await Start("open-shift", "/branch-reports");
        var database = Path.Combine(App.DataDirectory, "pos.db3");
        var settings = new SqliteSettingsStore(database);
        await settings.SetLocalStoreIdentityAsync(new LocalStoreIdentity(
            OrganizationId: "org-e2e", OrganizationName: "Chuỗi E2E",
            StoreId: "store-e2e", StoreCode: "E2E", StoreName: "Chi nhánh E2E",
            DeviceId: "device-e2e", DeviceName: "Máy E2E"));
        await Navigate("/branch-reports");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Báo cáo chi nhánh", Exact = true })).ToBeVisibleAsync();

        var exportDirectory = Path.Combine(App.DataDirectory, "branch-e2e");
        Directory.CreateDirectory(exportDirectory);
        await Page.Locator("#branch-report-destination").FillAsync(exportDirectory);
        await Button("Xuất báo cáo kỳ").ClickAsync();
        await Expect(Page.GetByText("Đã xuất báo cáo chi nhánh:", new() { Exact = false })).ToBeVisibleAsync();
        var valid = Directory.GetFiles(exportDirectory, "*.posreport").Single();
        var validation = BranchReportSerializer.Parse(await File.ReadAllTextAsync(valid));
        Assert.That(validation.IsValid, Is.True, validation.Error);
        Assert.That(validation.Package!.Snapshot.Identity.OrganizationId, Is.EqualTo("org-e2e"));
        Assert.That(Directory.GetFiles(exportDirectory, "*.partial-*"), Is.Empty);

        var duplicate = Path.Combine(exportDirectory, "duplicate.posreport");
        File.Copy(valid, duplicate);
        var tampered = Path.Combine(exportDirectory, "tampered.posreport");
        var json = await File.ReadAllTextAsync(valid);
        var changed = json.Replace("\"grossRevenue\":\"0\"", "\"grossRevenue\":\"999999\"", StringComparison.Ordinal);
        Assert.That(changed, Is.Not.EqualTo(json));
        await File.WriteAllTextAsync(tampered, changed);

        await Page.Locator("#branch-report-files").SetInputFilesAsync([valid, duplicate, tampered]);
        await Expect(Page.GetByText("3 file đã chọn", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Tổng hợp").ClickAsync();
        await Expect(Page.GetByText("Đã bỏ qua file trùng", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("File không hợp lệ", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Checksum báo cáo chi nhánh không khớp", new() { Exact = false })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Chi nhánh E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Chuỗi E2E", new() { Exact = true })).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/branch-reports");
        await Page.Locator("#branch-report-files").SetInputFilesAsync(valid);
        await Button("Tổng hợp").ClickAsync();
        await Expect(Page.GetByText("Chi nhánh E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("File không hợp lệ", new() { Exact = true })).ToHaveCountAsync(0);
    }
}
