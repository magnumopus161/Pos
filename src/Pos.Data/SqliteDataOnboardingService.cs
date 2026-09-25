using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("data_import_batches")]
internal sealed class DataImportBatchRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public int Module { get; set; }
    public int DuplicatePolicy { get; set; }
    public string FileName { get; set; } = "";
    public string FileSha256 { get; set; } = "";
    public int CreatedCount { get; set; }
    public int UpdatedCount { get; set; }
    public int SkippedCount { get; set; }
    [Indexed] public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    [Indexed] public string CreatedAt { get; set; } = "";
    [Indexed] public int Status { get; set; }
    public string RolledBackAt { get; set; } = "";
    public string RollbackMessage { get; set; } = "";
    public string MutationsJson { get; set; } = "[]";
}

[Table("data_import_keys")]
internal sealed class DataImportKeyRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public int Module { get; set; }
    [Indexed] public string StableKey { get; set; } = "";
    [Indexed] public string EntityId { get; set; } = "";
    [Indexed] public string CreatedBatchId { get; set; } = "";
}

[Table("onboarding_confirmations")]
internal sealed class OnboardingConfirmationRow
{
    [PrimaryKey] public string Id { get; set; } = "current";
    public string ActorId { get; set; } = "";
    public string ActorName { get; set; } = "";
    public string ConfirmedAt { get; set; } = "";
    public string ChecksJson { get; set; } = "[]";
}

[Table("onboarding_progress")]
internal sealed class OnboardingProgressRow
{
    [PrimaryKey] public string Id { get; set; } = "current";
    public string CurrentStepCode { get; set; } = "seller-vat";
    public string StartedAt { get; set; } = "";
    public string UpdatedAt { get; set; } = "";
    public string UpdatedBy { get; set; } = "";
    public bool FirstRunPending { get; set; }
}

internal sealed record ImportMutation(string Table, string EntityId, string? BeforeJson, string? AfterJson);
internal sealed record PreparedImport(CsvImportDocument Document, DataImportPreview Preview, IReadOnlyDictionary<int, PreparedRow> Rows);
internal sealed record PreparedRow(string StableKey, ImportRowAction Action, string EntityId, IReadOnlyDictionary<string, string> Values);

