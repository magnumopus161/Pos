using System.Collections.Immutable;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public sealed partial record SettingsShiftRow(
    string Id,
    WorkShift Shift,
    string Code,
    string Name,
    string Start,
    string End,
    bool Active,
    int SortOrder,
    string Note,
    string BusinessDatePolicy,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? UpdatedAt,
    bool CanMoveUp,
    bool CanMoveDown,
    string StatusText,
    string PolicyText);

[ReactiveBindable]
public sealed partial class SettingsModel
{
    public const int SectionGeneral = 0;
    public const int SectionPayment = 1;
    public const int SectionPrintInvoice = 2;
    public const int SectionShiftsLoyalty = 3;
    public const int SectionFeatures = 4;

    private const string QrProvider = "PayOS";
    private const string EInvoiceClientIdReference = "XINVOICE_APP_ID";
    private const string EInvoiceSecretReference = "XINVOICE_APP_SECRET";

    private readonly ISettingsStore _settings;
    private readonly ICashDrawer _cashDrawer;
    private readonly IPosSession _auth;
    private readonly NavigationCoordinator _nav;
    private readonly IReceiptPrinter _printer;
    private readonly IEInvoiceProvider _einvoiceProvider;
    private readonly IProtectedCredentialStore _credentials;
    private readonly IPaymentConfigurationService _paymentConfig;
    private readonly Cart _cart;
    private readonly IServiceProvider _services;
    private readonly ILanServerInfo _lanServer;

    private VatPricingMode _savedVatMode = VatPricingMode.TaxExclusive;
    private LabelPrinterSettings _labelProfile = new();
    private string _invoiceClientIdReference = EInvoiceClientIdReference;
    private string _invoiceSecretReference = EInvoiceSecretReference;
    private string _invoiceVerifiedFingerprint = string.Empty;
    private string? _editingShiftId;
    private readonly List<SettingsShiftRow> _rawShiftRows = [];

