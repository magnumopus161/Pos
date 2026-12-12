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
    public async ValueTask UpdateVatModeAsync(int modeIndex, CancellationToken ct = default)
    {
        await VatModeIndex.SetAsync(modeIndex == 1 ? 1 : 0, ct);
        await VatModeChangePending.SetAsync(false, ct);
        await UpdateVatExampleAsync(ct);
    }

    public async ValueTask UpdateVatExampleAsync(CancellationToken ct = default)
    {
        var percentText = await VatPercentInput ?? string.Empty;
        var mode = (await VatModeIndex) == 1 ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive;
        var rate = TryParseVatPercent(percentText, out var pct, out _) ? pct / 100m : 0.10m;
        const decimal price = 25_000m;
        var tax = Vat.Compute(price, rate, mode);
        var label = $"{Vat.ToPercentage(rate):0.##}%";
        var example = mode == VatPricingMode.TaxInclusive
            ? $"Ví dụ giá {Money.Format(price)}, VAT {label}: khách trả {Money.Format(price)}, trong đó VAT {Money.Format(tax)} và giá chưa thuế {Money.Format(price - tax)}."
            : $"Ví dụ giá {Money.Format(price)}, VAT {label}: cộng VAT {Money.Format(tax)}, khách trả {Money.Format(price + tax)}.";
        await VatExampleText.UpdateAsync(_ => example, ct);
    }

    // LAN Server: approve joining Client devices (no-op on Local / LAN-Client builds)
    public IState<bool> ShowClientPairing => State<bool>.Value(this, () => false);
    public IState<string> LanServerEndpointText => State<string>.Value(this, () => string.Empty);
    public IState<bool> LanPairingEnabled => State<bool>.Value(this, () => false);
    public IState<bool> HasPendingJoin => State<bool>.Value(this, () => false);
    public IState<string> PendingJoinText => State<string>.Value(this, () => string.Empty);
    public IState<string> ClientPairingMessage => State<string>.Value(this, () => string.Empty);
    public IState<bool> ClientPairingError => State<bool>.Value(this, () => false);
    private Guid? _pendingJoinId;

    /// <summary>Refreshes the server pairing surface; safe to call from a UI timer on every role.</summary>
    public async ValueTask RefreshClientPairingAsync(CancellationToken ct = default)
    {
        var canApprove = _lanServer.CanApproveJoins && _lanServer.IsRunning;
        await ShowClientPairing.SetAsync(canApprove, ct);
        if (!canApprove)
        {
            await HasPendingJoin.SetAsync(false, ct);
            _pendingJoinId = null;
            return;
        }

        await LanServerEndpointText.UpdateAsync(_ => _lanServer.Endpoint ?? string.Empty, ct);
        await LanPairingEnabled.SetAsync(_lanServer.PairingEnabled, ct);

        var pending = _lanServer.PendingJoin();
        _pendingJoinId = pending?.RequestId;
        await HasPendingJoin.SetAsync(pending is not null, ct);
        await PendingJoinText.UpdateAsync(
            _ => pending is null
                ? string.Empty
                : $"Thiết bị \"{pending.DeviceName}\" xin ghép nối lúc {pending.ReceivedAt.ToLocalTime():HH:mm:ss}.",
            ct);
    }

    public async ValueTask ApprovePendingJoinAsync(CancellationToken ct = default)
    {
        var id = _pendingJoinId;
        if (id is null)
        {
            await RefreshClientPairingAsync(ct);
            return;
        }

        var approved = _lanServer.ApproveJoin(id.Value);
        await ClientPairingError.SetAsync(!approved, ct);
        await ClientPairingMessage.UpdateAsync(
            _ => approved ? "Đã cho phép thiết bị ghép nối máy chủ." : "Không thể cho phép thiết bị này; yêu cầu có thể đã hết hạn.",
            ct);
        await RefreshClientPairingAsync(ct);
    }

    public async ValueTask DenyPendingJoinAsync(CancellationToken ct = default)
    {
        var id = _pendingJoinId;
        if (id is null)
        {
            await RefreshClientPairingAsync(ct);
            return;
        }

        var denied = _lanServer.DenyJoin(id.Value);
        await ClientPairingError.SetAsync(false, ct);
        await ClientPairingMessage.UpdateAsync(
            _ => denied ? "Đã từ chối thiết bị xin ghép nối." : "Yêu cầu ghép nối không còn hiệu lực.",
            ct);
        await RefreshClientPairingAsync(ct);
    }

    public async ValueTask SetLanPairingEnabledAsync(bool enabled, CancellationToken ct = default)
    {
        var applied = _lanServer.SetPairingEnabled(enabled);
        await LanPairingEnabled.SetAsync(applied, ct);
        await ClientPairingError.SetAsync(!applied, ct);
        await ClientPairingMessage.UpdateAsync(
            _ => applied
                ? (enabled ? "Đang cho phép ghép thiết bị mới." : "Đã tắt ghép thiết bị mới.")
                : "Không thể đổi trạng thái ghép nối trên thiết bị này.",
            ct);
    }

    public async ValueTask SaveVatAsync(CancellationToken ct = default)
    {
        var percentText = await VatPercentInput ?? string.Empty;
        if (!TryParseVatPercent(percentText, out var pct, out var err))
        {
            await VatError.SetAsync(true, ct);
            await VatMessage.UpdateAsync(_ => err ?? "Mức VAT không hợp lệ.", ct);
            return;
        }
        var selectedMode = (await VatModeIndex) == 1 ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive;
        if (selectedMode != _savedVatMode && !await VatModeChangePending)
        {
            await VatModeChangePending.SetAsync(true, ct);
            await VatError.SetAsync(false, ct);
            await VatMessage.UpdateAsync(_ => string.Empty, ct);
            return;
        }
        await PersistVatAsync(pct, selectedMode, ct);
    }

    public async ValueTask ConfirmVatModeChangeAsync(CancellationToken ct = default)
    {
        var percentText = await VatPercentInput ?? string.Empty;
        if (!TryParseVatPercent(percentText, out var pct, out var err))
        {
            await VatError.SetAsync(true, ct);
            await VatMessage.UpdateAsync(_ => err ?? "Mức VAT không hợp lệ.", ct);
            await VatModeChangePending.SetAsync(false, ct);
            return;
        }
        var selectedMode = (await VatModeIndex) == 1 ? VatPricingMode.TaxInclusive : VatPricingMode.TaxExclusive;
        await PersistVatAsync(pct, selectedMode, ct);
    }

    public async ValueTask CancelVatModeChangeAsync(CancellationToken ct = default)
    {
        await VatModeChangePending.SetAsync(false, ct);
        await VatModeIndex.SetAsync(_savedVatMode == VatPricingMode.TaxInclusive ? 1 : 0, ct);
        await UpdateVatExampleAsync(ct);
    }

    private async Task PersistVatAsync(decimal percentage, VatPricingMode mode, CancellationToken ct)
    {
        try
        {
            var saved = await _settings.SetVatPolicyAsync(Vat.FromPercentage(percentage), mode).ConfigureAwait(false);
            _savedVatMode = saved.Mode;
            await VatModeChangePending.SetAsync(false, ct);
            if (_cart.IsEmpty && _cart.OpenBillId is null && !_cart.IsPaymentLocked)
                _cart.SetVatPolicy(saved);
            await VatError.SetAsync(false, ct);
            await VatMessage.UpdateAsync(_ => "Đã lưu chính sách VAT cho toàn cửa hàng.", ct);
            await UpdateVatExampleAsync(ct);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or InvalidDataException or IOException or NotSupportedException or ArgumentException)
        {
            await VatError.SetAsync(true, ct);
            await VatMessage.UpdateAsync(_ => "Chưa lưu được chính sách VAT. " + ex.Message, ct);
        }
    }

    internal static bool TryParseVatPercent(string? text, out decimal percentage, out string? error)
    {
        percentage = 0m;
        error = null;
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0) { error = "Nhập mức VAT từ 0 đến 100%."; return false; }
        if (value.Contains(',') && value.Contains('.')) { error = "Chỉ dùng một dấu thập phân (dấu phẩy hoặc dấu chấm)."; return false; }
        var normalized = value.Replace(',', '.');
        if (normalized.Count(c => c == '.') > 1 || normalized.Any(c => !(char.IsAsciiDigit(c) || c == '.')))
        { error = "Mức VAT chỉ gồm chữ số và một dấu thập phân."; return false; }
        if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out percentage))
        { error = "Mức VAT không hợp lệ."; return false; }
        if (percentage is < 0m or > 100m) { error = "VAT phải nằm trong khoảng từ 0 đến 100%."; return false; }
        if (decimal.Round(percentage, 2) != percentage) { error = "VAT chỉ có tối đa 2 chữ số thập phân."; return false; }
        return true;
    }

    // Payments & Drawer
    public async ValueTask SavePaymentsAsync(CancellationToken ct = default)
    {
        await PaymentMessage.UpdateAsync(_ => string.Empty, ct);
        await PayOsApiKeyError.UpdateAsync(_ => string.Empty, ct);
        await PayOsChecksumKeyError.UpdateAsync(_ => string.Empty, ct);
        await PaymentAdminPasswordError.UpdateAsync(_ => string.Empty, ct);

        var cash = await CashEnabled;
        var qr = await QrEnabled;
        var card = await CardEnabled;
        var split = cash && qr && await SplitEnabled;
        await SplitEnabled.SetAsync(split, ct);

        var apiKey = await PayOsApiKeyInput ?? string.Empty;
        var checksumKey = await PayOsChecksumKeyInput ?? string.Empty;
        var adminPass = await PaymentAdminPasswordInput ?? string.Empty;
        var configured = await PayOsCredentialsConfigured;

        var entersAnySecret = !string.IsNullOrWhiteSpace(apiKey) || !string.IsNullOrWhiteSpace(checksumKey);
        var hasError = false;
        if ((qr && !configured && string.IsNullOrWhiteSpace(apiKey)) || (entersAnySecret && string.IsNullOrWhiteSpace(apiKey)))
        {
            await PayOsApiKeyError.UpdateAsync(_ => "Nhập API Key PayOS.", ct);
            hasError = true;
        }
        if ((qr && !configured && string.IsNullOrWhiteSpace(checksumKey)) || (entersAnySecret && string.IsNullOrWhiteSpace(checksumKey)))
        {
            await PayOsChecksumKeyError.UpdateAsync(_ => "Nhập Checksum Key PayOS.", ct);
            hasError = true;
        }
        if (string.IsNullOrWhiteSpace(adminPass))
        {
            await PaymentAdminPasswordError.UpdateAsync(_ => "Nhập mật khẩu quản trị viên để xác nhận.", ct);
            hasError = true;
        }
        if (hasError)
        {
            await PaymentError.SetAsync(true, ct);
            return;
        }

        try
        {
            if (!Enum.TryParse<EdcMode>(await EdcModeInput, out var edcMode))
                throw new InvalidOperationException("Chế độ EDC không hợp lệ.");

            await _paymentConfig.SaveAsync(new PaymentSettings(
                CashEnabled: cash,
                QrEnabled: qr,
                CardEnabled: card,
                SplitCashQrEnabled: split,
                CardMode: edcMode,
                QrProvider: QrProvider,
                AutoOpenCashDrawer: CashDrawerFeature.Enabled && await AutoOpenCashDrawer,
                ProviderApiBaseUrl: (await ProviderApiBaseUrl ?? string.Empty).Trim(),
                ProviderBankAccountId: (await ProviderBankAccountId ?? string.Empty).Trim(),
                ProviderBankCode: string.Empty,
                ProviderWebhookSecretReference: string.Empty),
                apiKey,
                checksumKey,
                adminPass,
                ct).ConfigureAwait(false);

            await PayOsCredentialsConfigured.SetAsync(await _paymentConfig.PayOsCredentialsConfiguredAsync(ct).ConfigureAwait(false), ct);
            await PaymentError.SetAsync(false, ct);
            await PaymentMessage.UpdateAsync(_ => "Đã lưu cấu hình thanh toán.", ct);
        }
        catch (UnauthorizedAccessException ex) when (ex.Message.Contains("Mật khẩu", StringComparison.OrdinalIgnoreCase))
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentAdminPasswordError.UpdateAsync(_ => ex.Message, ct);
        }
        catch (Exception ex)
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await PayOsApiKeyInput.UpdateAsync(_ => string.Empty, ct);
            await PayOsChecksumKeyInput.UpdateAsync(_ => string.Empty, ct);
            await PaymentAdminPasswordInput.UpdateAsync(_ => string.Empty, ct);
        }
    }

    public async ValueTask DeletePayOsCredentialsAsync(CancellationToken ct = default)
    {
        await PaymentMessage.UpdateAsync(_ => string.Empty, ct);
        await PaymentAdminPasswordError.UpdateAsync(_ => string.Empty, ct);
        var adminPass = await PaymentAdminPasswordInput ?? string.Empty;
        if (string.IsNullOrWhiteSpace(adminPass))
        {
            await PaymentAdminPasswordError.UpdateAsync(_ => "Nhập mật khẩu quản trị viên trước khi xóa credential.", ct);
            return;
        }
        try
        {
            await _paymentConfig.DeletePayOsCredentialsAsync(adminPass, ct).ConfigureAwait(false);
            await PayOsCredentialsConfigured.SetAsync(false, ct);
            await QrEnabled.SetAsync(false, ct);
            await SplitEnabled.SetAsync(false, ct);
            await PaymentError.SetAsync(false, ct);
            await PaymentMessage.UpdateAsync(_ => "Đã xóa thông tin kết nối PayOS khỏi máy này.", ct);
        }
        catch (UnauthorizedAccessException ex) when (ex.Message.Contains("Mật khẩu", StringComparison.OrdinalIgnoreCase))
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentAdminPasswordError.UpdateAsync(_ => ex.Message, ct);
        }
        catch (Exception ex)
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentMessage.UpdateAsync(_ => ex.Message, ct);
        }
        finally
        {
            await PaymentAdminPasswordInput.UpdateAsync(_ => string.Empty, ct);
        }
    }

    public async ValueTask TestDrawerAsync(CancellationToken ct = default)
    {
        if (_auth.User is null || _auth.WorkSession is null) return;
        try
        {
            var result = await _cashDrawer.OpenAsync(string.Empty, _auth.User.Id, _auth.WorkSession.Id, CashDrawerReason.Test, ct).ConfigureAwait(false);
            await PaymentError.SetAsync(!result.Success, ct);
            await PaymentMessage.UpdateAsync(_ => result.Success ? "Két đã nhận lệnh mở thử." : $"Không mở được két: {result.Message}", ct);
        }
        catch (Exception ex)
        {
            await PaymentError.SetAsync(true, ct);
            await PaymentMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask RefreshDetectedPrintersAsync(CancellationToken ct = default)
    {
        if (!OperatingSystem.IsWindows())
        {
            _suggestedPrinterQueue = null;
            await HasSuggestedPrinter.SetAsync(false, ct);
            await DetectedPrintersSummary.UpdateAsync(_ => "Trên Android hãy dùng máy in mạng LAN / Wi-Fi (Tcp9100) hoặc xem trước file.", ct);
            return;
        }

        var queues = await Task.Run(Pos.Data.WindowsRawReceiptPrinter.ListInstalledQueues, ct).ConfigureAwait(false);
        var suggested = Pos.Data.WindowsRawReceiptPrinter.FindSuggestedReceiptQueue();
        _suggestedPrinterQueue = suggested;
        await HasSuggestedPrinter.SetAsync(!string.IsNullOrWhiteSpace(suggested), ct);
        await SuggestedPrinterButtonText.UpdateAsync(_ => string.IsNullOrWhiteSpace(suggested)
            ? string.Empty
            : $"Chọn nhanh: {suggested} (USB · 80 mm)", ct);
        await DetectedPrintersSummary.UpdateAsync(_ => queues.Count > 0
            ? $"Hàng đợi tìm thấy trên Windows: {string.Join(", ", queues)}"
            : "Chưa thấy máy in nào trên Windows. Hãy cắm cáp USB, bật nguồn máy in rồi bấm Tìm lại.", ct);
    }

    public async ValueTask ApplySuggestedPrinterAsync(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_suggestedPrinterQueue))
        {
            await RefreshDetectedPrintersAsync(ct);
        }

        if (string.IsNullOrWhiteSpace(_suggestedPrinterQueue))
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => "Chưa tìm thấy máy in USB nào ngoài máy in PDF/XPS. Hãy kiểm tra cáp USB và driver máy in.", ct);
            return;
        }

        await ReceiptAdapter.UpdateAsync(_ => nameof(PrinterAdapterType.WindowsRaw), ct);
        await ReceiptDeviceName.UpdateAsync(_ => _suggestedPrinterQueue, ct);
        await PaperWidth.UpdateAsync(_ => "80", ct);
        await AutoPrint.SetAsync(true, ct);
        await ReceiptError.SetAsync(false, ct);
        await ReceiptMessage.UpdateAsync(_ => $"Đã điền sẵn '{_suggestedPrinterQueue}' (khổ 80 mm). Bấm 'Lưu máy in' rồi 'In thử bill' để kiểm tra giấy.", ct);
    }

    // Receipt, Label & E-Invoice
    public async ValueTask SaveReceiptInvoiceSettingsAsync(CancellationToken ct = default)
    {
        var seller = (await SellerName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(seller))
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => "Tên cửa hàng là bắt buộc trên hóa đơn.", ct);
            return;
        }
        try
        {
            var receiptSettings = await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false);
            var labelSettings = await BuildLabelPrinterSettingsAsync().ConfigureAwait(false);
            await _settings.SetReceiptInvoiceSettingsAsync(receiptSettings).ConfigureAwait(false);
            await _settings.SetLabelPrinterSettingsAsync(labelSettings).ConfigureAwait(false);
            await LabelMessage.UpdateAsync(_ => "Đã lưu cấu hình in tem ly.", ct);
            await ReceiptError.SetAsync(false, ct);
            await ReceiptMessage.UpdateAsync(_ => "Đã lưu cấu hình máy in & HĐĐT.", ct);
        }
        catch (Exception ex)
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask TestPrintAsync(CancellationToken ct = default)
    {
        await ReceiptMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var settings = await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false);
            var snapshot = new ReceiptSnapshot(
                "TEST-PRINT",
                DateTimeOffset.Now,
                settings.Seller,
                "Test",
                string.Empty,
                [],
                0m,
                0m,
                0m,
                0m,
                [],
                0m,
                [new ReceiptPaymentLine("In thử", 0m)],
                settings.Footer,
                settings.Printer.PaperWidth,
                Note: settings.Printer.AdapterType == PrinterAdapterType.FilePreview
                    ? "Bản in thử cấu hình máy in file-preview."
                    : $"Bản in thử máy in ({settings.Printer.DeviceName}).");
            var job = new PrintJob("print-test-" + Guid.NewGuid().ToString("N"), snapshot.OrderCode, "test:" + Guid.NewGuid().ToString("N"), PrintJobReason.Test, PrintJobState.Queued, 1, DateTimeOffset.Now, DateTimeOffset.Now);
            var result = await _printer.SendAsync(job, snapshot, settings.Printer, ct).ConfigureAwait(false);
            await ReceiptError.SetAsync(result.State != PrintJobState.Printed, ct);
            await ReceiptMessage.UpdateAsync(_ => result.State == PrintJobState.Printed
                ? (settings.Printer.AdapterType == PrinterAdapterType.FilePreview ? "Đã tạo bản in thử file preview." : "Đã gửi bản in thử đến máy in.")
                : $"In thử chưa thành công: {result.SafeMessage}", ct);
        }
        catch (Exception ex)
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => $"Không in thử được: {ex.Message}", ct);
        }
    }

    public async ValueTask SaveEInvoiceCredentialsAsync(CancellationToken ct = default)
    {
        var clientId = await InvoiceClientIdInput ?? string.Empty;
        var clientSecret = await InvoiceClientSecretInput ?? string.Empty;
        if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => "Nhập đầy đủ Client ID và Client secret để lưu kết nối.", ct);
            return;
        }
        try
        {
            await _credentials.SaveAsync(EInvoiceClientIdReference, clientId.Trim(), ct).ConfigureAwait(false);
            await _credentials.SaveAsync(EInvoiceSecretReference, clientSecret, ct).ConfigureAwait(false);
            _invoiceClientIdReference = EInvoiceClientIdReference;
            _invoiceSecretReference = EInvoiceSecretReference;
            _invoiceVerifiedFingerprint = string.Empty;
            await InvoiceCredentialsConfigured.SetAsync(true, ct);
            await SandboxHealthy.SetAsync(false, ct);
            try { await _settings.SetReceiptInvoiceSettingsAsync(await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false)).ConfigureAwait(false); }
            catch (InvalidOperationException) { }
            await ReceiptError.SetAsync(false, ct);
            await ReceiptMessage.UpdateAsync(_ => "Đã lưu kết nối Xinvoice. Hãy kiểm tra trước khi phát hành.", ct);
        }
        catch (Exception ex)
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => ex.Message, ct);
            await InvoiceCredentialsConfigured.SetAsync(AreEInvoiceCredentialsConfigured(), ct);
        }
        finally
        {
            await InvoiceClientIdInput.UpdateAsync(_ => string.Empty, ct);
            await InvoiceClientSecretInput.UpdateAsync(_ => string.Empty, ct);
        }
    }

    public async ValueTask DeleteEInvoiceCredentialsAsync(CancellationToken ct = default)
    {
        try
        {
            await _credentials.DeleteAsync(EInvoiceClientIdReference, ct).ConfigureAwait(false);
            await _credentials.DeleteAsync(EInvoiceSecretReference, ct).ConfigureAwait(false);
            _invoiceClientIdReference = EInvoiceClientIdReference;
            _invoiceSecretReference = EInvoiceSecretReference;
            var stillConfigured = AreEInvoiceCredentialsConfigured();
            _invoiceVerifiedFingerprint = string.Empty;
            await InvoiceCredentialsConfigured.SetAsync(stillConfigured, ct);
            await SandboxHealthy.SetAsync(false, ct);
            try { await _settings.SetReceiptInvoiceSettingsAsync(await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false)).ConfigureAwait(false); }
            catch (InvalidOperationException) { }
            await ReceiptError.SetAsync(stillConfigured, ct);
            await ReceiptMessage.UpdateAsync(_ => stillConfigured
                ? "Đã xóa credential trong POS, nhưng máy vẫn còn credential cùng tên từ môi trường triển khai."
                : "Đã xóa credential Xinvoice khỏi máy POS.", ct);
        }
        catch (Exception ex)
        {
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask TestEInvoiceAsync(CancellationToken ct = default)
    {
        await ReceiptMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var settings = await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false);
            var result = await _einvoiceProvider.TestConfigurationAsync(settings, ct).ConfigureAwait(false);
            await SandboxHealthy.SetAsync(result.Healthy, ct);
            _invoiceVerifiedFingerprint = result.Healthy ? settings.Invoice.ConfigurationFingerprint() : string.Empty;
            await ReceiptError.SetAsync(!result.Healthy, ct);
            await ReceiptMessage.UpdateAsync(_ => result.SafeMessage, ct);
            if (result.Healthy)
                await _settings.SetReceiptInvoiceSettingsAsync(await BuildReceiptInvoiceSettingsAsync().ConfigureAwait(false)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            await SandboxHealthy.SetAsync(false, ct);
            await ReceiptError.SetAsync(true, ct);
            await ReceiptMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private bool AreEInvoiceCredentialsConfigured()
    {
        var cRef = string.IsNullOrWhiteSpace(_invoiceClientIdReference) ? EInvoiceClientIdReference : _invoiceClientIdReference;
        var sRef = string.IsNullOrWhiteSpace(_invoiceSecretReference) ? EInvoiceSecretReference : _invoiceSecretReference;
        try { return _credentials.IsConfigured(cRef) && _credentials.IsConfigured(sRef); }
        catch { return false; }
    }

    private async Task<ReceiptInvoiceSettings> BuildReceiptInvoiceSettingsAsync()
    {
        var paperWidth = (await PaperWidth ?? string.Empty).Trim() == "58" ? Receipt.Width58 : Receipt.Width80;
        var mode = Enum.TryParse<EInvoiceMode>(await InvoiceMode, out var parsedMode) ? parsedMode : EInvoiceMode.Disabled;
        if (!Enum.TryParse<PrinterAdapterType>(await ReceiptAdapter, out var adapter)
            || adapter is not (PrinterAdapterType.FilePreview or PrinterAdapterType.Tcp9100 or PrinterAdapterType.WindowsRaw)
            || !int.TryParse(await ReceiptPort, CultureInfo.InvariantCulture, out var port) || port is < 1 or > 65535
            || !int.TryParse(await ReceiptTimeout, CultureInfo.InvariantCulture, out var timeout) || timeout is < 1 or > 15)
            throw new InvalidOperationException("Cấu hình máy in hóa đơn không hợp lệ.");

        var devName = (await ReceiptDeviceName ?? string.Empty).Trim();
        var host = (await ReceiptHost ?? string.Empty).Trim();
        if (adapter == PrinterAdapterType.Tcp9100 && (string.IsNullOrWhiteSpace(devName) || Uri.CheckHostName(host) == UriHostNameType.Unknown))
            throw new InvalidOperationException("Tên hoặc địa chỉ máy in hóa đơn không hợp lệ.");
        if (adapter == PrinterAdapterType.WindowsRaw && string.IsNullOrWhiteSpace(devName))
            throw new InvalidOperationException("Nhập tên hàng đợi in Windows (ví dụ POS-80C) cho máy in hóa đơn.");

        var provider = await InvoiceProvider ?? "Sandbox";
        var taxCode = (await SellerTaxCode ?? string.Empty).Trim();
        return new ReceiptInvoiceSettings(
            new SellerSnapshot((await SellerName ?? string.Empty).Trim(), (await SellerAddress ?? string.Empty).Trim(), taxCode),
            new ReceiptFooterSettings(),
            new PrinterProfile(adapter, devName, host, port, paperWidth, 1258, 1, true, await AutoPrint, timeout),
            new EInvoiceConfiguration(
                Mode: mode,
                Provider: provider,
                SellerTaxCode: taxCode,
                SecretReference: provider != "Sandbox" ? EInvoiceSecretReference : _invoiceSecretReference.Trim(),
                SigningMode: string.Equals(provider, "Xinvoice", StringComparison.OrdinalIgnoreCase) ? EInvoiceSigningMode.ProviderManaged : EInvoiceSigningMode.NotRequired,
                TemplateCode: (await InvoiceTemplateCode ?? string.Empty).Trim(),
                Serial: (await InvoiceSerial ?? string.Empty).Trim(),
                SandboxHealthy: await SandboxHealthy,
                ApiBaseUrl: (await InvoiceApiBaseUrl ?? string.Empty).Trim(),
                ClientIdReference: provider != "Sandbox" ? EInvoiceClientIdReference : _invoiceClientIdReference.Trim(),
                ProviderAccountId: (await InvoiceProviderAccountId ?? string.Empty).Trim(),
                VerifiedConfigurationFingerprint: _invoiceVerifiedFingerprint));
    }

    private async Task<LabelPrinterSettings> BuildLabelPrinterSettingsAsync()
    {
        var copies = int.TryParse(await LabelCopies, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
        if (!Enum.TryParse<LabelPrinterTransport>(await LabelTransport, out var transport)
            || !int.TryParse(await LabelPort, CultureInfo.InvariantCulture, out var port)
            || !int.TryParse(await LabelWidthMm, CultureInfo.InvariantCulture, out var width)
            || !int.TryParse(await LabelHeightMm, CultureInfo.InvariantCulture, out var height))
            throw new InvalidOperationException("Cấu hình máy in tem không hợp lệ.");

        return (_labelProfile with
        {
            Enabled = await LabelEnabled,
            DeviceName = (await LabelDeviceName ?? string.Empty).Trim(),
            Copies = copies,
            Transport = transport,
            Host = (await LabelHost ?? string.Empty).Trim(),
            Port = port,
            WidthMm = width,
            HeightMm = height
        }).Validate();
    }

    // Loyalty Policy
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
    public async ValueTask NewShiftAsync(CancellationToken ct = default)
    {
        _editingShiftId = null;
        await ShiftEditorCode.UpdateAsync(_ => string.Empty, ct);
        await ShiftEditorName.UpdateAsync(_ => string.Empty, ct);
        await ShiftEditorStart.UpdateAsync(_ => "08:00", ct);
        await ShiftEditorEnd.UpdateAsync(_ => "16:00", ct);
        await ShiftEditorActive.SetAsync(true, ct);
        await ShiftEditorBusinessDatePolicy.UpdateAsync(_ => nameof(WorkShiftBusinessDatePolicy.ShiftStartDate), ct);
        await ShiftEditorNote.UpdateAsync(_ => string.Empty, ct);
        await IsShiftEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask EditShiftAsync(SettingsShiftRow row, CancellationToken ct = default)
    {
        _editingShiftId = row.Id;
        await ShiftEditorCode.UpdateAsync(_ => row.Code, ct);
        await ShiftEditorName.UpdateAsync(_ => row.Name, ct);
        await ShiftEditorStart.UpdateAsync(_ => row.Start, ct);
        await ShiftEditorEnd.UpdateAsync(_ => row.End, ct);
        await ShiftEditorActive.SetAsync(row.Active, ct);
        await ShiftEditorBusinessDatePolicy.UpdateAsync(_ => row.BusinessDatePolicy, ct);
        await ShiftEditorNote.UpdateAsync(_ => row.Note, ct);
        await IsShiftEditorOpen.SetAsync(true, ct);
    }

    public async ValueTask CloseShiftEditorAsync(CancellationToken ct = default)
        => await IsShiftEditorOpen.SetAsync(false, ct);

    public async ValueTask SaveShiftEditorAsync(CancellationToken ct = default)
    {
        await ShiftError.SetAsync(false, ct);
        await ShiftMessage.UpdateAsync(_ => string.Empty, ct);
        try
        {
            var start = ParseShiftTime(await ShiftEditorStart ?? string.Empty);
            var end = ParseShiftTime(await ShiftEditorEnd ?? string.Empty);
            var code = await ShiftEditorCode ?? string.Empty;
            var name = await ShiftEditorName ?? string.Empty;
            var active = await ShiftEditorActive;
            var note = await ShiftEditorNote ?? string.Empty;
            var policyStr = await ShiftEditorBusinessDatePolicy ?? nameof(WorkShiftBusinessDatePolicy.ShiftStartDate);
            var policy = Enum.TryParse<WorkShiftBusinessDatePolicy>(policyStr, out var p) ? p : WorkShiftBusinessDatePolicy.ShiftStartDate;

            var list = _rawShiftRows.ToList();
            var idx = list.FindIndex(r => r.Id == _editingShiftId);
            var now = DateTimeOffset.Now;
            var legacyShift = start < new TimeOnly(14, 30) ? WorkShift.Morning : start < new TimeOnly(22, 30) ? WorkShift.Afternoon : WorkShift.Evening;

            var templates = list.Select(r => new WorkShiftTemplate(
                r.Id, r.Shift, r.Code, r.Name, ParseShiftTime(r.Start), ParseShiftTime(r.End), r.Active, r.SortOrder, r.Note,
                Enum.TryParse<WorkShiftBusinessDatePolicy>(r.BusinessDatePolicy, out var rp) ? rp : WorkShiftBusinessDatePolicy.ShiftStartDate,
                r.CreatedAt, r.UpdatedAt)).ToList();

            var editedTemplate = new WorkShiftTemplate(
                _editingShiftId ?? Guid.NewGuid().ToString("N"),
                legacyShift,
                code,
                name,
                start,
                end,
                active,
                idx >= 0 ? templates[idx].SortOrder : (templates.Count + 1) * 10,
                note,
                policy,
                idx >= 0 ? templates[idx].CreatedAt ?? now : now,
                now);

            if (idx >= 0) templates[idx] = editedTemplate;
            else templates.Add(editedTemplate);

            await _settings.SetWorkShiftTemplatesAsync(templates).ConfigureAwait(false);
            await ApplyShiftTemplatesToStateAsync(templates, ct);
            await IsShiftEditorOpen.SetAsync(false, ct);
            await ShiftMessage.UpdateAsync(_ => $"Đã lưu ca {name.Trim()}.", ct);
        }
        catch (Exception ex)
        {
            await ShiftError.SetAsync(true, ct);
            await ShiftMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    public async ValueTask MoveShiftUpAsync(SettingsShiftRow row, CancellationToken ct = default)
        => await MoveShiftAsync(row.Id, -1, ct);

    public async ValueTask MoveShiftDownAsync(SettingsShiftRow row, CancellationToken ct = default)
        => await MoveShiftAsync(row.Id, 1, ct);

    private async Task MoveShiftAsync(string id, int direction, CancellationToken ct)
    {
        var idx = _rawShiftRows.FindIndex(r => r.Id == id);
        var target = idx + direction;
        if (idx < 0 || target < 0 || target >= _rawShiftRows.Count) return;

        var candidate = _rawShiftRows.ToList();
        (candidate[idx], candidate[target]) = (candidate[target], candidate[idx]);
        await PersistShiftListAsync(candidate, "Đã cập nhật thứ tự ca làm việc.", ct);
    }

    public async ValueTask RemoveShiftAsync(SettingsShiftRow row, CancellationToken ct = default)
    {
        var candidate = _rawShiftRows.Where(r => r.Id != row.Id).ToList();
        await PersistShiftListAsync(candidate, $"Đã xóa ca {row.Name}.", ct);
    }

    public async ValueTask ResetShiftDefaultsAsync(CancellationToken ct = default)
    {
        try
        {
            await _settings.SetWorkShiftTemplatesAsync(WorkShiftTemplate.Defaults).ConfigureAwait(false);
            await ApplyShiftTemplatesToStateAsync(WorkShiftTemplate.Defaults, ct);
            await ShiftError.SetAsync(false, ct);
            await ShiftMessage.UpdateAsync(_ => "Đã khôi phục cấu hình ca mặc định.", ct);
        }
        catch (Exception ex)
        {
            await ShiftError.SetAsync(true, ct);
            await ShiftMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task PersistShiftListAsync(List<SettingsShiftRow> list, string successMessage, CancellationToken ct)
    {
        try
        {
            var templates = list.Select((r, index) => new WorkShiftTemplate(
                string.IsNullOrWhiteSpace(r.Id) ? Guid.NewGuid().ToString("N") : r.Id,
                r.Shift, r.Code, r.Name, ParseShiftTime(r.Start), ParseShiftTime(r.End), r.Active, (index + 1) * 10,
                r.Note, Enum.TryParse<WorkShiftBusinessDatePolicy>(r.BusinessDatePolicy, out var rp) ? rp : WorkShiftBusinessDatePolicy.ShiftStartDate,
                r.CreatedAt, r.UpdatedAt)).ToList();

            await _settings.SetWorkShiftTemplatesAsync(templates).ConfigureAwait(false);
            await ApplyShiftTemplatesToStateAsync(templates, ct);
            await ShiftError.SetAsync(false, ct);
            await ShiftMessage.UpdateAsync(_ => successMessage, ct);
        }
        catch (Exception ex)
        {
            await ShiftError.SetAsync(true, ct);
            await ShiftMessage.UpdateAsync(_ => ex.Message, ct);
        }
    }

    private async Task ApplyShiftTemplatesToStateAsync(IEnumerable<WorkShiftTemplate> templates, CancellationToken ct)
    {
        var ordered = templates.OrderBy(x => x.SortOrder).ThenBy(x => x.Name).ToList();
        _rawShiftRows.Clear();
        for (var i = 0; i < ordered.Count; i++)
        {
            var x = ordered[i];
            _rawShiftRows.Add(new SettingsShiftRow(
                x.Id,
                x.Shift,
                x.Code,
                x.Name,
                x.StartsAt.ToString("HH:mm", CultureInfo.InvariantCulture),
                x.EndsAt.ToString("HH:mm", CultureInfo.InvariantCulture),
                x.IsActive,
                x.SortOrder,
                x.Note,
                x.BusinessDatePolicy.ToString(),
                x.CreatedAt,
                x.UpdatedAt,
                i > 0,
                i < ordered.Count - 1,
                x.IsActive ? "Hoạt động" : "Tắt",
                x.BusinessDatePolicy == WorkShiftBusinessDatePolicy.ShiftStartDate ? "Ngày bắt đầu ca" : "Theo ngày thực"));
        }
        await ShiftRows.UpdateAsync(_ => _rawShiftRows.ToImmutableList(), ct);
    }

    private static TimeOnly ParseShiftTime(string value)
    {
        if (!TimeOnly.TryParse(value.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new InvalidOperationException("Giờ ca phải có định dạng HH:mm.");
        return new TimeOnly(time.Hour, time.Minute);
    }

    // Feature Toggles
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
