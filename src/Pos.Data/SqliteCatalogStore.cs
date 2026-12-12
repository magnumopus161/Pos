using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

[Table("settings")]
internal sealed class SettingRow
{
    [PrimaryKey] public string Key { get; set; } = "";
    public decimal DecimalValue { get; set; }
    public string TextValue { get; set; } = "";
    public string StringValue { get; set; } = "";
}

[Table("products")]
internal sealed class ProductRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    [Indexed] public string Category { get; set; } = "";
    [Indexed] public string? CategoryId { get; set; }
    public string? Image { get; set; }
    [Indexed] public bool IsAvailable { get; set; }
    [Indexed] public bool IsArchived { get; set; }
}

[Table("categories")]
internal sealed class CategoryRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    [Indexed] public string NormalizedName { get; set; } = "";
    [Indexed] public int SortOrder { get; set; }
    [Indexed] public bool IsActive { get; set; } = true;
    [Indexed] public bool IsArchived { get; set; }
}

[Table("option_groups")]
internal sealed class OptionGroupRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    [Indexed] public string NormalizedLabel { get; set; } = "";
    public string Mode { get; set; } = nameof(OptionSelectionMode.Single);
    public int MinSelections { get; set; }
    public int MaxSelections { get; set; } = 1;
    [Indexed] public int SortOrder { get; set; }
    [Indexed] public bool IsAvailable { get; set; } = true;
    [Indexed] public bool IsArchived { get; set; }
}

[Table("option_values")]
internal sealed class OptionValueRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string GroupId { get; set; } = "";
    public string Label { get; set; } = "";
    [Indexed] public string NormalizedLabel { get; set; } = "";
    public decimal PriceAdjustment { get; set; }
    [Indexed] public int SortOrder { get; set; }
    [Indexed] public bool IsAvailable { get; set; } = true;
    [Indexed] public bool IsArchived { get; set; }
    [Indexed] public bool IsDefault { get; set; }
}

[Table("combos")]
internal sealed class ComboRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public decimal Price { get; set; }
    [Indexed] public int SortOrder { get; set; }
    [Indexed] public bool IsAvailable { get; set; } = true;
    [Indexed] public bool IsArchived { get; set; }
    public string SlotsJson { get; set; } = "[]";
}

[Table("product_option_assignments")]
internal sealed class ProductOptionAssignmentRow
{
    [PrimaryKey] public string Id { get; set; } = "";
    [Indexed] public string ProductId { get; set; } = "";
    [Indexed] public string OptionGroupId { get; set; } = "";
    [Indexed] public int SortOrder { get; set; }
    [Indexed] public bool IsRequired { get; set; }
}

public sealed class SqliteSettingsStore(string databasePath) : ISettingsStore
{
    private const string VatKey = "vat-rate";
    private const string VatPolicyKey = "vat-policy";
    private const string PaymentKey = "payment-settings";
    private const string ReceiptInvoiceKey = "receipt-invoice-settings";
    private const string LabelPrinterKey = "label-printer-settings";
    private const string LoyaltyPolicyKey = "loyalty-policy";
    private const string FeatureToggleKey = "feature-toggles";
    private const string SelfOrderLanKey = "self-order-lan-settings";
    private const string CloudSyncKey = "cloud-sync-settings";
    private const string LocalStoreIdentityKey = "local-store-identity";
    private const string WorkShiftTemplatesKey = "work-shift-templates";
    private readonly SQLiteAsyncConnection _db = CreateConnection(databasePath);

