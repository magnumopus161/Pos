using Pos.Core;
using Pos.Data;
using SQLite;

namespace Pos.Core.Tests;

public sealed class DataOnboardingTests
{
    [Fact]
    public void Csv_parser_supports_quoted_values_and_rejects_wrong_template_version()
    {
        var csv = "#beans-and-bills-import,1,category\r\nkey,name,active\r\ndrink,\"Đồ uống, cà phê\",true\r\n";
        var document = DataImportCsv.Parse(csv, DataImportModule.Category);
        Assert.Equal("Đồ uống, cà phê", Assert.Single(document.Rows).Values["name"]);

        var wrongVersion = csv.Replace(",1,category", ",2,category", StringComparison.Ordinal);
        var error = Assert.Throws<InvalidOperationException>(() => DataImportCsv.Parse(wrongVersion, DataImportModule.Category));
        Assert.Contains("không được hỗ trợ", error.Message);
    }

    [Fact]
    public async Task Import_requires_dedicated_permission()
    {
        var context = await ContextAsync();
        try
        {
            var connection = new SQLiteAsyncConnection(context.Database,
                SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
            await connection.ExecuteAsync("DELETE FROM role_claims WHERE RoleId = ? AND ClaimKey = ?",
                AccessPolicy.AdministratorRoleId, PermissionClaimCatalog.Key(PosPermission.DataImportManage));
            context.Auth.Logout();
            Assert.True((await context.Auth.LoginAsync("admin", "admin-password")).Success);

            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => context.Service.PreviewAsync(DataImportModule.Category,
                ImportDuplicatePolicy.Reject, DataImportCsv.Template(DataImportModule.Category)));
        }
        finally { context.Dispose(); }
    }

