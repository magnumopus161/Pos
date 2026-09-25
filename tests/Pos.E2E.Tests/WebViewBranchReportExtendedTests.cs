using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[NonParallelizable]
public sealed class WebViewBranchReportExtendedTests : WebViewFeatureFixture
{
    private async Task ConfigureIdentity(bool viaUi = false)
    {
        if (viaUi)
        {
            // The restore must run without a SQLite connection owned by the test process.
            await Navigate("/settings");
            foreach (var (id, value) in new[]
            {
                ("local-organization-id", "org-e2e"), ("local-organization-name", "Chuỗi E2E"),
                ("local-store-id", "store-e2e"), ("local-store-code", "E2E"),
                ("local-store-name", "Chi nhánh E2E"), ("local-device-id", "device-e2e"),
                ("local-device-name", "Máy E2E")
            }) await Page.Locator("#" + id).FillAsync(value);
            await Button("Lưu định danh").ClickAsync();
        }
        else
        {
            await new SqliteSettingsStore(Path.Combine(App.DataDirectory, "pos.db3"))
                .SetLocalStoreIdentityAsync(new LocalStoreIdentity(
                    OrganizationId: "org-e2e", OrganizationName: "Chuỗi E2E",
                    StoreId: "store-e2e", StoreCode: "E2E", StoreName: "Chi nhánh E2E",
                    DeviceId: "device-e2e", DeviceName: "Máy E2E"));
        }
        await Navigate("/branch-reports");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Báo cáo chi nhánh", Exact = true })).ToBeVisibleAsync();
    }

    private async Task<string> Export(string folder)
    {
        Directory.CreateDirectory(folder);
        await Page.Locator("#branch-report-destination").FillAsync(folder);
        await Button("Xuất báo cáo kỳ").ClickAsync();
        await Expect(Page.GetByText("Đã xuất báo cáo chi nhánh:", new() { Exact = false })).ToBeVisibleAsync();
        return Directory.GetFiles(folder, "*.posreport").OrderBy(File.GetLastWriteTimeUtc).Last();
    }

    [Test]
    public async Task Period_picker_exports_day_and_long_range_from_selected_blazor_state()
    {
        await Start("open-shift", "/branch-reports");
        await ConfigureIdentity();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var folder = Path.Combine(App.DataDirectory, "branch-period-e2e");
        var first = await Export(folder);
        var day = BranchReportSerializer.Parse(await File.ReadAllTextAsync(first));
        Assert.That(day.IsValid, Is.True, day.Error);
        Assert.That(day.Package!.Snapshot.PeriodStart, Is.EqualTo(today));
        Assert.That(day.Package.Snapshot.PeriodEnd, Is.EqualTo(today));

        await PickDate("branch-report-from", today.AddDays(-30));
        await Expect(Page.Locator("#branch-report-from")).ToContainTextAsync(today.AddDays(-30).ToString("dd/MM/yyyy"));
        await Button("Xuất báo cáo kỳ").ClickAsync();
        for (var attempt = 0; attempt < 60 && Directory.GetFiles(folder, "*.posreport").Length < 2; attempt++)
            await Task.Delay(100);
        Assert.That(Directory.GetFiles(folder, "*.posreport"), Has.Length.EqualTo(2),
            await Page.Locator("main").InnerTextAsync());
        var other = Directory.GetFiles(folder, "*.posreport").Single(path => path != first);
        var range = BranchReportSerializer.Parse(await File.ReadAllTextAsync(other));
        Assert.That(range.IsValid, Is.True, range.Error);
        Assert.That(range.Package!.Snapshot.PeriodStart, Is.EqualTo(today.AddDays(-30)));
        Assert.That(range.Package.Snapshot.PeriodEnd, Is.EqualTo(today));
        Assert.That(Directory.GetFiles(folder, "*.partial-*"), Is.Empty);
    }