    public async Task<decimal> GetVatRateAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(VatKey);
        return row is null ? Vat.DefaultRate : Vat.ValidateRate(row.DecimalValue);
    }

    public async Task SetVatRateAsync(decimal rate)
    {
        // A rate-only change keeps the captured mode but is still a new policy revision.
        VatPricingMode mode;
        try { mode = (await GetVatPolicyAsync()).Mode; }
        catch (InvalidDataException) { mode = VatPricingMode.TaxExclusive; } // Repair path: a rate save replaces a malformed row.
        await SetVatPolicyAsync(rate, mode);
    }

    private sealed record StoredVatPolicy(int Mode, long Revision);

    public async Task<VatPolicy> GetVatPolicyAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        // Both rows are read in ONE transaction so a quote can never mix an old rate with a new mode/revision.
        VatPolicy policy = VatPolicy.Legacy(Vat.DefaultRate);
        await _db.RunInTransactionAsync(connection => policy = ReadVatPolicy(connection));
        return policy;
    }

    /// <summary>Reads the whole VAT policy inside an existing SQLite transaction (Server-authoritative pricing).</summary>
    internal static VatPolicy ReadVatPolicy(SQLiteConnection connection) =>
        ReadPolicy(connection.Find<SettingRow>(VatKey), connection.Find<SettingRow>(VatPolicyKey));

    private static VatPolicy ReadPolicy(SettingRow? rateRow, SettingRow? policyRow)
    {
        var rate = rateRow?.DecimalValue ?? Vat.DefaultRate;
        if (string.IsNullOrWhiteSpace(policyRow?.TextValue)) return VatPolicy.Legacy(rate);
        StoredVatPolicy? stored;
        try { stored = JsonSerializer.Deserialize<StoredVatPolicy>(policyRow.TextValue); }
        catch (JsonException) { throw new InvalidDataException("Chính sách VAT đã lưu không hợp lệ."); }
        // Unknown/malformed mode fails closed instead of guessing a formula.
        if (stored is null || !Enum.IsDefined(typeof(VatPricingMode), stored.Mode) || stored.Revision < 0)
            throw new InvalidDataException("Chính sách VAT đã lưu không hợp lệ.");
        return new VatPolicy(Vat.ValidateRate(rate), (VatPricingMode)stored.Mode, stored.Revision);
    }

    private static long? SalvageRevision(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("Revision", out var value) && value.TryGetInt64(out var revision) && revision >= 0
                ? revision : null;
        }
        catch (JsonException) { return null; }
    }

    public async Task<VatPolicy> SetVatPolicyAsync(decimal rate, VatPricingMode mode)
    {
        Vat.ValidateRate(rate);
        if (!Enum.IsDefined(mode)) throw new InvalidOperationException("Chế độ giá VAT không hợp lệ.");
        await _db.CreateTableAsync<SettingRow>();
        VatPolicy saved = VatPolicy.Legacy(rate);
        await _db.RunInTransactionAsync(connection =>
        {
            long previousRevision;
            try { previousRevision = ReadVatPolicy(connection).Revision; }
            catch (InvalidDataException)
            {
                // A malformed stored policy must be repairable by saving a valid one: keep the revision monotonic by
                // salvaging the stored value when it is readable, otherwise jump past any plausible earlier revision.
                previousRevision = SalvageRevision(connection.Find<SettingRow>(VatPolicyKey)?.TextValue)
                    ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            }
            saved = new VatPolicy(rate, mode, previousRevision + 1);
            connection.InsertOrReplace(new SettingRow { Key = VatKey, DecimalValue = rate });
            connection.InsertOrReplace(new SettingRow
            {
                Key = VatPolicyKey,
                TextValue = JsonSerializer.Serialize(new StoredVatPolicy((int)mode, saved.Revision))
            });
        });
        return saved;
    }

    public async Task<PaymentSettings> GetPaymentSettingsAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(PaymentKey);
        var settings = string.IsNullOrWhiteSpace(row?.TextValue)
            ? new PaymentSettings()
            : JsonSerializer.Deserialize<PaymentSettings>(row.TextValue) ?? new PaymentSettings();
        return string.Equals(settings.QrProvider, "PayOS", StringComparison.OrdinalIgnoreCase)
            ? settings
            : settings with
            {
                QrEnabled = false,
                SplitCashQrEnabled = false,
                QrProvider = "PayOS",
                QrMerchantAccount = "",
                ProviderApiTokenReference = "",
                ProviderMerchantAccountReference = "",
                ProviderBankCode = "",
                ProviderWebhookSecretReference = ""
            };
    }

    public async Task SetPaymentSettingsAsync(PaymentSettings settings)
    {
        settings.Validate();
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow { Key = PaymentKey, TextValue = JsonSerializer.Serialize(settings) });
    }

    public async Task<ReceiptInvoiceSettings> GetReceiptInvoiceSettingsAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(ReceiptInvoiceKey);
        var identity = await GetLocalStoreIdentityAsync();
        var fallbackName = !string.IsNullOrWhiteSpace(identity.StoreName)
            ? identity.StoreName
            : SellerSnapshot.Default.DisplayName;

        if (string.IsNullOrWhiteSpace(row?.StringValue))
        {
            return ReceiptInvoiceSettings.Default with { Seller = new SellerSnapshot(fallbackName) };
        }

        try
        {
            var settings = JsonSerializer.Deserialize<ReceiptInvoiceSettings>(row.StringValue) ?? ReceiptInvoiceSettings.Default;
            if (string.IsNullOrWhiteSpace(settings.Seller.DisplayName)
                || string.Equals(settings.Seller.DisplayName, "Beans & Bills", StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(identity.StoreName)
                    && string.Equals(settings.Seller.DisplayName, SellerSnapshot.Default.DisplayName, StringComparison.Ordinal)))
            {
                settings = settings with { Seller = settings.Seller with { DisplayName = fallbackName } };
            }

            return settings;
        }
        catch (JsonException)
        {
            return ReceiptInvoiceSettings.Default with { Seller = new SellerSnapshot(fallbackName) };
        }
    }

    public async Task SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings settings)
    {
        settings.Invoice.Validate();
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow
        {
            Key = ReceiptInvoiceKey,
            StringValue = JsonSerializer.Serialize(settings),
        });
    }

    public async Task<LabelPrinterSettings> GetLabelPrinterSettingsAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(LabelPrinterKey);
        if (string.IsNullOrWhiteSpace(row?.StringValue)) return new LabelPrinterSettings();
        try
        {
            return (JsonSerializer.Deserialize<LabelPrinterSettings>(row.StringValue) ?? new LabelPrinterSettings()).Validate();
        }
        catch (Exception)
        {
            return new LabelPrinterSettings();
        }
    }

    public async Task SetLabelPrinterSettingsAsync(LabelPrinterSettings settings)
    {
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow
        {
            Key = LabelPrinterKey,
            StringValue = JsonSerializer.Serialize(settings.Validate()),
        });
    }

    public async Task<LoyaltyPolicy> GetLoyaltyPolicyAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(LoyaltyPolicyKey);
        if (string.IsNullOrWhiteSpace(row?.StringValue)) return new LoyaltyPolicy();
        try
        {
            return (JsonSerializer.Deserialize<LoyaltyPolicy>(row.StringValue) ?? new LoyaltyPolicy()).Validate();
        }
        catch (Exception)
        {
            return new LoyaltyPolicy();
        }
    }

    public async Task SetLoyaltyPolicyAsync(LoyaltyPolicy policy)
    {
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow
        {
            Key = LoyaltyPolicyKey,
            StringValue = JsonSerializer.Serialize(policy.Validate()),
        });
    }

    public async Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(FeatureToggleKey);
        if (string.IsNullOrWhiteSpace(row?.StringValue)) return new FeatureToggleSettings();
        try
        {
            return (JsonSerializer.Deserialize<FeatureToggleSettings>(row.StringValue) ?? new FeatureToggleSettings()).Validate();
        }
        catch (Exception)
        {
            return new FeatureToggleSettings();
        }
    }

    public async Task SetFeatureToggleSettingsAsync(FeatureToggleSettings settings)
    {
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow
        {
            Key = FeatureToggleKey,
            StringValue = JsonSerializer.Serialize(settings.Validate()),
        });
    }

    public async Task<SelfOrderLanSettings> GetSelfOrderLanSettingsAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(SelfOrderLanKey);
        if (string.IsNullOrWhiteSpace(row?.StringValue)) return new SelfOrderLanSettings();
        try { return (JsonSerializer.Deserialize<SelfOrderLanSettings>(row.StringValue) ?? new SelfOrderLanSettings()).Validate(); }
        catch { return new SelfOrderLanSettings(); }
    }

    public async Task SetSelfOrderLanSettingsAsync(SelfOrderLanSettings settings)
    {
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow
        {
            Key = SelfOrderLanKey,
            StringValue = JsonSerializer.Serialize(settings.Validate()),
        });
    }

    public async Task<CloudSyncSettings> GetCloudSyncSettingsAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(CloudSyncKey);
        if (string.IsNullOrWhiteSpace(row?.StringValue)) return new CloudSyncSettings();
        try { return (JsonSerializer.Deserialize<CloudSyncSettings>(row.StringValue) ?? new CloudSyncSettings()).Validate(); }
        catch { return new CloudSyncSettings(); }
    }

    public async Task SetCloudSyncSettingsAsync(CloudSyncSettings settings)
    {
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow
        {
            Key = CloudSyncKey,
            StringValue = JsonSerializer.Serialize(settings.Validate())
        });
    }

    public async Task<LocalStoreIdentity> GetLocalStoreIdentityAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(LocalStoreIdentityKey);
        if (string.IsNullOrWhiteSpace(row?.StringValue)) return new LocalStoreIdentity();
        try { return (JsonSerializer.Deserialize<LocalStoreIdentity>(row.StringValue) ?? new LocalStoreIdentity()).Validate(); }
        catch { return new LocalStoreIdentity(); }
    }

    public async Task SetLocalStoreIdentityAsync(LocalStoreIdentity identity)
    {
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow
        {
            Key = LocalStoreIdentityKey,
            StringValue = JsonSerializer.Serialize(identity.Validate()),
        });
    }

    public async Task<IReadOnlyList<WorkShiftTemplate>> GetWorkShiftTemplatesAsync()
    {
        await _db.CreateTableAsync<SettingRow>();
        var row = await _db.FindAsync<SettingRow>(WorkShiftTemplatesKey);
        if (string.IsNullOrWhiteSpace(row?.StringValue)) return WorkShiftTemplate.Defaults;
        try
        {
            return WorkShiftScheduler.Validate(JsonSerializer.Deserialize<List<WorkShiftTemplate>>(row.StringValue) ?? [.. WorkShiftTemplate.Defaults]);
        }
        catch (Exception)
        {
            return WorkShiftTemplate.Defaults;
        }
    }

    public async Task SetWorkShiftTemplatesAsync(IReadOnlyList<WorkShiftTemplate> templates)
    {
        var validated = WorkShiftScheduler.Validate(templates);
        await _db.CreateTableAsync<SettingRow>();
        await _db.InsertOrReplaceAsync(new SettingRow
        {
            Key = WorkShiftTemplatesKey,
            StringValue = JsonSerializer.Serialize(validated),
        });
    }

    internal static SQLiteAsyncConnection CreateConnection(string databasePath) =>
        new(databasePath, SQLiteOpenFlags.ReadWrite | SQLiteOpenFlags.Create | SQLiteOpenFlags.SharedCache);
}

