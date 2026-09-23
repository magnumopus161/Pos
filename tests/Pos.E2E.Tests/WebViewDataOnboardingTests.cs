using System.Text;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewDataOnboardingTests : WebViewFeatureFixture
{
    [Test]
    public async Task Store_setup_wizard_resumes_after_restart_without_blocking_sales()
    {
        await Start(route: "/store-setup");
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Thiết lập cửa hàng từng bước" })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Bước 1/8", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Thông tin cửa hàng và thuế", new() { Exact = true })).ToBeVisibleAsync();

        for (var step = 0; step < 4; step++) await Button("Tiếp tục").ClickAsync();
        await Expect(Page.GetByText("Bước 5/8", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Sao lưu dữ liệu", Exact = true })).ToBeVisibleAsync();

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/store-setup");
        await Expect(Page.GetByText("Bước 5/8", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByRole(AriaRole.Heading, new() { Name = "Sao lưu dữ liệu", Exact = true })).ToBeVisibleAsync();
        for (var step = 0; step < 3; step++) await Button("Tiếp tục").ClickAsync();
        await Expect(Page.GetByText("Bước 8/8", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Một số mục bắt buộc chưa đạt.", new() { Exact = false })).ToBeVisibleAsync();
        await Button("Vào bán hàng").ClickAsync();
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }

    [Test]
    public async Task Csv_preview_commit_restart_and_batch_rollback_are_atomic()
    {
        const string csv = "#beans-and-bills-import,1,category\nkey,name,active\ne2e-drink,Danh mục import E2E,true\n";
        await Start(route: "/data-onboarding");
        await Upload("categories.csv", csv);
        await Button("Preview / dry-run").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("Chưa có dữ liệu nào được ghi");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "e2e-drink" })).ToContainTextAsync("Tạo");
        await Button("Nhập toàn bộ").ClickAsync();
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
        await Expect(Button("Nhập toàn bộ")).ToBeDisabledAsync();

        await Page.GetByRole(AriaRole.Tab, new() { Name = "Checklist go-live", Exact = true }).ClickAsync();
        await Expect(Page.GetByText("Máy in hóa đơn", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Page.GetByText("Điểm đến backup", new() { Exact = true })).ToBeVisibleAsync();
        await Expect(Button("Xác nhận sẵn sàng")).ToBeDisabledAsync();
    }

    [Test]
    public async Task All_supported_modules_commit_through_ui_and_batch_history_survives_restart()
    {
        await Start(route: "/data-onboarding");
        await Import(DataImportModule.Category, "categories.csv", "#beans-and-bills-import,1,category\nkey,name,active\ndrink-import,Đồ uống import E2E,true\n");
        await Import(DataImportModule.Product, "products.csv", "#beans-and-bills-import,1,product\nkey,name,price,category_key,available\ncoffee-import,Cà phê import E2E,30000,drink-import,true\n");
        await Import(DataImportModule.Option, "options.csv", "#beans-and-bills-import,1,option\ngroup_key,group_name,mode,min_selections,max_selections,value_key,value_name,price_adjustment,available\nsize-import,Kích cỡ import,Single,1,1,large-import,Lớn import,5000,true\n");
        await Import(DataImportModule.Customer, "customers.csv", "#beans-and-bills-import,1,customer\nkey,phone,name,tier,email,birthday,note,active\nc-import,0901234567,Khách import E2E,Thành viên,uat@example.test,1990-01-02,Ghi chú,true\n");

        await Navigate("/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật kho nguyên liệu", Exact = true }).CheckAsync();
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật NCC & nhập hàng", Exact = true }).CheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Navigate("/data-onboarding");
        await Import(DataImportModule.Ingredient, "ingredients.csv", "#beans-and-bills-import,1,ingredient\nkey,name,unit,group,minimum_stock,active\nbean-import,Hạt import E2E,g,Nguyên liệu,100,true\n");
        await Import(DataImportModule.OpeningStock, "opening-stock.csv", "#beans-and-bills-import,1,openingstock\nkey,ingredient_key,quantity,unit_cost\nopen-bean-import,bean-import,1000,200\n");
        await Import(DataImportModule.Supplier, "suppliers.csv", "#beans-and-bills-import,1,supplier\nkey,name,phone,email,address,note,active\ns-import,NCC import E2E,0900000000,ncc@example.test,,,true\n");

        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/data-onboarding");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Lịch sử batch", Exact = true }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "Đã commit" })).ToHaveCountAsync(7);
        await Expect(Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
    }

    [Test]
    public async Task Duplicate_policies_disabled_dependency_and_retry_recovery_are_visible_and_atomic()
    {
        const string original = "#beans-and-bills-import,1,category\nkey,name,active\ndrink-duplicate,Đồ uống gốc,true\n";
        const string changed = "#beans-and-bills-import,1,category\nkey,name,active\ndrink-duplicate,Đồ uống cập nhật,true\n";
        await Start(route: "/data-onboarding");
        await Import(DataImportModule.Category, "category-original.csv", original);

        await SelectModule(DataImportModule.Category);
        await Upload("category-reject.csv", changed);
        await Button("Preview / dry-run").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("toàn bộ commit đang bị chặn");
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "drink-duplicate" })).ToContainTextAsync("Lỗi");
        await Expect(Button("Nhập toàn bộ")).ToBeDisabledAsync();

        await Page.Locator("#duplicate-policy").SelectOptionAsync("Skip");
        await Button("Preview / dry-run").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "drink-duplicate" })).ToContainTextAsync("Bỏ qua");
        await Button("Nhập toàn bộ").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("bỏ qua 1");

        await Page.Locator("#duplicate-policy").SelectOptionAsync("Update");
        await Upload("category-update.csv", changed);
        await Button("Preview / dry-run").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "drink-duplicate" })).ToContainTextAsync("Cập nhật");
        await Button("Nhập toàn bộ").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("cập nhật 1");

        await Page.Locator("#duplicate-policy").SelectOptionAsync("Reject");
        await Import(DataImportModule.Product, "dependent-product.csv", "#beans-and-bills-import,1,product\nkey,name,price,category_key,available\ncoffee-dependent,Cà phê phụ thuộc,30000,drink-duplicate,true\n");
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Lịch sử batch", Exact = true }).ClickAsync();
        var categoryBatch = Page.GetByRole(AriaRole.Row).Filter(new() { HasText = "category-update.csv" });
        await categoryBatch.GetByRole(AriaRole.Button, new() { Name = "Rollback", Exact = true }).ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("món sử dụng");
        await Expect(categoryBatch).ToContainTextAsync("Rollback bị chặn");

        await Navigate("/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật nhập dữ liệu", Exact = true }).UncheckAsync();
        await Button("Lưu tính năng").ClickAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/data-onboarding");
        await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/access-denied$"));
        await Navigate("/");
        await Expect(Page.GetByPlaceholder("Tìm kiếm sản phẩm...")).ToBeVisibleAsync();
    }

    private async Task Import(DataImportModule module, string name, string csv)
    {
        await SelectModule(module);
        await Upload(name, csv);
        await Button("Preview / dry-run").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("Chưa có dữ liệu nào được ghi");
        await Button("Nhập toàn bộ").ClickAsync();
        await Expect(Page.GetByRole(AriaRole.Status)).ToContainTextAsync("Đã commit batch");
    }

    private async Task SelectModule(DataImportModule module)
    {
        await Page.GetByRole(AriaRole.Tab, new() { Name = "Import CSV", Exact = true }).ClickAsync();
        await Page.Locator("#import-module").SelectOptionAsync(module.ToString());
    }

    private Task Upload(string name, string csv) => Page.Locator("#import-file").SetInputFilesAsync(new FilePayload
    {
        Name = name,
        MimeType = "text/csv",
        Buffer = Encoding.UTF8.GetBytes(csv),
    });
}