    [Fact]
    public async Task Dry_run_and_invalid_rows_never_partially_commit()
    {
        var context = await ContextAsync();
        try
        {
            var csv = "#beans-and-bills-import,1,category\nkey,name,active\ndrink,Đồ uống,true\nfood,,true\n";
            var preview = await context.Service.PreviewAsync(DataImportModule.Category, ImportDuplicatePolicy.Reject, csv);
            Assert.False(preview.CanCommit);
            Assert.Equal(1, preview.ErrorCount);
            Assert.Empty(await new SqliteCategoryStore(context.Database).AllAsync());

            await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.CommitAsync(
                DataImportModule.Category, ImportDuplicatePolicy.Reject, "categories.csv", csv, preview.Fingerprint));
            Assert.Empty(await new SqliteCategoryStore(context.Database).AllAsync());
            Assert.Empty(await context.Service.BatchesAsync());
        }
        finally { context.Dispose(); }
    }

    [Fact]
    public async Task Unexpected_failure_during_commit_rolls_back_every_row_and_batch_record()
    {
        var context = await ContextAsync();
        try
        {
            const string csv = "#beans-and-bills-import,1,category\nkey,name,active\nfirst,Danh mục thứ nhất,true\nsecond,Danh mục thứ hai,true\n";
            var service = new SqliteDataOnboardingService(context.Database, context.Root, context.Auth, context.Settings, new ThrowOnRow(4));
            var preview = await service.PreviewAsync(DataImportModule.Category, ImportDuplicatePolicy.Reject, csv);
            Assert.True(preview.CanCommit);

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.CommitAsync(DataImportModule.Category,
                ImportDuplicatePolicy.Reject, "fault.csv", csv, preview.Fingerprint));

            Assert.Empty(await new SqliteCategoryStore(context.Database).AllAsync());
            Assert.Empty(await service.BatchesAsync());
        }
        finally { context.Dispose(); }
    }

    [Fact]
    public async Task Import_supports_all_required_modules_with_stable_references()
    {
        var context = await ContextAsync(inventory: true, purchasing: true);
        try
        {
            await Commit(context, DataImportModule.Category, "#beans-and-bills-import,1,category\nkey,name,active\ndrink,Đồ uống,true\n");
            await Commit(context, DataImportModule.Product, "#beans-and-bills-import,1,product\nkey,name,price,category_key,available\ncoffee,Cà phê,30000,drink,true\n");
            await Commit(context, DataImportModule.Option, "#beans-and-bills-import,1,option\ngroup_key,group_name,mode,min_selections,max_selections,value_key,value_name,price_adjustment,available\nsize,Kích cỡ,Single,1,1,large,Lớn,5000,true\n");
            await Commit(context, DataImportModule.Customer, "#beans-and-bills-import,1,customer\nkey,phone,name,tier,email,birthday,note,active\nc1,0901234567,Nguyễn An,Thành viên,a@example.com,1990-01-02,Ghi chú,true\n");
            await Commit(context, DataImportModule.Ingredient, "#beans-and-bills-import,1,ingredient\nkey,name,unit,group,minimum_stock,active\nbean,Hạt cà phê,g,Nguyên liệu,100,true\n");
            await Commit(context, DataImportModule.OpeningStock, "#beans-and-bills-import,1,openingstock\nkey,ingredient_key,quantity,unit_cost\nopen-bean,bean,1000,200\n");
            await Commit(context, DataImportModule.Supplier, "#beans-and-bills-import,1,supplier\nkey,name,phone,email,address,note,active\ns1,NCC A,0900000000,ncc@example.com,,,true\n");

            var product = Assert.Single(await new SqliteProductStore(context.Database).AllAsync(), item => item.Name == "Cà phê");
            Assert.Equal("Đồ uống", product.Category);
            Assert.Contains(await new SqliteOptionGroupStore(context.Database).AllAsync(), group => group.Label == "Kích cỡ");
            Assert.Single(await new SqliteCustomerStore(context.Database).AllAsync());
            var inventory = new SqliteInventoryStore(context.Database);
            Assert.Single(await inventory.IngredientsAsync());
            Assert.Equal(1000m, Assert.Single(await inventory.StockAsync()).OnHand);
            Assert.Single(await inventory.SuppliersAsync());
            Assert.Equal(7, (await context.Service.BatchesAsync()).Count);
        }
        finally { context.Dispose(); }
    }

    [Fact]
    public async Task Duplicate_policy_is_explicit_and_update_uses_stable_key()
    {
        var context = await ContextAsync();
        try
        {
            const string first = "#beans-and-bills-import,1,category\nkey,name,active\ndrink,Đồ uống,true\n";
            await Commit(context, DataImportModule.Category, first);
            const string changed = "#beans-and-bills-import,1,category\nkey,name,active\ndrink,Đồ uống mới,true\n";

            var rejected = await context.Service.PreviewAsync(DataImportModule.Category, ImportDuplicatePolicy.Reject, changed);
            Assert.False(rejected.CanCommit);
            Assert.Equal(ImportRowAction.Invalid, Assert.Single(rejected.Rows).Action);
            var skipped = await context.Service.PreviewAsync(DataImportModule.Category, ImportDuplicatePolicy.Skip, changed);
            Assert.Equal(ImportRowAction.Skip, Assert.Single(skipped.Rows).Action);
            await context.Service.CommitAsync(DataImportModule.Category, ImportDuplicatePolicy.Skip, "skip.csv", changed, skipped.Fingerprint);
            Assert.Equal("Đồ uống", Assert.Single(await new SqliteCategoryStore(context.Database).AllAsync()).Name);
            var referencingProduct = await context.Service.PreviewAsync(DataImportModule.Product, ImportDuplicatePolicy.Reject,
                "#beans-and-bills-import,1,product\nkey,name,price,category_key,available\ncoffee,Cà phê,30000,drink,true\n");
            Assert.True(referencingProduct.CanCommit); // skip still establishes the stable-key mapping for later modules

            var updated = await context.Service.PreviewAsync(DataImportModule.Category, ImportDuplicatePolicy.Update, changed);
            Assert.Equal(ImportRowAction.Update, Assert.Single(updated.Rows).Action);
            await context.Service.CommitAsync(DataImportModule.Category, ImportDuplicatePolicy.Update, "update.csv", changed, updated.Fingerprint);
            Assert.Equal("Đồ uống mới", Assert.Single(await new SqliteCategoryStore(context.Database).AllAsync()).Name);
        }
        finally { context.Dispose(); }
    }

    [Fact]
    public async Task Batch_rollback_restores_data_and_blocks_when_dependency_exists()
    {
        var context = await ContextAsync();
        try
        {
            var category = await Commit(context, DataImportModule.Category, "#beans-and-bills-import,1,category\nkey,name,active\ndrink,Đồ uống,true\n");
            var rollback = await context.Service.RollbackAsync(category.Id);
            Assert.True(rollback.Success);
            Assert.Empty(await new SqliteCategoryStore(context.Database).AllAsync());

            category = await Commit(context, DataImportModule.Category, "#beans-and-bills-import,1,category\nkey,name,active\ndrink,Đồ uống,true\n");
            await Commit(context, DataImportModule.Product, "#beans-and-bills-import,1,product\nkey,name,price,category_key,available\ncoffee,Cà phê,30000,drink,true\n");
            rollback = await context.Service.RollbackAsync(category.Id);
            Assert.False(rollback.Success);
            Assert.Contains("món sử dụng", rollback.Message);
            Assert.Equal(ImportBatchStatus.RollbackBlocked, (await context.Service.BatchesAsync()).Single(batch => batch.Id == category.Id).Status);
        }
        finally { context.Dispose(); }
    }

    [Fact]
    public async Task Preview_fingerprint_prevents_committing_changed_file_and_disabled_module_is_rejected()
    {
        var context = await ContextAsync();
        try
        {
            const string csv = "#beans-and-bills-import,1,category\nkey,name,active\ndrink,Đồ uống,true\n";
            var preview = await context.Service.PreviewAsync(DataImportModule.Category, ImportDuplicatePolicy.Reject, csv);
            await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.CommitAsync(DataImportModule.Category,
                ImportDuplicatePolicy.Reject, "changed.csv", csv.Replace("Đồ uống", "Món ăn"), preview.Fingerprint));

            var inventory = await context.Service.PreviewAsync(DataImportModule.Ingredient, ImportDuplicatePolicy.Reject,
                "#beans-and-bills-import,1,ingredient\nkey,name,unit,group,minimum_stock,active\nbean,Hạt,g,,0,true\n");
            Assert.False(inventory.CanCommit);
            Assert.Contains("chưa được bật", Assert.Single(inventory.GlobalErrors));
        }
        finally { context.Dispose(); }
    }

    [Fact]
    public async Task First_run_prompt_and_wizard_progress_are_validated_and_survive_service_recreation()
    {
        var context = await ContextAsync();
        try
        {
            Assert.False(await context.Service.FirstRunPendingAsync());
            await context.Service.BeginFirstRunAsync();
            Assert.True(await context.Service.FirstRunPendingAsync());

            var initial = await context.Service.ProgressAsync();
            Assert.Equal("seller-vat", initial.CurrentStepCode);
            Assert.Null(initial.StartedAt);

            var saved = await context.Service.SetCurrentStepAsync("backup");
            Assert.False(await context.Service.FirstRunPendingAsync());
            Assert.Equal("backup", saved.CurrentStepCode);
            Assert.NotNull(saved.StartedAt);
            Assert.Equal("Quản trị", saved.UpdatedBy);

            var recreated = new SqliteDataOnboardingService(context.Database, context.Root, context.Auth, context.Settings);
            var resumed = await recreated.ProgressAsync();
            Assert.Equal("backup", resumed.CurrentStepCode);
            Assert.Equal(saved.StartedAt, resumed.StartedAt);
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => recreated.SetCurrentStepAsync("unknown"));
        }
        finally { context.Dispose(); }
    }

    [Fact]
    public async Task Go_live_confirmation_is_blocked_until_required_checks_are_ready()
    {
        var context = await ContextAsync();
        try
        {
            var checklist = await context.Service.ChecklistAsync();
            Assert.False(checklist.CanGoLive);
            Assert.Contains(checklist.Checks, check => check.Code == "printer" && check.State == OnboardingCheckState.NeedsAttention);
            Assert.Contains(checklist.Checks, check => check.Code == "backup" && check.ActionPath == "/data-protection");
            await Assert.ThrowsAsync<InvalidOperationException>(() => context.Service.ConfirmGoLiveAsync());
        }
        finally { context.Dispose(); }
    }

    private static async Task<DataImportBatch> Commit(TestContext context, DataImportModule module, string csv, ImportDuplicatePolicy policy = ImportDuplicatePolicy.Reject)
    {
        var preview = await context.Service.PreviewAsync(module, policy, csv);
        Assert.True(preview.CanCommit, string.Join("; ", preview.GlobalErrors.Concat(preview.Rows.Where(row => row.Action == ImportRowAction.Invalid).Select(row => row.Message))));
        return await context.Service.CommitAsync(module, policy, $"{module}.csv", csv, preview.Fingerprint);
    }

    private static async Task<TestContext> ContextAsync(bool inventory = false, bool purchasing = false)
    {
        var root = Path.Combine(Path.GetTempPath(), $"pos-onboarding-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        var database = Path.Combine(root, "pos.db3");
        var users = new SqliteUserStore(database);
        var auth = new AuthSession(users, new SqliteWorkSessionStore(database), new Pbkdf2PasswordHasher());
        Assert.True((await auth.SetupAdministratorAsync("Quản trị", "admin", "admin-password")).Success);
        Assert.True((await auth.LoginAsync("admin", "admin-password")).Success);
        var settings = new SqliteSettingsStore(database);
        await settings.SetFeatureToggleSettingsAsync(new(InventoryEnabled: inventory, PurchasingEnabled: purchasing));
        return new(root, database, auth, settings, new SqliteDataOnboardingService(database, root, auth, settings));
    }

    private sealed class ThrowOnRow(int rowNumber) : IDataImportFaultInjector
    {
        public void BeforeApply(DataImportModule module, int currentRow)
        {
            if (currentRow == rowNumber) throw new InvalidOperationException("Injected import fault.");
        }
    }

    private sealed record TestContext(string Root, string Database, AuthSession Auth, SqliteSettingsStore Settings, SqliteDataOnboardingService Service) : IDisposable
    {
        public void Dispose()
        {
            GC.Collect(); GC.WaitForPendingFinalizers();
            try { Directory.Delete(Root, true); } catch { }
        }
    }
}