public sealed class SqliteCategoryStore(string databasePath) : ICategoryStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<Category>> AllAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<CategoryRow>().ToListAsync();
        return [.. Category.OrderAlphabetically(rows.Select(ToCategory))];
    }

    public async Task SaveAsync(Category category)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var row = ToRow(category);
            connection.InsertOrReplace(row);
            SqliteLanWorkspaceStore.Append(connection, "menu.category", row.Id, row.NormalizedName, "menu.category.upserted");
        });
    }

    public async Task ArchiveAsync(string id)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<CategoryRow>(id);
        if (row is null) return;
        row.IsArchived = true;
        row.IsActive = false;
        await _db.RunInTransactionAsync(connection =>
        {
            connection.Update(row);
            SqliteLanWorkspaceStore.Append(connection, "menu.category", row.Id, row.NormalizedName, "menu.category.archived");
        });
    }

    public async Task DeleteAsync(string id)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<CategoryRow>(id);
            if (row is null) return;
            connection.Delete(row);
            SqliteLanWorkspaceStore.Append(connection, "menu.category", row.Id, "deleted", "menu.category.archived");
        });
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<ProductRow>();
        await _db.CreateTableAsync<CategoryRow>();
        await SqliteLanWorkspaceStore.PrepareAsync(_db);
        await SqliteCatalogMigrator.EnsureProductCategoryIdColumnAsync(_db);
        await SqliteCatalogMigrator.MigrateLegacyCategoriesAsync(_db);
        _ready = true;
    }

    private static Category ToCategory(CategoryRow row) =>
        new(row.Id, row.Name, row.IsActive, row.IsArchived);

    internal static CategoryRow ToRow(Category category) => new()
    {
        Id = category.Id,
        Name = category.Name,
        NormalizedName = Category.NormalizeName(category.Name),
        // Kept as zero only for compatibility with existing SQLite schemas.
        // Category display order is derived from its Vietnamese name.
        SortOrder = 0,
        IsActive = category.IsActive,
        IsArchived = category.IsArchived,
    };
}