public sealed class SqliteDataOnboardingService(
    string databasePath,
    string dataDirectory,
    AuthSession auth,
    SqliteSettingsStore settings,
    IDataImportFaultInjector? faultInjector = null) : IDataOnboardingService
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private readonly SemaphoreSlim _initializing = new(1, 1);
    private bool _ready;

    public string Template(DataImportModule module) => DataImportCsv.Template(module);

    public async Task<DataImportPreview> PreviewAsync(DataImportModule module, ImportDuplicatePolicy duplicatePolicy, string csv, CancellationToken cancellationToken = default)
    {
        RequirePermission();
        await ReadyAsync();
        try { return (await PrepareAsync(module, duplicatePolicy, csv, cancellationToken)).Preview; }
        catch (InvalidOperationException exception)
        {
            return new(module, duplicatePolicy, DataImportCsv.Fingerprint(module, duplicatePolicy, csv), [], [exception.Message]);
        }
    }

    public async Task<DataImportBatch> CommitAsync(DataImportModule module, ImportDuplicatePolicy duplicatePolicy, string fileName, string csv,
        string expectedFingerprint, CancellationToken cancellationToken = default)
    {
        RequirePermission();
        await ReadyAsync();
        var prepared = await PrepareAsync(module, duplicatePolicy, csv, cancellationToken);
        if (!string.Equals(prepared.Preview.Fingerprint, expectedFingerprint, StringComparison.Ordinal))
            throw new InvalidOperationException("File hoặc chính sách đã thay đổi sau preview. Hãy xem trước lại.");
        if (!prepared.Preview.CanCommit) throw new InvalidOperationException("Preview còn lỗi; không có dữ liệu nào được ghi.");
        var actor = auth.User!;
        var batchId = Guid.NewGuid().ToString("N");
        var now = DateTimeOffset.Now;
        var mutations = new List<ImportMutation>();
        await _db.RunInTransactionAsync(connection =>
        {
            foreach (var row in prepared.Rows.Values.OrderBy(row => row.Values.TryGetValue("__row", out var number) ? int.Parse(number, CultureInfo.InvariantCulture) : 0))
            {
                if (row.Action == ImportRowAction.Skip)
                {
                    SaveKey(connection, module, row.StableKey, row.EntityId, batchId, false);
                    if (module == DataImportModule.Option)
                        SaveKey(connection, DataImportModule.Option, Value(row.Values, "group_key"), Value(row.Values, "__group_id"), batchId, true);
                    continue;
                }
                faultInjector?.BeforeApply(module, int.Parse(row.Values["__row"], CultureInfo.InvariantCulture));
                Apply(connection, module, row, batchId, now, mutations);
            }
            connection.Insert(new DataImportBatchRow
            {
                Id = batchId,
                Module = (int)module,
                DuplicatePolicy = (int)duplicatePolicy,
                FileName = SafeFileName(fileName),
                FileSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(csv))),
                CreatedCount = prepared.Preview.CreateCount,
                UpdatedCount = prepared.Preview.UpdateCount,
                SkippedCount = prepared.Preview.SkipCount,
                ActorId = actor.Id,
                ActorName = actor.DisplayName,
                CreatedAt = now.ToString("O"),
                Status = (int)ImportBatchStatus.Committed,
                MutationsJson = JsonSerializer.Serialize(mutations),
            });
        });
        return (await FindBatchAsync(batchId))!;
    }

    public async Task<IReadOnlyList<DataImportBatch>> BatchesAsync(CancellationToken cancellationToken = default)
    {
        RequirePermission();
        await ReadyAsync();
        return (await _db.Table<DataImportBatchRow>().OrderByDescending(row => row.CreatedAt).Take(100).ToListAsync()).Select(ToBatch).ToList();
    }

    public async Task<ImportRollbackResult> RollbackAsync(string batchId, CancellationToken cancellationToken = default)
    {
        RequirePermission();
        await ReadyAsync();
        var row = await _db.FindAsync<DataImportBatchRow>(batchId);
        if (row is null) return new(false, "Không tìm thấy batch import.");
        if ((ImportBatchStatus)row.Status == ImportBatchStatus.RolledBack) return new(true, "Batch đã được rollback trước đó.");
        var mutations = JsonSerializer.Deserialize<List<ImportMutation>>(row.MutationsJson) ?? [];
        var blocker = await FindRollbackBlockerAsync(row, mutations);
        if (blocker is not null)
        {
            row.Status = (int)ImportBatchStatus.RollbackBlocked;
            row.RollbackMessage = blocker;
            await _db.UpdateAsync(row);
            return new(false, blocker);
        }

        var now = DateTimeOffset.Now;
        await _db.RunInTransactionAsync(connection =>
        {
            foreach (var mutation in mutations.AsEnumerable().Reverse()) Restore(connection, mutation);
            connection.Execute("DELETE FROM data_import_keys WHERE CreatedBatchId = ?", batchId);
            row.Status = (int)ImportBatchStatus.RolledBack;
            row.RolledBackAt = now.ToString("O");
            row.RollbackMessage = "Đã rollback toàn bộ batch.";
            connection.Update(row);
        });
        return new(true, row.RollbackMessage);
    }

    public async Task<OnboardingChecklist> ChecklistAsync(CancellationToken cancellationToken = default)
    {
        RequirePermission();
        await ReadyAsync();
        var receipt = await settings.GetReceiptInvoiceSettingsAsync();
        var vatRate = await settings.GetVatRateAsync();
        var payment = await settings.GetPaymentSettingsAsync();
        var features = await settings.GetFeatureToggleSettingsAsync();
        var backup = await ReadBackupStatusAsync(cancellationToken);
        var checks = new List<OnboardingCheck>();

        var sellerReady = !string.IsNullOrWhiteSpace(receipt.Seller.DisplayName) && vatRate is >= 0m and <= 1m
            && (receipt.Invoice.Mode == EInvoiceMode.Disabled || !string.IsNullOrWhiteSpace(receipt.Seller.TaxCode) || !string.IsNullOrWhiteSpace(receipt.Invoice.SellerTaxCode));
        checks.Add(new("seller-vat", "Thông tin người bán & VAT", sellerReady ? OnboardingCheckState.Ready : OnboardingCheckState.NeedsAttention,
            sellerReady ? $"{receipt.Seller.DisplayName}; VAT {vatRate:P0}." : "Thiếu tên người bán, VAT không hợp lệ hoặc thiếu mã số thuế khi bật hóa đơn điện tử.", "/settings"));

        var paymentReady = payment.CashEnabled || payment.QrEnabled || payment.CardEnabled;
        checks.Add(new("payment", "Phương thức thanh toán", paymentReady ? OnboardingCheckState.Ready : OnboardingCheckState.NeedsAttention,
            paymentReady ? "Có ít nhất một phương thức thanh toán đang bật." : "Cần bật ít nhất một phương thức thanh toán.", "/settings"));

        var printerReady = receipt.Printer.AdapterType != PrinterAdapterType.FilePreview && !string.IsNullOrWhiteSpace(receipt.Printer.DeviceName);
        checks.Add(new("printer", "Máy in hóa đơn", printerReady ? OnboardingCheckState.Ready : OnboardingCheckState.NeedsAttention,
            printerReady ? $"Đã chọn {receipt.Printer.DeviceName}." : "Đang dùng file preview; hãy cấu hình và test máy in thật.", "/hardware-support"));

        var backupReady = backup.LastSuccessfulAt is not null && !string.IsNullOrWhiteSpace(backup.Schedule.DestinationDirectory);
        checks.Add(new("backup", "Điểm đến backup", backupReady ? OnboardingCheckState.Ready : OnboardingCheckState.NeedsAttention,
            backupReady ? $"Backup gần nhất: {backup.LastSuccessfulAt:dd/MM/yyyy HH:mm}." : "Chưa có backup thành công tới thư mục đã cấu hình.", "/data-protection"));

        var users = await _db.Table<UserRow>().Where(user => user.IsActive).ToListAsync();
        var claims = await _db.Table<RoleClaimRow>().ToListAsync();
        var adminReady = users.Select(user => user.RoleId).Distinct(StringComparer.Ordinal)
            .Any(roleId => claims.Where(claim => claim.RoleId == roleId).Select(claim => claim.ClaimKey)
                .ToHashSet(StringComparer.Ordinal).IsSupersetOf(PermissionClaimCatalog.All.Select(permission => permission.Key)));
        checks.Add(new("users", "Tài khoản & phân quyền", adminReady ? OnboardingCheckState.Ready : OnboardingCheckState.NeedsAttention,
            adminReady ? $"Có {users.Count} tài khoản hoạt động và quản trị viên." : "Cần ít nhất một quản trị viên hoạt động.", "/users"));

        var categoryCount = await _db.Table<CategoryRow>().Where(item => !item.IsArchived && item.IsActive).CountAsync();
        var productCount = await _db.Table<ProductRow>().Where(item => !item.IsArchived && item.IsAvailable).CountAsync();
        var sampleReady = categoryCount > 0 && productCount > 0;
        checks.Add(new("catalog", "Dữ liệu menu mẫu", sampleReady ? OnboardingCheckState.Ready : OnboardingCheckState.NeedsAttention,
            sampleReady ? $"{categoryCount} danh mục, {productCount} món đang bán." : "Cần ít nhất một danh mục và một món đang bán.", "/data-onboarding"));

        if (features.InventoryEnabled)
        {
            var ingredientCount = await _db.Table<IngredientRow>().Where(item => item.Status == (int)IngredientStatus.Active).CountAsync();
            var stockCount = await _db.Table<InventoryMovementRow>().CountAsync();
            var inventoryReady = ingredientCount > 0 && stockCount > 0;
            checks.Add(new("inventory", "Kho & tồn đầu kỳ", inventoryReady ? OnboardingCheckState.Ready : OnboardingCheckState.NeedsAttention,
                inventoryReady ? $"{ingredientCount} nguyên liệu; đã có movement tồn kho." : "Module kho đang bật nhưng thiếu nguyên liệu hoặc tồn đầu kỳ.", "/data-onboarding"));
        }
        else checks.Add(new("inventory", "Kho & tồn đầu kỳ", OnboardingCheckState.Optional, "Module kho chưa bật; bước này không bắt buộc.", "/settings", false));

        var confirmation = await _db.FindAsync<OnboardingConfirmationRow>("current");
        var confirmedChecks = string.IsNullOrWhiteSpace(confirmation?.ChecksJson)
            ? [] : JsonSerializer.Deserialize<List<OnboardingCheck>>(confirmation.ChecksJson) ?? [];
        var confirmationIsCurrent = checks.All(check => !check.Required || check.State == OnboardingCheckState.Ready)
            && confirmedChecks.SequenceEqual(checks);
        return new(checks,
            confirmationIsCurrent ? ParseNullable(confirmation?.ConfirmedAt) : null,
            confirmationIsCurrent ? confirmation?.ActorName : null);
    }

    public async Task<OnboardingChecklist> ConfirmGoLiveAsync(CancellationToken cancellationToken = default)
    {
        RequirePermission();
        var checklist = await ChecklistAsync(cancellationToken);
        if (!checklist.CanGoLive) throw new InvalidOperationException("Checklist còn mục bắt buộc chưa đạt. Hoàn tất các mục trước khi go-live.");
        var actor = auth.User!;
        var now = DateTimeOffset.Now;
        await _db.InsertOrReplaceAsync(new OnboardingConfirmationRow
        {
            Id = "current", ActorId = actor.Id, ActorName = actor.DisplayName,
            ConfirmedAt = now.ToString("O"), ChecksJson = JsonSerializer.Serialize(checklist.Checks),
        });
        await SetCurrentStepAsync("summary", cancellationToken);
        return checklist with { ConfirmedAt = now, ConfirmedBy = actor.DisplayName };
    }

    public async Task BeginFirstRunAsync(CancellationToken cancellationToken = default)
    {
        await ReadyAsync();
        if (await _db.Table<UserRow>().CountAsync() != 1 || await _db.FindAsync<OnboardingProgressRow>("current") is not null) return;
        await _db.InsertAsync(new OnboardingProgressRow
        {
            Id = "current",
            CurrentStepCode = OnboardingWizardSteps.All[0],
            FirstRunPending = true,
        });
    }

    public async Task<bool> FirstRunPendingAsync(CancellationToken cancellationToken = default)
    {
        RequirePermission();
        await ReadyAsync();
        return (await _db.FindAsync<OnboardingProgressRow>("current"))?.FirstRunPending == true;
    }

    public async Task<OnboardingProgress> ProgressAsync(CancellationToken cancellationToken = default)
    {
        RequirePermission();
        await ReadyAsync();
        var row = await _db.FindAsync<OnboardingProgressRow>("current");
        return row is null
            ? new(OnboardingWizardSteps.All[0])
            : new(row.CurrentStepCode, ParseNullable(row.StartedAt), ParseNullable(row.UpdatedAt),
                string.IsNullOrWhiteSpace(row.UpdatedBy) ? null : row.UpdatedBy);
    }

    public async Task<OnboardingProgress> SetCurrentStepAsync(string stepCode, CancellationToken cancellationToken = default)
    {
        RequirePermission();
        if (!OnboardingWizardSteps.Contains(stepCode)) throw new ArgumentOutOfRangeException(nameof(stepCode), "Bước onboarding không hợp lệ.");
        await ReadyAsync();
        var actor = auth.User!;
        var now = DateTimeOffset.Now;
        var existing = await _db.FindAsync<OnboardingProgressRow>("current");
        var row = new OnboardingProgressRow
        {
            Id = "current",
            CurrentStepCode = stepCode,
            StartedAt = string.IsNullOrWhiteSpace(existing?.StartedAt) ? now.ToString("O") : existing.StartedAt,
            UpdatedAt = now.ToString("O"),
            UpdatedBy = actor.DisplayName,
            FirstRunPending = false,
        };
        await _db.InsertOrReplaceAsync(row);
        return new(row.CurrentStepCode, ParseNullable(row.StartedAt), now, row.UpdatedBy);
    }

    private async Task<PreparedImport> PrepareAsync(DataImportModule module, ImportDuplicatePolicy policy, string csv, CancellationToken cancellationToken)
    {
        var document = DataImportCsv.Parse(csv, module);
        await EnsureModuleEnabledAsync(module);
        ValidateHeaders(document);
        var previews = new List<ImportRowPreview>();
        var prepared = new Dictionary<int, PreparedRow>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenIdentity = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var optionGroups = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var csvRow in document.Rows)
        {
            var values = new Dictionary<string, string>(csvRow.Values, StringComparer.OrdinalIgnoreCase) { ["__row"] = csvRow.Number.ToString(CultureInfo.InvariantCulture) };
            var stableKey = module == DataImportModule.Option
                ? $"{Value(values, "group_key")}/{Value(values, "value_key")}" : Value(values, "key");
            var errors = await ValidateRowAsync(module, values);
            var keysValid = module == DataImportModule.Option
                ? ValidKey(Value(values, "group_key")) && ValidKey(Value(values, "value_key"))
                : ValidKey(stableKey);
            if (!keysValid) errors.Add("Stable key chỉ gồm chữ, số, dấu chấm, gạch ngang hoặc gạch dưới (tối đa 64 ký tự mỗi phần).");
            if (module == DataImportModule.Option && errors.Count == 0)
                values["__group_id"] = await ResolveOptionGroupAsync(values) ?? EntityId(DataImportModule.Option, $"group:{Value(values, "group_key")}");
            if (!seen.Add(stableKey)) errors.Add("Stable key bị trùng trong file.");
            if (!seenIdentity.Add(NaturalIdentity(module, values))) errors.Add("Dữ liệu định danh bị trùng trong file.");
            if (module == DataImportModule.Option)
            {
                var groupSignature = $"{Clean(Value(values, "group_name"))}|{Value(values, "mode")}|{Value(values, "min_selections")}|{Value(values, "max_selections")}";
                if (optionGroups.TryGetValue(Value(values, "group_key"), out var existingSignature) && !string.Equals(existingSignature, groupSignature, StringComparison.OrdinalIgnoreCase))
                    errors.Add("Các dòng cùng group_key phải có cùng tên, mode, min và max.");
                else optionGroups[Value(values, "group_key")] = groupSignature;
            }
            string? existing = null;
            if (errors.Count == 0)
            {
                var mapped = await ResolveMappedAsync(module, stableKey);
                var natural = await ResolveNaturalAsync(module, values);
                if (mapped is not null && natural is not null && !string.Equals(mapped, natural, StringComparison.Ordinal))
                    errors.Add("Stable key đang trỏ tới bản ghi khác với dữ liệu định danh trong dòng.");
                existing = mapped ?? natural;
            }
            var action = errors.Count > 0 ? ImportRowAction.Invalid : existing is null ? ImportRowAction.Create : policy switch
            {
                ImportDuplicatePolicy.Reject => ImportRowAction.Invalid,
                ImportDuplicatePolicy.Skip => ImportRowAction.Skip,
                _ => ImportRowAction.Update,
            };
            if (existing is not null && policy == ImportDuplicatePolicy.Reject) errors.Add("Stable key hoặc dữ liệu định danh đã tồn tại.");
            var message = errors.Count > 0 ? string.Join(" ", errors) : action switch
            {
                ImportRowAction.Create => "Sẽ tạo mới.",
                ImportRowAction.Update => "Sẽ cập nhật bản ghi cùng stable key.",
                ImportRowAction.Skip => "Sẽ bỏ qua bản ghi đã tồn tại.",
                _ => "Không hợp lệ.",
            };
            var entityId = existing ?? EntityId(module, stableKey);
            previews.Add(new(csvRow.Number, stableKey, action, message));
            prepared[csvRow.Number] = new(stableKey, action, entityId, values);
        }
        var state = string.Join('|', prepared.OrderBy(item => item.Key)
            .Select(item => $"{item.Key}:{item.Value.StableKey}:{item.Value.Action}:{item.Value.EntityId}"));
        var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{DataImportCsv.Fingerprint(module, policy, csv)}|{state}")));
        return new(document, new(module, policy, fingerprint, previews, []), prepared);
    }

    private async Task<List<string>> ValidateRowAsync(DataImportModule module, IReadOnlyDictionary<string, string> values)
    {
        var errors = new List<string>();
        void Required(string key, string label) { if (string.IsNullOrWhiteSpace(Value(values, key))) errors.Add($"Thiếu {label}."); }
        Required(module == DataImportModule.Option ? "group_key" : "key", "stable key");
        switch (module)
        {
            case DataImportModule.Category:
                Required("name", "tên danh mục"); Bool(values, "active", errors); break;
            case DataImportModule.Product:
                Required("name", "tên món"); Required("category_key", "category_key"); Money(values, "price", errors, false); Bool(values, "available", errors);
                if (!await ReferenceExistsAsync(DataImportModule.Category, Value(values, "category_key"))) errors.Add("category_key không tồn tại; hãy import danh mục trước."); break;
            case DataImportModule.Option:
                Required("group_name", "tên nhóm option"); Required("value_key", "value_key"); Required("value_name", "tên giá trị option");
                var modeValid = Enum.TryParse<OptionSelectionMode>(Value(values, "mode"), true, out var mode);
                if (!modeValid) errors.Add("mode phải là Single hoặc Multiple.");
                Integer(values, "min_selections", errors, 0); Integer(values, "max_selections", errors, 1); Money(values, "price_adjustment", errors, true); Bool(values, "available", errors);
                if (int.TryParse(Value(values, "min_selections"), out var minimum) && int.TryParse(Value(values, "max_selections"), out var maximum))
                {
                    if (minimum > maximum) errors.Add("min_selections không được lớn hơn max_selections.");
                    if (modeValid && mode == OptionSelectionMode.Single && (minimum != 1 || maximum != 1)) errors.Add("Option Single phải có min_selections và max_selections bằng 1.");
                }
                break;
            case DataImportModule.Customer:
                Required("phone", "số điện thoại"); Required("name", "tên khách hàng"); Bool(values, "active", errors);
                if (CustomerPrivacy.NormalizePhone(Value(values, "phone")).Length < 9) errors.Add("Số điện thoại không hợp lệ.");
                if (!string.IsNullOrWhiteSpace(Value(values, "birthday")) && !DateOnly.TryParseExact(Value(values, "birthday"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) errors.Add("birthday phải theo yyyy-MM-dd."); break;
            case DataImportModule.Ingredient:
                Required("name", "tên nguyên liệu"); Required("unit", "đơn vị"); Money(values, "minimum_stock", errors, false); Bool(values, "active", errors); break;
            case DataImportModule.OpeningStock:
                Required("ingredient_key", "ingredient_key"); Money(values, "quantity", errors, false, positive: true); Money(values, "unit_cost", errors, false);
                if (!await ReferenceExistsAsync(DataImportModule.Ingredient, Value(values, "ingredient_key"))) errors.Add("ingredient_key không tồn tại; hãy import nguyên liệu trước.");
                var openingKey = await _db.FindAsync<DataImportKeyRow>(KeyId(DataImportModule.OpeningStock, Value(values, "key")));
                if (openingKey is not null && await OpeningStockHasDependentMovementAsync(openingKey.EntityId))
                    errors.Add("Tồn đầu kỳ đã có movement phụ thuộc; không thể cập nhật bằng import.");
                break;
            case DataImportModule.Supplier:
                Required("name", "tên nhà cung cấp"); Bool(values, "active", errors);
                if (!string.IsNullOrWhiteSpace(Value(values, "email")) && !Value(values, "email").Contains('@')) errors.Add("Email không hợp lệ."); break;
        }
        return errors;
    }

    private async Task<string?> ResolveMappedAsync(DataImportModule module, string stableKey) =>
        (await _db.FindAsync<DataImportKeyRow>(KeyId(module, stableKey)))?.EntityId;

    private async Task<string?> ResolveNaturalAsync(DataImportModule module, IReadOnlyDictionary<string, string> values) => module switch
    {
        DataImportModule.Category => (await _db.Table<CategoryRow>().ToListAsync()).FirstOrDefault(row => row.NormalizedName == Category.NormalizeName(Value(values, "name")))?.Id,
        DataImportModule.Product => (await _db.Table<ProductRow>().ToListAsync()).FirstOrDefault(row => Category.NormalizeName(row.Name) == Category.NormalizeName(Value(values, "name")))?.Id,
        DataImportModule.Option => await ResolveOptionValueAsync(values),
        DataImportModule.Customer => (await _db.Table<CustomerRow>().ToListAsync()).FirstOrDefault(row => row.NormalizedPhone == CustomerPrivacy.NormalizePhone(Value(values, "phone")))?.Id,
        DataImportModule.Ingredient => (await _db.Table<IngredientRow>().ToListAsync()).FirstOrDefault(row => Category.NormalizeName(row.Name) == Category.NormalizeName(Value(values, "name")))?.Id,
        DataImportModule.Supplier => (await _db.Table<SupplierRow>().ToListAsync()).FirstOrDefault(row => Category.NormalizeName(row.Name) == Category.NormalizeName(Value(values, "name")))?.Id,
        _ => null,
    };

    private async Task<string?> ResolveOptionValueAsync(IReadOnlyDictionary<string, string> values)
    {
        var groupId = await ResolveOptionGroupAsync(values);
        if (groupId is null) return null;
        return (await _db.Table<OptionValueRow>().Where(row => row.GroupId == groupId).ToListAsync())
            .FirstOrDefault(row => row.NormalizedLabel == Category.NormalizeName(Value(values, "value_name")))?.Id;
    }

    private async Task<string?> ResolveOptionGroupAsync(IReadOnlyDictionary<string, string> values)
    {
        var mapped = await ResolveReferenceIdAsync(DataImportModule.Option, Value(values, "group_key"), groupOnly: true);
        if (mapped is not null) return mapped;
        return (await _db.Table<OptionGroupRow>().ToListAsync())
            .FirstOrDefault(row => row.NormalizedLabel == Category.NormalizeName(Value(values, "group_name")))?.Id;
    }

    private void Apply(SQLiteConnection connection, DataImportModule module, PreparedRow prepared, string batchId, DateTimeOffset now, List<ImportMutation> mutations)
    {
        var values = prepared.Values;
        switch (module)
        {
            case DataImportModule.Category:
                Save(connection, "categories", new CategoryRow { Id = prepared.EntityId, Name = Clean(Value(values, "name")), NormalizedName = Category.NormalizeName(Value(values, "name")), IsActive = Boolean(values, "active"), IsArchived = false }, mutations); break;
            case DataImportModule.Product:
            {
                var categoryId = ResolveReferenceId(connection, DataImportModule.Category, Value(values, "category_key"))!;
                var category = connection.Find<CategoryRow>(categoryId)!;
                var previous = connection.Find<ProductRow>(prepared.EntityId);
                Save(connection, "products", new ProductRow { Id = prepared.EntityId, Name = Clean(Value(values, "name")), Price = Decimal(values, "price"), Category = category.Name, CategoryId = category.Id, Image = previous?.Image, IsAvailable = Boolean(values, "available"), IsArchived = false }, mutations); break;
            }
            case DataImportModule.Option:
            {
                var groupKey = Value(values, "group_key");
                var groupId = Value(values, "__group_id");
                var existingGroup = connection.Find<OptionGroupRow>(groupId);
                var group = new OptionGroupRow { Id = groupId, Label = Clean(Value(values, "group_name")), NormalizedLabel = Category.NormalizeName(Value(values, "group_name")), Mode = Enum.Parse<OptionSelectionMode>(Value(values, "mode"), true).ToString(), MinSelections = Int(values, "min_selections"), MaxSelections = Int(values, "max_selections"), SortOrder = existingGroup?.SortOrder ?? connection.Table<OptionGroupRow>().Count(), IsAvailable = true, IsArchived = false };
                if (!mutations.Any(item => item.Table == "option_groups" && item.EntityId == groupId)) Save(connection, "option_groups", group, mutations);
                SaveKey(connection, DataImportModule.Option, groupKey, groupId, batchId, true);
                var previous = connection.Find<OptionValueRow>(prepared.EntityId);
                Save(connection, "option_values", new OptionValueRow { Id = prepared.EntityId, GroupId = groupId, Label = Clean(Value(values, "value_name")), NormalizedLabel = Category.NormalizeName(Value(values, "value_name")), PriceAdjustment = Decimal(values, "price_adjustment"), SortOrder = previous?.SortOrder ?? connection.Table<OptionValueRow>().Count(row => row.GroupId == groupId), IsAvailable = Boolean(values, "available"), IsArchived = false }, mutations); break;
            }
            case DataImportModule.Customer:
            {
                var previous = connection.Find<CustomerRow>(prepared.EntityId);
                Save(connection, "customers", new CustomerRow { Id = prepared.EntityId, NormalizedPhone = CustomerPrivacy.NormalizePhone(Value(values, "phone")), DisplayName = Clean(Value(values, "name")), TierName = Clean(Value(values, "tier")), Email = Value(values, "email").Trim(), Birthday = Value(values, "birthday"), Note = Value(values, "note").Trim(), Status = Boolean(values, "active") ? (int)CustomerStatus.Active : (int)CustomerStatus.Inactive, CreatedAt = previous?.CreatedAt ?? now.ToString("O"), UpdatedAt = now.ToString("O") }, mutations); break;
            }
            case DataImportModule.Ingredient:
            {
                var previous = connection.Find<IngredientRow>(prepared.EntityId);
                Save(connection, "ingredients", new IngredientRow { Id = prepared.EntityId, Name = Clean(Value(values, "name")), Unit = Clean(Value(values, "unit")), Group = Clean(Value(values, "group")), MinimumStock = Decimal(values, "minimum_stock"), Status = Boolean(values, "active") ? (int)IngredientStatus.Active : (int)IngredientStatus.Inactive, CreatedAt = previous?.CreatedAt ?? now.ToString("O"), UpdatedAt = now.ToString("O") }, mutations); break;
            }
            case DataImportModule.OpeningStock:
            {
                var ingredientId = ResolveReferenceId(connection, DataImportModule.Ingredient, Value(values, "ingredient_key"))!;
                var previous = connection.Find<InventoryMovementRow>(prepared.EntityId);
                Save(connection, "inventory_movements", new InventoryMovementRow { Id = prepared.EntityId, IngredientId = ingredientId, Type = (int)InventoryMovementType.Receive, QuantityDelta = Decimal(values, "quantity"), UnitCost = Decimal(values, "unit_cost"), Reason = $"Tồn đầu kỳ · batch {batchId[..8]}", ReferenceId = batchId, ActorId = auth.User!.Id, WorkSessionId = auth.WorkSession?.Id, IdempotencyKey = previous?.IdempotencyKey ?? $"opening-stock:{prepared.EntityId}", CreatedAt = previous?.CreatedAt ?? now.ToString("O") }, mutations); break;
            }
            case DataImportModule.Supplier:
            {
                var previous = connection.Find<SupplierRow>(prepared.EntityId);
                Save(connection, "suppliers", new SupplierRow { Id = prepared.EntityId, Name = Clean(Value(values, "name")), Phone = Value(values, "phone").Trim(), Email = Value(values, "email").Trim(), Address = Value(values, "address").Trim(), Note = Value(values, "note").Trim(), IsActive = Boolean(values, "active"), CreatedAt = previous?.CreatedAt ?? now.ToString("O"), UpdatedAt = now.ToString("O") }, mutations); break;
            }
        }
        SaveKey(connection, module, prepared.StableKey, prepared.EntityId, batchId, false);
    }

    private static void Save<T>(SQLiteConnection connection, string table, T entity, List<ImportMutation> mutations) where T : new()
    {
        var id = (string)(typeof(T).GetProperty("Id")?.GetValue(entity) ?? throw new InvalidOperationException("Import entity thiếu Id."));
        var before = connection.Find<T>(id);
        mutations.Add(new(table, id, before is null ? null : JsonSerializer.Serialize(before), JsonSerializer.Serialize(entity)));
        connection.InsertOrReplace(entity);
    }

    private static void Restore(SQLiteConnection connection, ImportMutation mutation)
    {
        if (mutation.BeforeJson is null) { connection.Execute($"DELETE FROM {mutation.Table} WHERE Id = ?", mutation.EntityId); return; }
        object entity = mutation.Table switch
        {
            "categories" => JsonSerializer.Deserialize<CategoryRow>(mutation.BeforeJson)!,
            "products" => JsonSerializer.Deserialize<ProductRow>(mutation.BeforeJson)!,
            "option_groups" => JsonSerializer.Deserialize<OptionGroupRow>(mutation.BeforeJson)!,
            "option_values" => JsonSerializer.Deserialize<OptionValueRow>(mutation.BeforeJson)!,
            "customers" => JsonSerializer.Deserialize<CustomerRow>(mutation.BeforeJson)!,
            "ingredients" => JsonSerializer.Deserialize<IngredientRow>(mutation.BeforeJson)!,
            "inventory_movements" => JsonSerializer.Deserialize<InventoryMovementRow>(mutation.BeforeJson)!,
            "suppliers" => JsonSerializer.Deserialize<SupplierRow>(mutation.BeforeJson)!,
            _ => throw new InvalidOperationException("Loại dữ liệu rollback không được hỗ trợ."),
        };
        connection.InsertOrReplace(entity);
    }

    private async Task<bool> OpeningStockHasDependentMovementAsync(string movementId)
    {
        var opening = await _db.FindAsync<InventoryMovementRow>(movementId);
        if (opening is null) return false;
        var movements = await _db.Table<InventoryMovementRow>().Where(row => row.IngredientId == opening.IngredientId).ToListAsync();
        return movements.Any(row => row.Id != opening.Id && string.CompareOrdinal(row.CreatedAt, opening.CreatedAt) > 0);
    }

    private async Task<string?> FindRollbackBlockerAsync(DataImportBatchRow batch, IReadOnlyList<ImportMutation> mutations)
    {
        var later = (await _db.Table<DataImportBatchRow>().Where(row => row.Status == (int)ImportBatchStatus.Committed).ToListAsync())
            .Where(row => string.CompareOrdinal(row.CreatedAt, batch.CreatedAt) > 0)
            .SelectMany(row => JsonSerializer.Deserialize<List<ImportMutation>>(row.MutationsJson) ?? []);
        if (later.Any(item => mutations.Any(original => original.Table == item.Table && original.EntityId == item.EntityId)))
            return "Không thể rollback: bản ghi đã được một batch import mới hơn cập nhật.";
        foreach (var mutation in mutations)
        {
            if (mutation.Table == "categories" && await _db.Table<ProductRow>().Where(row => row.CategoryId == mutation.EntityId).CountAsync() > 0)
                return "Không thể rollback: danh mục đã được món sử dụng.";
            if (mutation.Table == "products" && await JsonReferenceExistsAsync<OrderRow>("ItemsJson", mutation.EntityId))
                return "Không thể rollback: món đã phát sinh đơn hàng.";
            if (mutation.Table == "customers" && await _db.Table<OrderRow>().Where(row => row.CustomerId == mutation.EntityId).CountAsync() > 0)
                return "Không thể rollback: khách hàng đã phát sinh đơn hàng.";
            if (mutation.Table == "option_groups" && await _db.Table<ProductOptionAssignmentRow>().Where(row => row.OptionGroupId == mutation.EntityId).CountAsync() > 0)
                return "Không thể rollback: option đã được gán cho món.";
            if (mutation.Table == "ingredients")
            {
                if (await _db.Table<RecipeItemRow>().Where(row => row.IngredientId == mutation.EntityId).CountAsync() > 0
                    || await _db.Table<InventoryMovementRow>().Where(row => row.IngredientId == mutation.EntityId).CountAsync() > 0)
                    return "Không thể rollback: nguyên liệu đã có công thức hoặc movement kho.";
            }
            if (mutation.Table == "inventory_movements")
            {
                var movement = JsonSerializer.Deserialize<InventoryMovementRow>(mutation.AfterJson ?? "{}")!;
                var ingredientMovements = await _db.Table<InventoryMovementRow>().Where(row => row.IngredientId == movement.IngredientId).ToListAsync();
                if (ingredientMovements.Any(row => string.CompareOrdinal(row.CreatedAt, movement.CreatedAt) > 0))
                    return "Không thể rollback tồn đầu kỳ: nguyên liệu đã có movement phụ thuộc.";
            }
            if (mutation.Table == "suppliers" && await _db.Table<InventoryMovementRow>().Where(row => row.SupplierId == mutation.EntityId).CountAsync() > 0)
                return "Không thể rollback: nhà cung cấp đã được phiếu kho sử dụng.";
        }
        return null;
    }

    private async Task<bool> JsonReferenceExistsAsync<T>(string column, string value) where T : new()
    {
        var table = typeof(T).GetCustomAttributes(typeof(TableAttribute), true).Cast<TableAttribute>().Single().Name;
        var escaped = value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_").Replace("\"", "\\\"");
        return await _db.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM {table} WHERE {column} LIKE ? ESCAPE '\\'", $"%\"{escaped}\"%") > 0;
    }

    private async Task EnsureModuleEnabledAsync(DataImportModule module)
    {
        if (module is not (DataImportModule.Ingredient or DataImportModule.OpeningStock or DataImportModule.Supplier)) return;
        var features = await settings.GetFeatureToggleSettingsAsync();
        if (!features.InventoryEnabled) throw new InvalidOperationException("Module kho chưa được bật trong Cài đặt.");
        if (module == DataImportModule.Supplier && !features.PurchasingEnabled) throw new InvalidOperationException("Module mua hàng/nhà cung cấp chưa được bật.");
    }

    private static void ValidateHeaders(CsvImportDocument document)
    {
        var required = document.Module switch
        {
            DataImportModule.Category => new[] { "key", "name", "active" },
            DataImportModule.Product => new[] { "key", "name", "price", "category_key", "available" },
            DataImportModule.Option => new[] { "group_key", "group_name", "mode", "min_selections", "max_selections", "value_key", "value_name", "price_adjustment", "available" },
            DataImportModule.Customer => new[] { "key", "phone", "name", "tier", "email", "birthday", "note", "active" },
            DataImportModule.Ingredient => new[] { "key", "name", "unit", "group", "minimum_stock", "active" },
            DataImportModule.OpeningStock => new[] { "key", "ingredient_key", "quantity", "unit_cost" },
            DataImportModule.Supplier => new[] { "key", "name", "phone", "email", "address", "note", "active" },
            _ => [],
        };
        var missing = required.Except(document.Headers, StringComparer.OrdinalIgnoreCase).ToList();
        if (missing.Count > 0) throw new InvalidOperationException($"Template thiếu cột: {string.Join(", ", missing)}.");
    }

    private async Task<bool> ReferenceExistsAsync(DataImportModule module, string stableKey) => await ResolveReferenceIdAsync(module, stableKey) is not null;
    private async Task<string?> ResolveReferenceIdAsync(DataImportModule module, string stableKey, bool groupOnly = false)
    {
        var key = groupOnly ? KeyId(DataImportModule.Option, $"group:{stableKey}") : KeyId(module, stableKey);
        return (await _db.FindAsync<DataImportKeyRow>(key))?.EntityId;
    }
    private static string? ResolveReferenceId(SQLiteConnection connection, DataImportModule module, string stableKey, bool groupOnly = false) =>
        connection.Find<DataImportKeyRow>(groupOnly ? KeyId(DataImportModule.Option, $"group:{stableKey}") : KeyId(module, stableKey))?.EntityId;

    private static void SaveKey(SQLiteConnection connection, DataImportModule module, string stableKey, string entityId, string batchId, bool group)
    {
        var effective = group ? $"group:{stableKey}" : stableKey;
        var id = KeyId(module, effective);
        if (connection.Find<DataImportKeyRow>(id) is null)
            connection.Insert(new DataImportKeyRow { Id = id, Module = (int)module, StableKey = effective, EntityId = entityId, CreatedBatchId = batchId });
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _initializing.WaitAsync();
        try
        {
            if (_ready) return;
            await _db.CreateTableAsync<DataImportBatchRow>();
            await _db.CreateTableAsync<DataImportKeyRow>();
            await _db.CreateTableAsync<OnboardingConfirmationRow>();
            await _db.CreateTableAsync<OnboardingProgressRow>();
            await _db.CreateTableAsync<CategoryRow>(); await _db.CreateTableAsync<ProductRow>();
            await _db.CreateTableAsync<OptionGroupRow>(); await _db.CreateTableAsync<OptionValueRow>();
            await _db.CreateTableAsync<CustomerRow>(); await _db.CreateTableAsync<IngredientRow>();
            await _db.CreateTableAsync<InventoryMovementRow>(); await _db.CreateTableAsync<SupplierRow>();
            await _db.CreateTableAsync<RecipeItemRow>(); await _db.CreateTableAsync<ProductOptionAssignmentRow>();
            await _db.CreateTableAsync<OrderRow>(); await _db.CreateTableAsync<UserRow>(); await _db.CreateTableAsync<RoleClaimRow>();
            _ready = true;
        }
        finally { _initializing.Release(); }
    }

    private async Task<DataImportBatch?> FindBatchAsync(string id)
    {
        var row = await _db.FindAsync<DataImportBatchRow>(id);
        return row is null ? null : ToBatch(row);
    }
    private static DataImportBatch ToBatch(DataImportBatchRow row) => new(row.Id, (DataImportModule)row.Module,
        (ImportDuplicatePolicy)row.DuplicatePolicy, row.FileName, row.FileSha256, row.CreatedCount, row.UpdatedCount, row.SkippedCount,
        row.ActorId, row.ActorName, DateTimeOffset.Parse(row.CreatedAt, CultureInfo.InvariantCulture), (ImportBatchStatus)row.Status,
        ParseNullable(row.RolledBackAt), string.IsNullOrWhiteSpace(row.RollbackMessage) ? null : row.RollbackMessage);

    private async Task<BackupStatus> ReadBackupStatusAsync(CancellationToken cancellationToken)
    {
        var path = Path.Combine(dataDirectory, "backup-status.json");
        if (!File.Exists(path)) return new(new(DestinationDirectory: Path.Combine(dataDirectory, "backups")));
        try { return JsonSerializer.Deserialize<BackupStatus>(await File.ReadAllTextAsync(path, cancellationToken)) ?? new(new()); }
        catch { return new(new(), LastError: "Không đọc được trạng thái backup."); }
    }

    private void RequirePermission()
    {
        if (auth.User is null || !auth.HasPermission(PosPermission.DataImportManage))
            throw new UnauthorizedAccessException("Tài khoản không có quyền nhập dữ liệu và onboarding.");
    }
    private static string NaturalIdentity(DataImportModule module, IReadOnlyDictionary<string, string> values) => module switch
    {
        DataImportModule.Category or DataImportModule.Product or DataImportModule.Ingredient or DataImportModule.Supplier => Category.NormalizeName(Value(values, "name")),
        DataImportModule.Option => $"{Category.NormalizeName(Value(values, "group_name"))}/{Category.NormalizeName(Value(values, "value_name"))}",
        DataImportModule.Customer => CustomerPrivacy.NormalizePhone(Value(values, "phone")),
        DataImportModule.OpeningStock => Value(values, "ingredient_key").Trim().ToLowerInvariant(),
        _ => "",
    };
    private static string SafeFileName(string value) => Path.GetFileName(string.IsNullOrWhiteSpace(value) ? "import.csv" : value.Trim());
    private static string Clean(string value) => string.Join(' ', value.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    private static string Value(IReadOnlyDictionary<string, string> values, string key) => values.TryGetValue(key, out var value) ? value : "";
    private static decimal Decimal(IReadOnlyDictionary<string, string> values, string key) => decimal.Parse(Value(values, key), NumberStyles.Number, CultureInfo.InvariantCulture);
    private static int Int(IReadOnlyDictionary<string, string> values, string key) => int.Parse(Value(values, key), NumberStyles.Integer, CultureInfo.InvariantCulture);
    private static bool Boolean(IReadOnlyDictionary<string, string> values, string key) => bool.Parse(Value(values, key));
    private static void Money(IReadOnlyDictionary<string, string> values, string key, List<string> errors, bool allowNegative, bool positive = false)
    {
        if (!decimal.TryParse(Value(values, key), NumberStyles.Number, CultureInfo.InvariantCulture, out var number) || decimal.Truncate(number) != number || (!allowNegative && number < 0) || (positive && number <= 0))
            errors.Add($"{key} phải là số VND nguyên {(positive ? "lớn hơn 0" : allowNegative ? "" : "không âm")}.");
    }
    private static void Integer(IReadOnlyDictionary<string, string> values, string key, List<string> errors, int minimum)
    {
        if (!int.TryParse(Value(values, key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) || number < minimum) errors.Add($"{key} phải là số nguyên từ {minimum}.");
    }
    private static void Bool(IReadOnlyDictionary<string, string> values, string key, List<string> errors)
    {
        if (!bool.TryParse(Value(values, key), out _)) errors.Add($"{key} phải là true hoặc false.");
    }
    private static bool ValidKey(string value) => value.Length is > 0 and <= 64
        && value.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_');
    private static string KeyId(DataImportModule module, string stableKey) => $"{module}:{stableKey.Trim().ToLowerInvariant()}";
    private static string EntityId(DataImportModule module, string stableKey)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(KeyId(module, stableKey)))).ToLowerInvariant();
        return $"imp-{module.ToString().ToLowerInvariant()}-{hash[..24]}";
    }
    private static DateTimeOffset? ParseNullable(string? value) => DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) ? parsed : null;
}
