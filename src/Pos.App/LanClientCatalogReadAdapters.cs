using Pos.Core;

namespace Pos.App;

/// <summary>
/// Pinned-server catalogue source for the shared sales UI. The same OrderScreen that reads local
/// stores on Server reads these adapters on Client. Data is a short-lived redacted display projection:
/// prices shown here are never proof, and every mutation is rejected so the Client cannot become a
/// local catalogue authority. A transport/authorization failure throws instead of presenting an
/// empty catalogue as if the shop had no products.
/// </summary>
internal sealed class LanClientSalesCatalogSource(ILanBusinessClient client)
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<LanSalesCatalogSnapshot> GetAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Reauthorize every read. A singleton cache cannot survive logout/account switches
            // safely unless it is bound to an authoritative session generation and invalidated.
            return await client.SalesCatalogAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("Không thể tải thực đơn từ máy chủ. Kiểm tra kết nối và đăng nhập lại.");
        }
        finally { _gate.Release(); }
    }
}

internal static class LanClientReadOnly
{
    public static Task Rejected(string area) => Task.FromException(
        new NotSupportedException($"Client không được sửa {area} cục bộ; thao tác phải do máy chủ thực hiện."));
}

internal sealed class LanClientProductStore(LanClientSalesCatalogSource catalog) : IProductStore
{
    public async Task<IReadOnlyList<Product>> AllAsync() => (await catalog.GetAsync().ConfigureAwait(false)).Products;
    public Task<IReadOnlyList<Product>> SellableAsync() => AllAsync();
    public Task SaveAsync(Product product) => LanClientReadOnly.Rejected("thực đơn");
    public Task ArchiveAsync(string id) => LanClientReadOnly.Rejected("thực đơn");
    public Task DeleteAsync(string id) => LanClientReadOnly.Rejected("thực đơn");
}

internal sealed class LanClientCategoryStore(LanClientSalesCatalogSource catalog) : ICategoryStore
{
    public async Task<IReadOnlyList<Category>> AllAsync() => (await catalog.GetAsync().ConfigureAwait(false)).Categories;
    public Task SaveAsync(Category category) => LanClientReadOnly.Rejected("danh mục");
    public Task ArchiveAsync(string id) => LanClientReadOnly.Rejected("danh mục");
    public Task DeleteAsync(string id) => LanClientReadOnly.Rejected("danh mục");
}

internal sealed class LanClientOptionGroupStore(LanClientSalesCatalogSource catalog) : IOptionGroupStore
{
    public async Task<IReadOnlyList<MenuOptionGroup>> AllAsync() => (await catalog.GetAsync().ConfigureAwait(false)).OptionGroups;
    public Task SaveAsync(MenuOptionGroup group) => LanClientReadOnly.Rejected("nhóm tùy chọn");
    public Task ArchiveAsync(string id) => LanClientReadOnly.Rejected("nhóm tùy chọn");
    public Task DeleteAsync(string id) => LanClientReadOnly.Rejected("nhóm tùy chọn");
}

internal sealed class LanClientProductOptionAssignmentStore(LanClientSalesCatalogSource catalog) : IProductOptionAssignmentStore
{
    public async Task<IReadOnlyList<ProductOptionAssignment>> AllAsync() =>
        (await catalog.GetAsync().ConfigureAwait(false)).OptionAssignments;

    public async Task<IReadOnlyList<ProductOptionAssignment>> ByProductAsync(string productId) =>
        (await AllAsync().ConfigureAwait(false)).Where(item => item.ProductId == productId).OrderBy(item => item.SortOrder).ToArray();

    public Task SaveForProductAsync(string productId, IReadOnlyList<ProductOptionAssignment> assignments) =>
        LanClientReadOnly.Rejected("gán tùy chọn");
}

internal sealed class LanClientComboStore(LanClientSalesCatalogSource catalog) : IComboStore
{
    public async Task<IReadOnlyList<ComboProduct>> AllAsync() => (await catalog.GetAsync().ConfigureAwait(false)).Combos;
    public Task<IReadOnlyList<ComboProduct>> SellableAsync() => AllAsync();
    public Task SaveAsync(ComboProduct combo) => LanClientReadOnly.Rejected("combo");
    public Task ArchiveAsync(string id) => LanClientReadOnly.Rejected("combo");
    public Task DeleteAsync(string id) => LanClientReadOnly.Rejected("combo");
}