public sealed class SqliteOptionGroupStore(string databasePath) : IOptionGroupStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<MenuOptionGroup>> AllAsync()
    {
        await ReadyAsync();
        var groups = await _db.Table<OptionGroupRow>()
            .OrderBy(group => group.SortOrder)
            .ThenBy(group => group.Label)
            .ToListAsync();
        var values = await _db.Table<OptionValueRow>()
            .OrderBy(value => value.SortOrder)
            .ThenBy(value => value.Label)
            .ToListAsync();
        return [.. groups.Select(group => ToGroup(group, values.Where(value => value.GroupId == group.Id).Select(ToValue).ToList()))];
    }

    public async Task SaveAsync(MenuOptionGroup group)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            connection.InsertOrReplace(ToRow(group));
            var existing = connection.Table<OptionValueRow>().Where(value => value.GroupId == group.Id).ToList();
            foreach (var old in existing.Where(old => group.Values.All(value => value.Id != old.Id)))
            {
                old.IsArchived = true;
                old.IsAvailable = false;
                connection.Update(old);
            }
            foreach (var value in group.Values)
            {
                connection.InsertOrReplace(ToRow(group.Id, value));
            }
            SqliteLanWorkspaceStore.Append(connection, "menu.options", group.Id, "", "menu.refetch");
        });
    }

    public async Task ArchiveAsync(string id)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var row = connection.Find<OptionGroupRow>(id);
            if (row is null) return;
            row.IsArchived = true;
            row.IsAvailable = false;
            connection.Update(row);
            foreach (var value in connection.Table<OptionValueRow>().Where(value => value.GroupId == id).ToList())
            {
                value.IsArchived = true;
                value.IsAvailable = false;
                connection.Update(value);
            }
            SqliteLanWorkspaceStore.Append(connection, "menu.options", id, "", "menu.refetch");
        });
    }

    public async Task DeleteAsync(string id)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            connection.Delete<OptionGroupRow>(id);
            foreach (var value in connection.Table<OptionValueRow>().Where(value => value.GroupId == id).ToList())
                connection.Delete(value);
            SqliteLanWorkspaceStore.Append(connection, "menu.options", id, "", "menu.refetch");
        });
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await SqliteLanWorkspaceStore.PrepareAsync(_db);
        await _db.CreateTableAsync<OptionGroupRow>();
        await _db.CreateTableAsync<OptionValueRow>();
        await _db.RunInTransactionAsync(connection =>
        {
            var changed = connection.Execute("UPDATE option_groups SET MinSelections = 1, MaxSelections = 1 WHERE Mode = ? AND (MinSelections != 1 OR MaxSelections != 1)", nameof(OptionSelectionMode.Single));
            if (changed > 0) SqliteLanWorkspaceStore.Append(connection, "menu.options", "migration", "", "menu.refetch");
        });
        _ready = true;
    }

    private static MenuOptionGroup ToGroup(OptionGroupRow row, IReadOnlyList<MenuOptionValue> values)
    {
        var mode = Enum.TryParse<OptionSelectionMode>(row.Mode, out var parsed) ? parsed : OptionSelectionMode.Single;
        return new MenuOptionGroup(
            row.Id,
            row.Label,
            mode,
            mode == OptionSelectionMode.Single ? 1 : row.MinSelections,
            mode == OptionSelectionMode.Single ? 1 : row.MaxSelections,
            row.SortOrder,
            row.IsAvailable,
            row.IsArchived,
            values);
    }

    private static MenuOptionValue ToValue(OptionValueRow row) => new(
        row.Id,
        row.Label,
        row.PriceAdjustment,
        row.SortOrder,
        row.IsAvailable,
        row.IsArchived,
        row.IsDefault);

    private static OptionGroupRow ToRow(MenuOptionGroup group) => new()
    {
        Id = group.Id,
        Label = group.Label,
        NormalizedLabel = Category.NormalizeName(group.Label),
        Mode = group.Mode.ToString(),
        MinSelections = group.Mode == OptionSelectionMode.Single ? 1 : group.MinSelections,
        MaxSelections = group.Mode == OptionSelectionMode.Single ? 1 : group.MaxSelections,
        SortOrder = group.SortOrder,
        IsAvailable = group.IsAvailable,
        IsArchived = group.IsArchived,
    };

    private static OptionValueRow ToRow(string groupId, MenuOptionValue value) => new()
    {
        Id = value.Id,
        GroupId = groupId,
        Label = value.Label,
        NormalizedLabel = Category.NormalizeName(value.Label),
        PriceAdjustment = value.PriceAdjustment,
        SortOrder = value.SortOrder,
        IsAvailable = value.IsAvailable,
        IsArchived = value.IsArchived,
        IsDefault = value.IsDefault,
    };
}