    [Test]
    public async Task Bad_json_empty_schema_and_oversize_uploads_keep_valid_branch_visible()
    {
        await Start("open-shift", "/branch-reports");
        await ConfigureIdentity();
        var folder = Path.Combine(App.DataDirectory, "branch-invalid-e2e");
        var valid = await Export(folder);
        var malformed = Path.Combine(folder, "malformed.posreport");
        var missing = Path.Combine(folder, "missing-schema.posreport");
        var empty = Path.Combine(folder, "empty.posreport");
        var oversized = Path.Combine(folder, "oversized.posreport");
        await File.WriteAllTextAsync(malformed, "{ invalid json");
        await File.WriteAllTextAsync(missing, "{}");
        await File.WriteAllTextAsync(empty, "");
        await File.WriteAllBytesAsync(oversized, new byte[BranchReportSerializer.MaximumBytes + 1]);
        await Page.Locator("#branch-report-files").SetInputFilesAsync([valid, malformed, missing, empty, oversized]);
        await Expect(Page.GetByText("5 file đã chọn", new() { Exact = true })).ToBeVisibleAsync();
        await Button("Tổng hợp").ClickAsync();
        await Expect(Page.GetByText("Chi nhánh E2E", new() { Exact = true })).ToBeVisibleAsync();
        var errors = Page.GetByText("File không hợp lệ", new() { Exact = true }).Locator("xpath=..");
        foreach (var name in new[] { "malformed.posreport", "missing-schema.posreport", "empty.posreport", "oversized.posreport" })
            await Expect(errors).ToContainTextAsync(name);
        await Expect(Page.GetByText("Đã tổng hợp 1 chi nhánh", new() { Exact = false })).ToBeVisibleAsync();
    }

    [Test]
    public async Task Report_only_account_can_export_but_not_aggregate_and_cashier_is_denied()
    {
        await Start("open-shift", "/users");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Vai trò & quyền" }).ClickAsync();
        await Button("Thêm vai trò").ClickAsync();
        var role = Dialog("role-editor-dialog");
        await role.Locator("#role-name").FillAsync("Chỉ báo cáo E2E");
        await role.Locator("#role-permissions [data-slot='field']").Filter(new() { HasText = "Reports.Orders" })
            .GetByRole(AriaRole.Switch).CheckAsync();
        await role.Locator("#role-permissions [data-slot='field']").Filter(new() { HasText = "Sales.Access" })
            .GetByRole(AriaRole.Switch).CheckAsync();
        await Button(role, "Lưu vai trò").ClickAsync();
        await Expect(role).ToBeHiddenAsync();
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Tài khoản" }).ClickAsync();
        await AddUser("branch-report-e2e", "Chỉ báo cáo E2E");
        await AddUser("cashier-branch-e2e", "Thu ngân");

        await Navigate("/logout");
        await Login("branch-report-e2e");
        await OpenShift();
        await ConfigureIdentity();
        await Expect(Button("Xuất báo cáo kỳ")).ToBeVisibleAsync();
        await Expect(Page.GetByText("Cần quyền nhập liệu")).ToBeVisibleAsync();
        await Expect(Button("Tổng hợp")).ToHaveCountAsync(0);
        await Export(Path.Combine(App.DataDirectory, "branch-report-only-e2e"));
        await Navigate("/logout");
        await Login("cashier-branch-e2e");
        await OpenShift();
        await Navigate("/branch-reports");
        await Expect(Button("Xuất báo cáo kỳ")).ToHaveCountAsync(0);
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Không có quyền truy cập" })).ToBeVisibleAsync();
    }

    private async Task AddUser(string name, string roleName)
    {
        await Button("Thêm tài khoản").ClickAsync();
        var user = Dialog("user-editor-dialog");
        await user.Locator("#user-display-name").FillAsync(name);
        await user.Locator("#user-username").FillAsync(name);
        await user.Locator("#user-password").FillAsync(Password);
        await user.Locator("#user-password-confirmation").FillAsync(Password);
        await user.Locator("[data-slot='combobox-trigger']").ClickAsync();
        await Page.Locator("#user-role-list [data-slot='combobox-item']").Filter(new() { HasText = roleName }).ClickAsync();
        await Button(user, "Lưu tài khoản").ClickAsync();
        await Expect(user).ToBeHiddenAsync();
    }

