using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Pos.Core;
using SQLite;

namespace Pos.Data;

/// <summary>
/// Display-only catalogue projection captured on one SQLite connection in one read transaction.
/// Authorization belongs to the caller's current LAN request, never to the Server UI session.
/// Revision is a deterministic content hash, not a workspace cursor, quote or command CAS token.
/// </summary>
public sealed class SqliteLanSalesCatalogReader(
    string databasePath,
    SqliteProductStore products,
    SqliteCategoryStore categories,
    SqliteOptionGroupStore optionGroups,
    SqliteProductOptionAssignmentStore assignments,
    SqliteComboStore combos,
    SqliteSettingsStore settings) : ILanSalesCatalogReader
{
    private static readonly JsonSerializerOptions RevisionJson = new(JsonSerializerDefaults.Web);
    private readonly SQLiteAsyncConnection _db = SqliteSettingsStore.CreateConnection(databasePath);
    private readonly SemaphoreSlim _initializeGate = new(1, 1);
    private bool _initialized;

    public async Task<LanSalesCatalogSnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        LanSalesCatalogSnapshot? snapshot = null;
        await _db.RunInTransactionAsync(connection =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sellable = connection.Table<ProductRow>().Where(row => row.IsAvailable && !row.IsArchived)
                .ToList().OrderBy(row => row.Name, StringComparer.Ordinal).ThenBy(row => row.Id, StringComparer.Ordinal)
                .Select(row => new Product(row.Id, row.Name, row.Price, row.Category, row.Image,
                    row.IsAvailable, row.IsArchived, row.CategoryId)).ToArray();
            var activeCategories = Category.OrderAlphabetically(connection.Table<CategoryRow>()
                    .Where(row => row.IsActive && !row.IsArchived).ToList()
                    .OrderBy(row => row.Id, StringComparer.Ordinal)
                    .Select(row => new Category(row.Id, row.Name, row.IsActive, row.IsArchived)))
                .ToArray();
            var values = connection.Table<OptionValueRow>().ToList()
                .OrderBy(row => row.SortOrder).ThenBy(row => row.Label, StringComparer.Ordinal)
                .ThenBy(row => row.Id, StringComparer.Ordinal).ToLookup(row => row.GroupId, StringComparer.Ordinal);
            var groups = connection.Table<OptionGroupRow>().ToList()
                .OrderBy(row => row.SortOrder).ThenBy(row => row.Label, StringComparer.Ordinal)
                .ThenBy(row => row.Id, StringComparer.Ordinal)
                .Select(row => ToGroup(row, values[row.Id].Select(ToValue).ToArray())).ToArray();
            var productAssignments = connection.Table<ProductOptionAssignmentRow>().ToList()
                .OrderBy(row => row.ProductId, StringComparer.Ordinal).ThenBy(row => row.SortOrder)
                .ThenBy(row => row.OptionGroupId, StringComparer.Ordinal).ThenBy(row => row.Id, StringComparer.Ordinal)
                .Select(row => new ProductOptionAssignment(row.ProductId, row.OptionGroupId, row.SortOrder, row.IsRequired))
                .ToArray();
            var sellableCombos = connection.Table<ComboRow>().Where(row => row.IsAvailable && !row.IsArchived)
                .ToList().OrderBy(row => row.SortOrder).ThenBy(row => row.Name, StringComparer.Ordinal)
                .ThenBy(row => row.Id, StringComparer.Ordinal)
                .Select(row => new ComboProduct(row.Id, row.Name, row.Price, row.SortOrder,
                    row.IsAvailable, row.IsArchived, JsonSerializer.Deserialize<List<ComboSlot>>(row.SlotsJson) ?? []))
                .ToArray();

            // Project only these operational settings. Never serialize the settings table or secrets.
            // Missing/malformed JSON follows SqliteSettingsStore's existing display-read fallback policy.
            // The WHOLE policy (rate + mode + revision) is read in this one transaction; a malformed row fails closed.
            var vatPolicy = SqliteSettingsStore.ReadVatPolicy(connection).Validate();
            var vat = vatPolicy.Rate;
            var vatMode = vatPolicy.Mode;
            var vatRevision = vatPolicy.Revision;
            var features = ReadFeatures(connection.Find<SettingRow>("feature-toggles")?.StringValue);
            var loyalty = ReadLoyalty(connection.Find<SettingRow>("loyalty-policy")?.StringValue);
            var revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
                new { sellable, activeCategories, groups, productAssignments, sellableCombos, vat, vatMode, vatRevision, features, loyalty },
                RevisionJson))));
            cancellationToken.ThrowIfCancellationRequested();
            snapshot = new LanSalesCatalogSnapshot(sellable, activeCategories, groups, productAssignments,
                sellableCombos, vat, features, loyalty, revision, vatMode, vatRevision);
        }).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return snapshot ?? throw new InvalidOperationException("Catalogue transaction did not produce a snapshot.");
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        await _initializeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_initialized) return;
            // Reuse the production raw store singletons: their existing readiness owns legacy category
            // migration, built-in product seeding/retirement and Single option-bound normalization.
            // These setup writes run before capture. None of these separate reads enters the response.
            // Do not replace these instances with fresh stores on every request: ReadyAsync can seed.
            _ = await products.AllAsync().ConfigureAwait(false);
            _ = await categories.AllAsync().ConfigureAwait(false);
            _ = await optionGroups.AllAsync().ConfigureAwait(false);
            _ = await assignments.AllAsync().ConfigureAwait(false);
            _ = await combos.AllAsync().ConfigureAwait(false);
            _ = await settings.GetVatRateAsync().ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            _initialized = true;
        }
        finally { _initializeGate.Release(); }
    }

    private static MenuOptionGroup ToGroup(OptionGroupRow row, IReadOnlyList<MenuOptionValue> values)
    {
        var mode = Enum.TryParse<OptionSelectionMode>(row.Mode, out var parsed) ? parsed : OptionSelectionMode.Single;
        return new MenuOptionGroup(row.Id, row.Label, mode,
            mode == OptionSelectionMode.Single ? 1 : row.MinSelections,
            mode == OptionSelectionMode.Single ? 1 : row.MaxSelections,
            row.SortOrder, row.IsAvailable, row.IsArchived, values);
    }

    private static MenuOptionValue ToValue(OptionValueRow row) => new(row.Id, row.Label,
        row.PriceAdjustment, row.SortOrder, row.IsAvailable, row.IsArchived, row.IsDefault);

    private static FeatureToggleSettings ReadFeatures(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new FeatureToggleSettings();
        try { return (JsonSerializer.Deserialize<FeatureToggleSettings>(json) ?? new FeatureToggleSettings()).Validate(); }
        catch (JsonException) { return new FeatureToggleSettings(); }
        catch (InvalidOperationException) { return new FeatureToggleSettings(); }
    }

    private static LoyaltyPolicy ReadLoyalty(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new LoyaltyPolicy();
        try { return (JsonSerializer.Deserialize<LoyaltyPolicy>(json) ?? new LoyaltyPolicy()).Validate(); }
        catch (JsonException) { return new LoyaltyPolicy(); }
        catch (InvalidOperationException) { return new LoyaltyPolicy(); }
    }
}