public sealed class SqliteComboStore(string databasePath) : IComboStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<ComboProduct>> AllAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<ComboRow>().OrderBy(row => row.SortOrder).ThenBy(row => row.Name).ToListAsync();
        return [.. rows.Select(ToCombo)];
    }

    public async Task<IReadOnlyList<ComboProduct>> SellableAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<ComboRow>()
            .Where(row => row.IsAvailable && !row.IsArchived)
            .OrderBy(row => row.SortOrder)
            .ThenBy(row => row.Name)
            .ToListAsync();
        return [.. rows.Select(ToCombo)];
    }

    public async Task SaveAsync(ComboProduct combo)
    {
        await ReadyAsync();
        await _db.InsertOrReplaceAsync(ToRow(combo));
    }

    public async Task ArchiveAsync(string id)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<ComboRow>(id);
        if (row is null) return;
        row.IsArchived = true;
        row.IsAvailable = false;
        await _db.UpdateAsync(row);
    }

    public async Task DeleteAsync(string id)
    {
        await ReadyAsync();
        await _db.DeleteAsync<ComboRow>(id);
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<ComboRow>();
        _ready = true;
    }

    private static ComboProduct ToCombo(ComboRow row) => new(
        row.Id,
        row.Name,
        row.Price,
        row.SortOrder,
        row.IsAvailable,
        row.IsArchived,
        JsonSerializer.Deserialize<List<ComboSlot>>(row.SlotsJson) ?? []);

    private static ComboRow ToRow(ComboProduct combo) => new()
    {
        Id = combo.Id,
        Name = combo.Name,
        Price = combo.Price,
        SortOrder = combo.SortOrder,
        IsAvailable = combo.IsAvailable,
        IsArchived = combo.IsArchived,
        SlotsJson = JsonSerializer.Serialize(combo.Slots),
    };
}