    public SettingsModel(
        ISettingsStore settings,
        ICashDrawer cashDrawer,
        IPosSession auth,
        NavigationCoordinator nav,
        IReceiptPrinter printer,
        IEInvoiceProvider einvoiceProvider,
        IProtectedCredentialStore credentials,
        IPaymentConfigurationService paymentConfig,
        Cart cart,
        ILanServerInfo lanServer,
        IServiceProvider services)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _cashDrawer = cashDrawer ?? throw new ArgumentNullException(nameof(cashDrawer));
        _auth = auth ?? throw new ArgumentNullException(nameof(auth));
        _nav = nav ?? throw new ArgumentNullException(nameof(nav));
        _printer = printer ?? throw new ArgumentNullException(nameof(printer));
        _einvoiceProvider = einvoiceProvider ?? throw new ArgumentNullException(nameof(einvoiceProvider));
        _credentials = credentials ?? throw new ArgumentNullException(nameof(credentials));
        _paymentConfig = paymentConfig ?? throw new ArgumentNullException(nameof(paymentConfig));
        _cart = cart ?? throw new ArgumentNullException(nameof(cart));
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _lanServer = lanServer ?? throw new ArgumentNullException(nameof(lanServer));
    }

    public IState<bool> IsBusy => State<bool>.Value(this, () => false);
    public IState<int> SelectedSection => State<int>.Value(this, () => SectionGeneral);

    // Local store identity
    public IState<string> LocalOrganizationName => State<string>.Value(this, () => string.Empty);
    public IState<string> LocalOrganizationId => State<string>.Value(this, () => string.Empty);
    public IState<string> LocalLicenseId => State<string>.Value(this, () => string.Empty);
    public IState<string> LocalStoreName => State<string>.Value(this, () => string.Empty);
    public IState<string> LocalStoreCode => State<string>.Value(this, () => string.Empty);
    public IState<string> LocalStoreId => State<string>.Value(this, () => string.Empty);
    public IState<string> LocalDeviceName => State<string>.Value(this, () => string.Empty);
    public IState<string> LocalDeviceId => State<string>.Value(this, () => string.Empty);
    public IState<string> LocalStoreStatusLabel => State<string>.Value(this, () => "Chưa đặt chi nhánh");
    public IState<string> LocalStoreMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> LocalStoreError => State<bool>.Value(this, () => false);

    // VAT policy
    public IState<string> VatPercentInput => State<string>.Value(this, () => "8");
    public IState<int> VatModeIndex => State<int>.Value(this, () => 0); // 0 = TaxExclusive, 1 = TaxInclusive
    public IState<bool> VatModeChangePending => State<bool>.Value(this, () => false);
    public IState<string> VatExampleText => State<string>.Value(this, () => string.Empty);
    public IState<string> VatMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> VatError => State<bool>.Value(this, () => false);

    // Payments & Cash drawer
    public IState<bool> CashEnabled => State<bool>.Value(this, () => true);
    public IState<bool> QrEnabled => State<bool>.Value(this, () => true);
    public IState<bool> CardEnabled => State<bool>.Value(this, () => true);
    public IState<bool> SplitEnabled => State<bool>.Value(this, () => true);
    public IState<bool> AutoOpenCashDrawer => State<bool>.Value(this, () => false);
    public IState<bool> CashDrawerFeatureEnabled => State<bool>.Value(this, () => CashDrawerFeature.Enabled);
    public IState<string> EdcModeInput => State<string>.Value(this, () => nameof(EdcMode.Independent));
    public IState<string> ProviderApiBaseUrl => State<string>.Value(this, () => "https://api-merchant.payos.vn");
    public IState<string> ProviderBankAccountId => State<string>.Value(this, () => string.Empty);
    public IState<string> PayOsApiKeyInput => State<string>.Value(this, () => string.Empty);
    public IState<string> PayOsChecksumKeyInput => State<string>.Value(this, () => string.Empty);
    public IState<string> PaymentAdminPasswordInput => State<string>.Value(this, () => string.Empty);
    public IState<bool> PayOsCredentialsConfigured => State<bool>.Value(this, () => false);
    public IState<string> PayOsApiKeyError => State<string>.Value(this, () => string.Empty);
    public IState<string> PayOsChecksumKeyError => State<string>.Value(this, () => string.Empty);
    public IState<string> PaymentAdminPasswordError => State<string>.Value(this, () => string.Empty);
    public IState<string> PaymentMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> PaymentError => State<bool>.Value(this, () => false);

    // Receipt, Label & E-Invoice
    public IState<string> SellerName => State<string>.Value(this, () => SellerSnapshot.Default.DisplayName);
    public IState<string> SellerTaxCode => State<string>.Value(this, () => string.Empty);
    public IState<string> SellerAddress => State<string>.Value(this, () => string.Empty);
    public IState<string> PaperWidth => State<string>.Value(this, () => "80");
    public IState<string> ReceiptAdapter => State<string>.Value(this, () => nameof(PrinterAdapterType.FilePreview));
    public IState<string> ReceiptDeviceName => State<string>.Value(this, () => "File preview");
    public IState<string> ReceiptHost => State<string>.Value(this, () => string.Empty);
    public IState<string> ReceiptPort => State<string>.Value(this, () => "9100");
    public IState<string> ReceiptTimeout => State<string>.Value(this, () => "5");
    public IState<bool> AutoPrint => State<bool>.Value(this, () => true);
    public IState<string> DetectedPrintersSummary => State<string>.Value(this, () => string.Empty);
    public IState<bool> HasSuggestedPrinter => State<bool>.Value(this, () => false);
    public IState<string> SuggestedPrinterButtonText => State<string>.Value(this, () => string.Empty);
    private string? _suggestedPrinterQueue;

    public IState<bool> LabelEnabled => State<bool>.Value(this, () => false);
    public IState<string> LabelCopies => State<string>.Value(this, () => "1");
    public IState<string> LabelDeviceName => State<string>.Value(this, () => "File preview");
    public IState<string> LabelTransport => State<string>.Value(this, () => "FilePreview");
    public IState<string> LabelHost => State<string>.Value(this, () => string.Empty);
    public IState<string> LabelPort => State<string>.Value(this, () => "9100");
    public IState<string> LabelWidthMm => State<string>.Value(this, () => "60");
    public IState<string> LabelHeightMm => State<string>.Value(this, () => "80");

    public IState<string> InvoiceMode => State<string>.Value(this, () => nameof(EInvoiceMode.Disabled));
    public IState<string> InvoiceProvider => State<string>.Value(this, () => "Sandbox");
    public IState<string> InvoiceApiBaseUrl => State<string>.Value(this, () => "https://openapi.casso.vn/xinvoice/v1");
    public IState<string> InvoiceProviderAccountId => State<string>.Value(this, () => string.Empty);
    public IState<string> InvoiceTemplateCode => State<string>.Value(this, () => string.Empty);
    public IState<string> InvoiceSerial => State<string>.Value(this, () => string.Empty);
    public IState<bool> InvoiceCredentialsConfigured => State<bool>.Value(this, () => false);
    public IState<bool> SandboxHealthy => State<bool>.Value(this, () => false);
    public IState<string> InvoiceClientIdInput => State<string>.Value(this, () => string.Empty);
    public IState<string> InvoiceClientSecretInput => State<string>.Value(this, () => string.Empty);
    public IState<string> ReceiptMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> ReceiptError => State<bool>.Value(this, () => false);
    public IState<string> LabelMessage => State<string>.Value(this, () => string.Empty);

    // Loyalty Policy
    public IState<string> LoyaltyEarnBasisInput => State<string>.Value(this, () => nameof(LoyaltyEarnBasis.NetSpend));
    public IState<string> LoyaltyEarnRateInput => State<string>.Value(this, () => "0.01");
    public IState<string> LoyaltyItemPointsInput => State<string>.Value(this, () => "1");
    public IState<string> LoyaltyTierPeriodDaysInput => State<string>.Value(this, () => "365");
    public IState<string> LoyaltyVndPerPointInput => State<string>.Value(this, () => "1000");
    public IState<string> LoyaltyMinPointsInput => State<string>.Value(this, () => "1");
    public IState<string> LoyaltyStepPointsInput => State<string>.Value(this, () => "1");
    public IState<string> LoyaltyMaxPointsInput => State<string>.Value(this, () => "0");
    public IState<string> LoyaltyMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> LoyaltyError => State<bool>.Value(this, () => false);

    // Work Shifts
    [Value] public IState<IImmutableList<SettingsShiftRow>> ShiftRows => State.Value(this, () => (IImmutableList<SettingsShiftRow>)ImmutableList<SettingsShiftRow>.Empty);
    public IState<bool> IsShiftEditorOpen => State<bool>.Value(this, () => false);
    public IState<string> ShiftEditorCode => State<string>.Value(this, () => string.Empty);
    public IState<string> ShiftEditorName => State<string>.Value(this, () => string.Empty);
    public IState<string> ShiftEditorStart => State<string>.Value(this, () => "08:00");
    public IState<string> ShiftEditorEnd => State<string>.Value(this, () => "16:00");
    public IState<bool> ShiftEditorActive => State<bool>.Value(this, () => true);
    public IState<string> ShiftEditorBusinessDatePolicy => State<string>.Value(this, () => nameof(WorkShiftBusinessDatePolicy.ShiftStartDate));
    public IState<string> ShiftEditorNote => State<string>.Value(this, () => string.Empty);
    public IState<string> ShiftMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> ShiftError => State<bool>.Value(this, () => false);

    // Feature Toggles
    public IState<bool> FeatureInventory => State<bool>.Value(this, () => false);
    public IState<bool> FeatureRecipe => State<bool>.Value(this, () => false);
    public IState<bool> FeaturePurchasing => State<bool>.Value(this, () => false);
    public IState<bool> FeatureStockAlerts => State<bool>.Value(this, () => false);
    public IState<bool> FeatureHardBlock => State<bool>.Value(this, () => false);
    public IState<bool> FeatureAllowNegative => State<bool>.Value(this, () => false);
    public IState<bool> FeatureCustomers => State<bool>.Value(this, () => true);
    public IState<bool> FeatureReservations => State<bool>.Value(this, () => true);
    public IState<bool> FeatureSelfOrder => State<bool>.Value(this, () => true);
    public IState<bool> FeatureOnlineOrders => State<bool>.Value(this, () => true);
    public IState<bool> FeatureReports => State<bool>.Value(this, () => true);
    public IState<bool> FeatureCashLedger => State<bool>.Value(this, () => true);
    public IState<bool> FeatureShifts => State<bool>.Value(this, () => true);
    public IState<bool> FeatureWorkforce => State<bool>.Value(this, () => true);
    public IState<bool> FeatureFinancialCorrections => State<bool>.Value(this, () => true);
    public IState<bool> FeaturePaymentReconciliation => State<bool>.Value(this, () => true);
    public IState<bool> FeatureEInvoices => State<bool>.Value(this, () => true);
    public IState<bool> FeaturePromotions => State<bool>.Value(this, () => true);
    public IState<bool> FeaturePricing => State<bool>.Value(this, () => true);
    public IState<bool> FeatureDining => State<bool>.Value(this, () => true);
    public IState<bool> FeatureBranchReports => State<bool>.Value(this, () => true);
    public IState<bool> FeatureHardwareSupport => State<bool>.Value(this, () => true);
    public IState<bool> FeatureDataProtection => State<bool>.Value(this, () => true);
    public IState<bool> FeatureDataOnboarding => State<bool>.Value(this, () => true);
    public IState<bool> FeatureSupport => State<bool>.Value(this, () => true);
    public IState<string> FeatureMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> FeatureError => State<bool>.Value(this, () => false);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        if (await IsBusy) return;
        await IsBusy.SetAsync(true, ct);
        try
        {
            await CashDrawerFeatureEnabled.SetAsync(CashDrawerFeature.Enabled, ct);

            try
            {
                var vatPolicy = await _settings.GetVatPolicyAsync().ConfigureAwait(false);
                await VatPercentInput.UpdateAsync(_ => Vat.ToPercentage(vatPolicy.Rate).ToString("0.##", CultureInfo.GetCultureInfo("vi-VN")), ct);
                _savedVatMode = vatPolicy.Mode;
                await VatModeIndex.SetAsync(vatPolicy.Mode == VatPricingMode.TaxInclusive ? 1 : 0, ct);
            }
            catch (InvalidDataException)
            {
                await VatError.SetAsync(true, ct);
                await VatMessage.UpdateAsync(_ => "Chính sách VAT đã lưu bị hỏng. Nhập lại mức VAT và cách tính rồi bấm Lưu VAT để khôi phục.", ct);
            }
            await UpdateVatExampleAsync(ct);

            var payments = await _settings.GetPaymentSettingsAsync().ConfigureAwait(false);
            await CashEnabled.SetAsync(payments.CashEnabled, ct);
            await QrEnabled.SetAsync(payments.QrEnabled, ct);
            await CardEnabled.SetAsync(payments.CardEnabled, ct);
            await SplitEnabled.SetAsync(payments.SplitCashQrEnabled, ct);
            await AutoOpenCashDrawer.SetAsync(payments.AutoOpenCashDrawer, ct);
            await ProviderApiBaseUrl.UpdateAsync(_ => payments.ProviderApiBaseUrl, ct);
            await ProviderBankAccountId.UpdateAsync(_ => payments.ProviderBankAccountId, ct);
            await EdcModeInput.UpdateAsync(_ => payments.CardMode.ToString(), ct);
            try { await PayOsCredentialsConfigured.SetAsync(await _paymentConfig.PayOsCredentialsConfiguredAsync().ConfigureAwait(false), ct); }
            catch { await PayOsCredentialsConfigured.SetAsync(false, ct); }

            var ri = await _settings.GetReceiptInvoiceSettingsAsync().ConfigureAwait(false);
            await SellerName.UpdateAsync(_ => ri.Seller.DisplayName, ct);
            await SellerTaxCode.UpdateAsync(_ => ri.Seller.TaxCode, ct);
            await SellerAddress.UpdateAsync(_ => ri.Seller.Address, ct);
            await PaperWidth.UpdateAsync(_ => ri.Printer.PaperWidth <= Receipt.Width58 ? "58" : "80", ct);
            await ReceiptAdapter.UpdateAsync(_ => ri.Printer.AdapterType.ToString(), ct);
            await ReceiptDeviceName.UpdateAsync(_ => ri.Printer.DeviceName, ct);
            await ReceiptHost.UpdateAsync(_ => ri.Printer.Host, ct);
            await ReceiptPort.UpdateAsync(_ => ri.Printer.Port.ToString(CultureInfo.InvariantCulture), ct);
            await ReceiptTimeout.UpdateAsync(_ => ri.Printer.TimeoutSeconds.ToString(CultureInfo.InvariantCulture), ct);
            await AutoPrint.SetAsync(ri.Printer.AutoPrint, ct);
            await RefreshDetectedPrintersAsync(ct);

            var legacyInvoice = ri.Invoice.Provider == "SePay";
            await InvoiceProvider.UpdateAsync(_ => legacyInvoice ? "Xinvoice" : ri.Invoice.Provider, ct);
            await InvoiceMode.UpdateAsync(_ => legacyInvoice ? nameof(EInvoiceMode.Disabled) : ri.Invoice.Mode.ToString(), ct);
            await InvoiceApiBaseUrl.UpdateAsync(_ => legacyInvoice ? "https://openapi.casso.vn/xinvoice/v1" : ri.Invoice.ApiBaseUrl, ct);
            _invoiceClientIdReference = legacyInvoice || string.IsNullOrWhiteSpace(ri.Invoice.ClientIdReference) ? EInvoiceClientIdReference : ri.Invoice.ClientIdReference;
            _invoiceSecretReference = legacyInvoice || string.IsNullOrWhiteSpace(ri.Invoice.SecretReference) ? EInvoiceSecretReference : ri.Invoice.SecretReference;
            await InvoiceCredentialsConfigured.SetAsync(AreEInvoiceCredentialsConfigured(), ct);
            await InvoiceProviderAccountId.UpdateAsync(_ => ri.Invoice.ProviderAccountId, ct);
            await InvoiceTemplateCode.UpdateAsync(_ => ri.Invoice.TemplateCode, ct);
            await InvoiceSerial.UpdateAsync(_ => ri.Invoice.Serial, ct);
            _invoiceVerifiedFingerprint = legacyInvoice ? string.Empty : ri.Invoice.VerifiedConfigurationFingerprint;
            await SandboxHealthy.SetAsync(!legacyInvoice && ri.Invoice.SandboxHealthy, ct);

            _labelProfile = await _settings.GetLabelPrinterSettingsAsync().ConfigureAwait(false);
            await LabelEnabled.SetAsync(_labelProfile.Enabled, ct);
            await LabelCopies.UpdateAsync(_ => _labelProfile.Copies.ToString(CultureInfo.InvariantCulture), ct);
            await LabelDeviceName.UpdateAsync(_ => _labelProfile.DeviceName, ct);
            await LabelTransport.UpdateAsync(_ => _labelProfile.Transport.ToString(), ct);
            await LabelHost.UpdateAsync(_ => _labelProfile.Host, ct);
            await LabelPort.UpdateAsync(_ => _labelProfile.Port.ToString(CultureInfo.InvariantCulture), ct);
            await LabelWidthMm.UpdateAsync(_ => _labelProfile.WidthMm.ToString(CultureInfo.InvariantCulture), ct);
            await LabelHeightMm.UpdateAsync(_ => _labelProfile.HeightMm.ToString(CultureInfo.InvariantCulture), ct);

            await ApplyIdentityToStateAsync(await _settings.GetLocalStoreIdentityAsync().ConfigureAwait(false), ct);
            await ApplyLoyaltyPolicyToStateAsync(await _settings.GetLoyaltyPolicyAsync().ConfigureAwait(false), ct);
            await ApplyFeatureTogglesToStateAsync(await _settings.GetFeatureToggleSettingsAsync().ConfigureAwait(false), ct);
            await ApplyShiftTemplatesToStateAsync(await _settings.GetWorkShiftTemplatesAsync().ConfigureAwait(false), ct);
        }
        finally
        {
            await IsBusy.SetAsync(false, ct);
        }
    }

    public async ValueTask SelectSectionAsync(int section, CancellationToken ct = default)
        => await SelectedSection.SetAsync(Math.Clamp(section, SectionGeneral, SectionFeatures), ct);

    // Local identity
    public async ValueTask SaveLocalStoreIdentityAsync(CancellationToken ct = default)
    {
        await LocalStoreMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var identity = new LocalStoreIdentity(
                OrganizationId: await LocalOrganizationId ?? string.Empty,
                OrganizationName: await LocalOrganizationName ?? string.Empty,
                StoreId: await LocalStoreId ?? string.Empty,
                StoreCode: await LocalStoreCode ?? string.Empty,
                StoreName: await LocalStoreName ?? string.Empty,
                DeviceId: await LocalDeviceId ?? string.Empty,
                DeviceName: await LocalDeviceName ?? string.Empty,
                LicenseId: await LocalLicenseId ?? string.Empty).Validate();

            await _settings.SetLocalStoreIdentityAsync(identity).ConfigureAwait(false);
            await ApplyIdentityToStateAsync(identity, ct);
            if (!string.IsNullOrWhiteSpace(identity.StoreName))
            {
                var currentSeller = (await SellerName ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(currentSeller)
                    || string.Equals(currentSeller, "Beans & Bills", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(currentSeller, SellerSnapshot.Default.DisplayName, StringComparison.Ordinal))
                {
                    await SellerName.UpdateAsync(_ => identity.StoreName, ct);
                }
            }
            await LocalStoreError.SetAsync(false, ct);
            await LocalStoreMessage.UpdateAsync(_ => "Đã lưu định danh local. Backup mới sẽ kèm thông tin chi nhánh/thiết bị này.", ct);
        }
        catch (Exception ex)
        {
            await LocalStoreError.SetAsync(true, ct);
            await LocalStoreMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task ApplyIdentityToStateAsync(LocalStoreIdentity identity, CancellationToken ct)
    {
        var n = identity.Validate();
        await LocalOrganizationId.UpdateAsync(_ => n.OrganizationId, ct);
        await LocalOrganizationName.UpdateAsync(_ => n.OrganizationName, ct);
        await LocalStoreId.UpdateAsync(_ => n.StoreId, ct);
        await LocalStoreCode.UpdateAsync(_ => n.StoreCode, ct);
        await LocalStoreName.UpdateAsync(_ => n.StoreName, ct);
        await LocalDeviceId.UpdateAsync(_ => n.DeviceId, ct);
        await LocalDeviceName.UpdateAsync(_ => n.DeviceName, ct);
        await LocalLicenseId.UpdateAsync(_ => n.LicenseId, ct);
        var label = string.IsNullOrWhiteSpace(n.StoreName) ? "Chưa đặt chi nhánh" : $"{n.StoreCode} · {n.StoreName}".Trim(' ', '·');
        await LocalStoreStatusLabel.UpdateAsync(_ => label, ct);
    }

    // VAT policy
    public async ValueTask SaveLoyaltyPolicyAsync(CancellationToken ct = default)
    {
        await LoyaltyMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            if (!decimal.TryParse(await LoyaltyEarnRateInput, NumberStyles.Any, CultureInfo.InvariantCulture, out var earn)
                || !decimal.TryParse(await LoyaltyVndPerPointInput, NumberStyles.Any, CultureInfo.InvariantCulture, out var vndPerPt)
                || !int.TryParse(await LoyaltyMinPointsInput, CultureInfo.InvariantCulture, out var minPts)
                || !int.TryParse(await LoyaltyStepPointsInput, CultureInfo.InvariantCulture, out var stepPts)
                || !int.TryParse(await LoyaltyMaxPointsInput, CultureInfo.InvariantCulture, out var maxPts)
                || !int.TryParse(await LoyaltyItemPointsInput, CultureInfo.InvariantCulture, out var itemPts)
                || !int.TryParse(await LoyaltyTierPeriodDaysInput, CultureInfo.InvariantCulture, out var periodDays)
                || !Enum.TryParse<LoyaltyEarnBasis>(await LoyaltyEarnBasisInput, out var basis))
                throw new InvalidOperationException("Thông số loyalty không hợp lệ.");

            var policy = new LoyaltyPolicy(earn, vndPerPt, minPts, stepPts, maxPts, basis, itemPts, periodDays).Validate();
            await _settings.SetLoyaltyPolicyAsync(policy).ConfigureAwait(false);
            await ApplyLoyaltyPolicyToStateAsync(policy, ct);
            await LoyaltyError.SetAsync(false, ct);
            await LoyaltyMessage.UpdateAsync(_ => "Đã lưu cấu hình loyalty.", ct);
        }
        catch (Exception ex)
        {
            await LoyaltyError.SetAsync(true, ct);
            await LoyaltyMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task ApplyLoyaltyPolicyToStateAsync(LoyaltyPolicy policy, CancellationToken ct)
    {
        await LoyaltyEarnBasisInput.UpdateAsync(_ => policy.EarnBasis.ToString(), ct);
        await LoyaltyEarnRateInput.UpdateAsync(_ => policy.EarnPointPerVnd.ToString("0.####", CultureInfo.InvariantCulture), ct);
        await LoyaltyItemPointsInput.UpdateAsync(_ => policy.EarnPointsPerItem.ToString(CultureInfo.InvariantCulture), ct);
        await LoyaltyTierPeriodDaysInput.UpdateAsync(_ => policy.TierPeriodDays.ToString(CultureInfo.InvariantCulture), ct);
        await LoyaltyVndPerPointInput.UpdateAsync(_ => policy.RedemptionVndPerPoint.ToString("0.##", CultureInfo.InvariantCulture), ct);
        await LoyaltyMinPointsInput.UpdateAsync(_ => policy.MinimumRedemptionPoints.ToString(CultureInfo.InvariantCulture), ct);
        await LoyaltyStepPointsInput.UpdateAsync(_ => policy.RedemptionStepPoints.ToString(CultureInfo.InvariantCulture), ct);
        await LoyaltyMaxPointsInput.UpdateAsync(_ => policy.MaximumRedemptionPoints.ToString(CultureInfo.InvariantCulture), ct);
    }

    // Work Shifts
    public async ValueTask SaveFeatureTogglesAsync(CancellationToken ct = default)
    {
        await FeatureMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var settings = new FeatureToggleSettings(
                InventoryEnabled: await FeatureInventory,
                RecipeEnabled: await FeatureRecipe,
                PurchasingEnabled: await FeaturePurchasing,
                StockAlertsEnabled: await FeatureStockAlerts,
                HardBlockOutOfStock: await FeatureHardBlock,
                AllowNegativeStock: await FeatureAllowNegative,
                CustomersEnabled: await FeatureCustomers,
                ReservationsEnabled: await FeatureReservations,
                SelfOrderEnabled: await FeatureSelfOrder,
                OnlineOrdersEnabled: await FeatureOnlineOrders,
                ReportsEnabled: await FeatureReports,
                CashLedgerEnabled: await FeatureCashLedger,
                ShiftsEnabled: await FeatureShifts,
                WorkforceEnabled: await FeatureWorkforce,
                FinancialCorrectionsEnabled: await FeatureFinancialCorrections,
                PaymentReconciliationEnabled: await FeaturePaymentReconciliation,
                EInvoicesEnabled: await FeatureEInvoices,
                PromotionsEnabled: await FeaturePromotions,
                PricingEnabled: await FeaturePricing,
                DiningEnabled: await FeatureDining,
                BranchReportsEnabled: await FeatureBranchReports,
                HardwareSupportEnabled: await FeatureHardwareSupport,
                DataProtectionEnabled: await FeatureDataProtection,
                DataOnboardingEnabled: await FeatureDataOnboarding,
                SupportEnabled: await FeatureSupport).Validate();

            await _settings.SetFeatureToggleSettingsAsync(settings).ConfigureAwait(false);
            await ApplyFeatureTogglesToStateAsync(settings, ct);
            await _auth.RefreshAsync().ConfigureAwait(false);
            _nav.NotifyDestinationsChanged();
            await FeatureError.SetAsync(false, ct);
            await FeatureMessage.UpdateAsync(_ => "Đã lưu tính năng tùy chọn.", ct);
        }
        catch (Exception ex)
        {
            await FeatureError.SetAsync(true, ct);
            await FeatureMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task ApplyFeatureTogglesToStateAsync(FeatureToggleSettings s, CancellationToken ct)
    {
        await FeatureCustomers.SetAsync(s.CustomersEnabled, ct);
        await FeatureInventory.SetAsync(s.InventoryEnabled, ct);
        await FeatureRecipe.SetAsync(s.RecipeEnabled, ct);
        await FeaturePurchasing.SetAsync(s.PurchasingEnabled, ct);
        await FeatureStockAlerts.SetAsync(s.StockAlertsEnabled, ct);
        await FeatureHardBlock.SetAsync(s.HardBlockOutOfStock, ct);
        await FeatureAllowNegative.SetAsync(s.AllowNegativeStock, ct);
        await FeatureReservations.SetAsync(s.ReservationsEnabled, ct);
        await FeatureSelfOrder.SetAsync(s.SelfOrderEnabled, ct);
        await FeatureOnlineOrders.SetAsync(s.OnlineOrdersEnabled, ct);
        await FeatureReports.SetAsync(s.ReportsEnabled, ct);
        await FeatureCashLedger.SetAsync(s.CashLedgerEnabled, ct);
        await FeatureShifts.SetAsync(s.ShiftsEnabled, ct);
        await FeatureWorkforce.SetAsync(s.WorkforceEnabled, ct);
        await FeatureFinancialCorrections.SetAsync(s.FinancialCorrectionsEnabled, ct);
        await FeaturePaymentReconciliation.SetAsync(s.PaymentReconciliationEnabled, ct);
        await FeatureEInvoices.SetAsync(s.EInvoicesEnabled, ct);
        await FeaturePromotions.SetAsync(s.PromotionsEnabled, ct);
        await FeaturePricing.SetAsync(s.PricingEnabled, ct);
        await FeatureDining.SetAsync(s.DiningEnabled, ct);
        await FeatureBranchReports.SetAsync(s.BranchReportsEnabled, ct);
        await FeatureHardwareSupport.SetAsync(s.HardwareSupportEnabled, ct);
        await FeatureDataProtection.SetAsync(s.DataProtectionEnabled, ct);
        await FeatureDataOnboarding.SetAsync(s.DataOnboardingEnabled, ct);
        await FeatureSupport.SetAsync(s.SupportEnabled, ct);
    }
}
