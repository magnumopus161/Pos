using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Pos.Core;

/// <summary>
/// Redacted read model that lets the shared sales UI render the same catalogue, options, combos,
/// VAT and feature switches on a LAN Client as on the Server. It is display/validation input only:
/// the Server still reprices, reauthorizes and commits every command. It never carries credentials,
/// provider settings, host controls, customer data or any writable authority.
/// </summary>
public sealed record LanSalesCatalogSnapshot(
    IReadOnlyList<Product> Products,
    IReadOnlyList<Category> Categories,
    IReadOnlyList<MenuOptionGroup> OptionGroups,
    IReadOnlyList<ProductOptionAssignment> OptionAssignments,
    IReadOnlyList<ComboProduct> Combos,
    decimal VatRate,
    FeatureToggleSettings FeatureToggles,
    LoyaltyPolicy LoyaltyPolicy,
    string Revision,
    VatPricingMode VatMode = VatPricingMode.TaxExclusive,
    long VatPolicyRevision = 0)
{
    public VatPolicy VatPolicy => new(VatRate, VatMode, VatPolicyRevision);
}

public interface ILanSalesCatalogReader
{
    Task<LanSalesCatalogSnapshot> ReadAsync(CancellationToken cancellationToken = default);
}

/// <summary>Server-side projection built only from the authoritative local stores.</summary>
public sealed class LocalLanSalesCatalogReader(
    IProductStore products,
    ICategoryStore categories,
    IOptionGroupStore optionGroups,
    IProductOptionAssignmentStore assignments,
    IComboStore combos,
    ISettingsStore settings) : ILanSalesCatalogReader
{
    private static readonly JsonSerializerOptions RevisionJson = new(JsonSerializerDefaults.Web);

    public async Task<LanSalesCatalogSnapshot> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sellable = (await products.SellableAsync()).Where(item => item.IsAvailable && !item.IsArchived).ToArray();
        var activeCategories = (await categories.AllAsync()).Where(item => item.IsActive && !item.IsArchived).ToArray();
        var groups = (await optionGroups.AllAsync()).ToArray();
        var productAssignments = (await assignments.AllAsync()).ToArray();
        var sellableCombos = (await combos.SellableAsync()).ToArray();
        var policy = await settings.GetVatPolicyAsync();
        var vat = policy.Rate;
        var features = await settings.GetFeatureToggleSettingsAsync();
        var loyalty = await settings.GetLoyaltyPolicyAsync();
        var vatMode = policy.Mode;
        var vatRevision = policy.Revision;
        var revision = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
            new { sellable, activeCategories, groups, productAssignments, sellableCombos, vat, vatMode, vatRevision, features, loyalty },
            RevisionJson))));
        return new LanSalesCatalogSnapshot(sellable, activeCategories, groups, productAssignments, sellableCombos,
            vat, features, loyalty, revision, vatMode, vatRevision);
    }
}