public sealed class SqliteProductOptionAssignmentStore(string databasePath) : IProductOptionAssignmentStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<ProductOptionAssignment>> AllAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<ProductOptionAssignmentRow>()
            .OrderBy(row => row.ProductId)
            .ThenBy(row => row.SortOrder)
            .ToListAsync();
        return [.. rows.Select(ToAssignment)];
    }

    public async Task<IReadOnlyList<ProductOptionAssignment>> ByProductAsync(string productId)
    {
        await ReadyAsync();
        var rows = await _db.Table<ProductOptionAssignmentRow>()
            .Where(row => row.ProductId == productId)
            .OrderBy(row => row.SortOrder)
            .ToListAsync();
        return [.. rows.Select(ToAssignment)];
    }

    public async Task SaveForProductAsync(string productId, IReadOnlyList<ProductOptionAssignment> assignments)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            foreach (var row in connection.Table<ProductOptionAssignmentRow>().Where(row => row.ProductId == productId).ToList())
                connection.Delete(row);

            foreach (var assignment in assignments.OrderBy(item => item.SortOrder))
                connection.Insert(ToRow(assignment with { ProductId = productId }));
            SqliteLanWorkspaceStore.Append(connection, "menu.options", productId, "", "menu.refetch");
        });
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await SqliteLanWorkspaceStore.PrepareAsync(_db);
        await _db.CreateTableAsync<ProductOptionAssignmentRow>();
        _ready = true;
    }

    private static ProductOptionAssignment ToAssignment(ProductOptionAssignmentRow row) => new(row.ProductId, row.OptionGroupId, row.SortOrder, row.IsRequired);

    private static ProductOptionAssignmentRow ToRow(ProductOptionAssignment assignment) => new()
    {
        Id = $"{assignment.ProductId}:{assignment.OptionGroupId}",
        ProductId = assignment.ProductId,
        OptionGroupId = assignment.OptionGroupId,
        SortOrder = assignment.SortOrder,
        IsRequired = assignment.IsRequired,
    };
}