/// <summary>
/// Operational read-only settings projection (VAT, feature switches, loyalty policy). Payment/provider,
/// printer, identity, LAN-host and secret settings intentionally keep their fail-closed defaults and
/// every setter is rejected.
/// </summary>
internal sealed class LanClientOperationalSettingsStore(LanClientSalesCatalogSource catalog) : ISettingsStore
{
    public async Task<decimal> GetVatRateAsync() => (await catalog.GetAsync().ConfigureAwait(false)).VatRate;
    // The Client reads the Server's whole VAT policy (rate + mode + revision) and can never override it.
    public async Task<VatPolicy> GetVatPolicyAsync() => (await catalog.GetAsync().ConfigureAwait(false)).VatPolicy.Validate();
    public Task<VatPolicy> SetVatPolicyAsync(decimal rate, VatPricingMode mode) =>
        Task.FromException<VatPolicy>(new UnauthorizedAccessException("Cài đặt thuộc máy chủ."));
    public async Task<FeatureToggleSettings> GetFeatureToggleSettingsAsync() =>
        (await catalog.GetAsync().ConfigureAwait(false)).FeatureToggles;
    public async Task<LoyaltyPolicy> GetLoyaltyPolicyAsync() =>
        (await catalog.GetAsync().ConfigureAwait(false)).LoyaltyPolicy;

    public Task<PaymentSettings> GetPaymentSettingsAsync() => Unsupported<PaymentSettings>();
    public Task<ReceiptInvoiceSettings> GetReceiptInvoiceSettingsAsync() => Unsupported<ReceiptInvoiceSettings>();
    public Task<LabelPrinterSettings> GetLabelPrinterSettingsAsync() => Unsupported<LabelPrinterSettings>();
    public Task<SelfOrderLanSettings> GetSelfOrderLanSettingsAsync() => Unsupported<SelfOrderLanSettings>();
    public Task<CloudSyncSettings> GetCloudSyncSettingsAsync() => Unsupported<CloudSyncSettings>();
    public Task<LocalStoreIdentity> GetLocalStoreIdentityAsync() => Unsupported<LocalStoreIdentity>();
    public Task<IReadOnlyList<WorkShiftTemplate>> GetWorkShiftTemplatesAsync() => Unsupported<IReadOnlyList<WorkShiftTemplate>>();
    private static Task<T> Unsupported<T>() => Task.FromException<T>(new NotSupportedException(
        "Chưa có hợp đồng cài đặt tương ứng từ máy chủ; không sử dụng giá trị mặc định cục bộ."));

    public Task SetVatRateAsync(decimal rate) => throw new UnauthorizedAccessException("Cài đặt thuộc máy chủ.");
    public Task SetFeatureToggleSettingsAsync(FeatureToggleSettings settings) =>
        throw new UnauthorizedAccessException("Cài đặt thuộc máy chủ.");
    public Task SetLoyaltyPolicyAsync(LoyaltyPolicy policy) =>
        throw new UnauthorizedAccessException("Cài đặt thuộc máy chủ.");
    // Override every default interface setter: ISettingsStore defaults return CompletedTask,
    // which would falsely claim a remote mutation succeeded when no command was sent.
    public Task SetPaymentSettingsAsync(PaymentSettings settings) => LanClientReadOnly.Rejected("thanh toán");
    public Task SetReceiptInvoiceSettingsAsync(ReceiptInvoiceSettings settings) => LanClientReadOnly.Rejected("hóa đơn");
    public Task SetLabelPrinterSettingsAsync(LabelPrinterSettings settings) => LanClientReadOnly.Rejected("máy in tem");
    public Task SetSelfOrderLanSettingsAsync(SelfOrderLanSettings settings) => LanClientReadOnly.Rejected("LAN host");
    public Task SetCloudSyncSettingsAsync(CloudSyncSettings settings) => LanClientReadOnly.Rejected("đồng bộ");
    public Task SetLocalStoreIdentityAsync(LocalStoreIdentity identity) => LanClientReadOnly.Rejected("cửa hàng");
    public Task SetWorkShiftTemplatesAsync(IReadOnlyList<WorkShiftTemplate> templates) => LanClientReadOnly.Rejected("ca làm");
}