    [Test]
    public async Task Export_and_import_preserve_paid_order_history_and_revenue()
    {
        await Start("open-shift", "/menu-management");
        await CreateProduct();
        await Navigate("/");
        await AddToCart();
        await Button("Hoàn tất").ClickAsync();
        var code = await PayCash();
        await Navigate("/history");
        await Expect(Page.GetByText(code, new() { Exact = false }).First).ToBeVisibleAsync();
        var historyBefore = await Page.Locator("main").InnerTextAsync();
        await Navigate("/cash-ledger");
        var cashBefore = await Page.GetByRole(AriaRole.Table, new() { Name = "Sổ quỹ trong ca" }).InnerTextAsync();
        await ConfigureIdentity(viaUi: true);
        await Navigate("/data-protection");
        await Button("Sao lưu ngay").ClickAsync();
        await Expect(Page.Locator("[data-slot='alert-description']").GetByText("Đã tạo backup:", new() { Exact = false })).ToBeVisibleAsync();
        var backup = Directory.GetFiles(Path.Combine(App.DataDirectory, "backups"), "*.bbbackup").Single();
        await Navigate("/branch-reports");
        await Navigate("/reports/daily");
        var reportBefore = await Page.Locator("[data-slot='card']").Filter(new() { Has = Page.GetByText("Đơn hoàn tất", new() { Exact = true }) }).InnerTextAsync();
        await Navigate("/branch-reports");
        var file = await Export(Path.Combine(App.DataDirectory, "branch-downstream-e2e"));
        var snapshot = BranchReportSerializer.Parse(await File.ReadAllTextAsync(file));
        Assert.That(snapshot.IsValid, Is.True, snapshot.Error);
        Assert.That(snapshot.Package!.Snapshot.GrossRevenue, Is.EqualTo(50_000m));
        Assert.That(snapshot.Package.Snapshot.OrderCount, Is.EqualTo(1));
        await Page.Locator("#branch-report-files").SetInputFilesAsync(file);
        await Button("Tổng hợp").ClickAsync();
        await Expect(Page.GetByText("Chi nhánh E2E", new() { Exact = true })).ToBeVisibleAsync();
        await Navigate("/history");
        await Expect(Page.GetByText(code, new() { Exact = false }).First).ToBeVisibleAsync();
        Assert.That(await Page.Locator("main").InnerTextAsync(), Is.EqualTo(historyBefore));
        await Navigate("/cash-ledger");
        Assert.That(await Page.GetByRole(AriaRole.Table, new() { Name = "Sổ quỹ trong ca" }).InnerTextAsync(), Is.EqualTo(cashBefore));
        await Navigate("/reports/daily");
        var reportAfter = await Page.Locator("[data-slot='card']").Filter(new() { Has = Page.GetByText("Đơn hoàn tất", new() { Exact = true }) }).InnerTextAsync();
        Assert.That(reportAfter, Is.EqualTo(reportBefore));
        await Navigate("/history");
        await Expect(Page.GetByText(code, new() { Exact = false }).First).ToBeVisibleAsync();
        Assert.That(File.Exists(backup), Is.True, "Branch operations must not remove an existing verified backup.");

        await Navigate("/data-protection");
        await Page.Locator("#restore-file").SetInputFilesAsync(backup);
        await Expect(Page.GetByText("Backup hợp lệ", new() { Exact = true })).ToBeVisibleAsync(new() { Timeout = 30_000 });
        var identityConfirmation = Page.Locator("#restore-device-identity");
        if (await identityConfirmation.IsVisibleAsync()) await identityConfirmation.CheckAsync();
        await Page.Locator("#restore-confirmation").FillAsync("KHÔI PHỤC");
        await Expect(Button("Kiểm tra và chuẩn bị restore")).ToBeEnabledAsync();
        await Button("Kiểm tra và chuẩn bị restore").ClickAsync();
        await Expect(Page.Locator("[data-slot='alert-description']").GetByText("Restore đã sẵn sàng", new() { Exact = false })).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        if (await Page.Locator("#opening-cash").IsVisibleAsync()) await OpenShift();
        await Navigate("/history");
        await Expect(Page.GetByText(code, new() { Exact = false }).First).ToBeVisibleAsync();
        Assert.That(await Page.Locator("main").InnerTextAsync(), Is.EqualTo(historyBefore));
        await Navigate("/cash-ledger");
        Assert.That(await Page.GetByRole(AriaRole.Table, new() { Name = "Sổ quỹ trong ca" }).InnerTextAsync(), Is.EqualTo(cashBefore));
        await Navigate("/reports/daily");
        var reportAfterRestore = await Page.Locator("[data-slot='card']").Filter(new() { Has = Page.GetByText("Đơn hoàn tất", new() { Exact = true }) }).InnerTextAsync();
        Assert.That(reportAfterRestore, Is.EqualTo(reportBefore));
        await Navigate("/history");
        await Expect(Page.GetByText(code, new() { Exact = false }).First).ToBeVisibleAsync();
    }
}