public sealed class SqliteProductStore(string databasePath) : IProductStore
{
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private bool _ready;

    public async Task<IReadOnlyList<Product>> AllAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<ProductRow>().OrderBy(x => x.Name).ToListAsync();
        return [.. rows.Select(ToProduct)];
    }

    public async Task<IReadOnlyList<Product>> SellableAsync()
    {
        await ReadyAsync();
        var rows = await _db.Table<ProductRow>()
            .Where(x => x.IsAvailable && !x.IsArchived)
            .OrderBy(x => x.Name)
            .ToListAsync();
        return [.. rows.Select(ToProduct)];
    }

    public async Task SaveAsync(Product product)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            var row = ToRow(product);
            connection.InsertOrReplace(row);
            SqliteLanWorkspaceStore.Append(connection, "menu.product", row.Id, row.Name, "menu.product.upserted");
        });
    }

    public async Task ArchiveAsync(string id)
    {
        await ReadyAsync();
        var row = await _db.FindAsync<ProductRow>(id);
        if (row is null) return;
        row.IsArchived = true;
        row.IsAvailable = false;
        await _db.RunInTransactionAsync(connection =>
        {
            connection.Update(row);
            SqliteLanWorkspaceStore.Append(connection, "menu.product", row.Id, row.Name, "menu.product.archived");
        });
    }

    public async Task DeleteAsync(string id)
    {
        await ReadyAsync();
        await _db.RunInTransactionAsync(connection =>
        {
            connection.Delete<ProductRow>(id);
            foreach (var assignment in connection.Table<ProductOptionAssignmentRow>().Where(item => item.ProductId == id).ToList())
                connection.Delete(assignment);
            SqliteLanWorkspaceStore.Append(connection, "menu.product", id, "deleted", "menu.product.archived");
        });
    }

    private async Task ReadyAsync()
    {
        if (_ready) return;
        await _db.CreateTableAsync<ProductRow>();
        await _db.CreateTableAsync<CategoryRow>();
        await SqliteLanWorkspaceStore.PrepareAsync(_db);
        await SqliteCatalogMigrator.EnsureProductCategoryIdColumnAsync(_db);
        foreach (var product in SeedProducts)
        {
            if (await _db.FindAsync<ProductRow>(product.Id) is null)
                await _db.InsertAsync(ToRow(product));
        }

        foreach (var id in RetiredSeedIds)
        {
            var row = await _db.FindAsync<ProductRow>(id);
            if (row is null || row.IsArchived) continue;
            row.IsArchived = true;
            row.IsAvailable = false;
            await _db.UpdateAsync(row);
        }
        await SqliteCatalogMigrator.MigrateLegacyCategoriesAsync(_db);
        _ready = true;
    }

    private static Product ToProduct(ProductRow row) =>
        new(row.Id, row.Name, row.Price, row.Category, row.Image, row.IsAvailable, row.IsArchived, row.CategoryId);

    private static ProductRow ToRow(Product product) => new()
    {
        Id = product.Id,
        Name = product.Name,
        Price = product.Price,
        Category = product.Category,
        CategoryId = product.CategoryId,
        Image = product.Image,
        IsAvailable = product.IsAvailable,
        IsArchived = product.IsArchived,
    };

    private static readonly Product[] SeedProducts =
    [
        new("pl-milk-tea", "Trà Sữa Phúc Long (L)", 60_000m, "Trà sữa", "phuc-long-milk-tea.jpg"),
        new("pl-oolong-milk-tea", "Trà Ô Long Sữa (L)", 60_000m, "Trà sữa", "oolong-milk-tea.jpg"),
        new("pl-chocolate-milk-tea", "Trà Sữa Socola (M)", 60_000m, "Trà sữa", "chocolate-milk-tea.jpg"),
        new("pl-black-milk-tea", "Hồng Trà Sữa (L)", 60_000m, "Trà sữa", "black-milk-tea.jpg"),
        new("pl-matcha-milk-tea", "Trà Sữa Matcha (L)", 69_000m, "Trà sữa", "matcha-milk-tea.jpg"),
        new("pl-jasmine-milk-tea", "Trà Sữa Lài (M)", 55_000m, "Trà sữa", "jasmine-milk-tea.jpg"),
        new("pl-longan-lotus-milk-tea", "Trà Sữa Nhãn Sen (M)", 60_000m, "Trà sữa", "longan-lotus-milk-tea.jpg"),
        new("pl-oolong-jasmine-konjac", "Trà Sữa Ô Long Lài Thạch Konjac (L)", 69_000m, "Trà sữa", "oolong-jasmine-konjac-milk-tea.jpg"),
    ];

    private static readonly string[] RetiredSeedIds =
    [
        "coffee-milk", "coffee-black", "bac-xiu", "espresso", "americano", "cappuccino",
        "matcha-latte", "peach-tea", "croissant", "brownie", "cream-puff", "tiramisu",
        "fries", "baguette",
    ];
}

internal static class SqliteCatalogMigrator
{
    public static async Task EnsureProductCategoryIdColumnAsync(SQLiteAsyncConnection db)
    {
        try
        {
            await db.ExecuteAsync("ALTER TABLE products ADD COLUMN CategoryId TEXT");
        }
        catch (SQLiteException ex) when (ex.Message.Contains("duplicate column", StringComparison.OrdinalIgnoreCase))
        {
        }
    }

    public static async Task MigrateLegacyCategoriesAsync(SQLiteAsyncConnection db)
    {
        var products = await db.Table<ProductRow>().ToListAsync();
        var categories = await db.Table<CategoryRow>().ToListAsync();

        foreach (var group in products
            .Where(product => !string.IsNullOrWhiteSpace(product.Category))
            .GroupBy(product => Category.NormalizeName(product.Category)))
        {
            var category = categories.FirstOrDefault(row => row.NormalizedName == group.Key);
            if (category is null)
            {
                var displayName = group.Select(product => product.Category.Trim())
                    .OrderByDescending(value => value.Length)
                    .First();
                category = new CategoryRow
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = displayName,
                    NormalizedName = group.Key,
                    SortOrder = 0,
                    IsActive = true,
                    IsArchived = false,
                };
                await db.InsertAsync(category);
                categories.Add(category);
            }

            foreach (var product in group.Where(product => string.IsNullOrWhiteSpace(product.CategoryId)))
            {
                product.CategoryId = category.Id;
                product.Category = category.Name;
                await db.UpdateAsync(product);
            }
        }
    }
}
