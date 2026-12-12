using System.Collections.Immutable;
using System.Globalization;
using Pos.Core;
using Pos.Uno.Services;
using Uno.Extensions.Reactive;

namespace Pos.Uno.Presentation;

public enum CheckoutTenderOption
{
    Cash,
    Qr,
    Card,
    Split
}

public sealed partial record CheckoutMethodChoice(
    CheckoutTenderOption Method,
    string Label,
    string Glyph,
    string Hint,
    bool IsSelected);

public sealed partial record CheckoutStateSnapshot(
    bool Initialized,
    bool Initializing,
    bool Saving,
    bool CheckingProvider,
    bool CreatingQr,
    bool CheckingOutcome,
    bool UnknownOutcome,
    bool CanLeave,
    bool CanConfirm,
    bool IsPaid,
    bool RequiresTableReconciliation,
    string OrderCode,
    string PaidOrderCode,
    string InitializationStage,
    CheckoutTenderOption SelectedMode,
    string SelectedModeLabel,
    string MethodHint,
    bool ShowCashSection,
    bool ShowQrSection,
    bool ShowCardSection,
    bool ShowSplitSection,
    bool ShowIntegratedCardButton,
    bool ShowManualCardFields,
    bool CanApplyDeposit,
    bool HasPendingPayOsQr,
    bool HasProviderQrPayload,
    string ProviderQrPayload,
    decimal PaymentRemaining,
    string PaymentRemainingFormatted,
    decimal TenderedAmount,
    string TenderedFormatted,
    decimal ChangeDue,
    string ChangeDueFormatted,
    bool CashSettled,
    decimal SplitQrAmount,
    string SplitQrAmountFormatted,
    decimal SplitChangeDue,
    string SplitChangeDueFormatted,
    string ConfirmButtonText,
    string ConfirmGuidance,
    string RecoveryMessage,
    string PaymentStatus,
    string PrintWarning,
    string InvoiceStatus,
    string PaymentError,
    string CartValidationError,
    IImmutableList<CheckoutMethodChoice> EnabledMethods)
{
    public static CheckoutStateSnapshot Empty { get; } = new(
        Initialized: false,
        Initializing: true,
        Saving: false,
        CheckingProvider: false,
        CreatingQr: false,
        CheckingOutcome: false,
        UnknownOutcome: false,
        CanLeave: false,
        CanConfirm: false,
        IsPaid: false,
        RequiresTableReconciliation: false,
        OrderCode: string.Empty,
        PaidOrderCode: string.Empty,
        InitializationStage: "starting",
        SelectedMode: CheckoutTenderOption.Cash,
        SelectedModeLabel: "Tiền mặt",
        MethodHint: string.Empty,
        ShowCashSection: true,
        ShowQrSection: false,
        ShowCardSection: false,
        ShowSplitSection: false,
        ShowIntegratedCardButton: false,
        ShowManualCardFields: false,
        CanApplyDeposit: false,
        HasPendingPayOsQr: false,
        HasProviderQrPayload: false,
        ProviderQrPayload: string.Empty,
        PaymentRemaining: 0m,
        PaymentRemainingFormatted: Money.Format(0m),
        TenderedAmount: 0m,
        TenderedFormatted: Money.Format(0m),
        ChangeDue: 0m,
        ChangeDueFormatted: Money.Format(0m),
        CashSettled: false,
        SplitQrAmount: 0m,
        SplitQrAmountFormatted: Money.Format(0m),
        SplitChangeDue: 0m,
        SplitChangeDueFormatted: Money.Format(0m),
        ConfirmButtonText: "Xác nhận thanh toán",
        ConfirmGuidance: "Nhập đủ tiền khách đưa.",
        RecoveryMessage: string.Empty,
        PaymentStatus: string.Empty,
        PrintWarning: string.Empty,
        InvoiceStatus: string.Empty,
        PaymentError: string.Empty,
        CartValidationError: string.Empty,
        EnabledMethods: ImmutableList<CheckoutMethodChoice>.Empty);
}

[ReactiveBindable]
public sealed partial class CheckoutModel : IDisposable
{
    private readonly CartMvuxBridge _cartBridge;
    private readonly ICheckoutGateway _gateway;
    private readonly IProductStore _products;
    private readonly IOptionGroupStore _optionGroups;
    private readonly IProductOptionAssignmentStore _optionAssignments;
    private readonly IComboStore _combos;
    private readonly ISalesBillWorkspace? _workspace;
    private readonly NavigationCoordinator? _navigation;

    private CheckoutTenderOption _mode = CheckoutTenderOption.Cash;

    /// <summary>
    /// Set as soon as the operator picks a tender method, so the asynchronous payment-session start
    /// cannot silently fall back to the first enabled method (cash) under the operator's finger.
    /// </summary>
    private CheckoutTenderOption? _operatorSelectedMethod;
    private decimal _tendered;
    private string _cashAllocationText = string.Empty;
    private string _splitTenderedText = string.Empty;
    private bool _manualConfirmed;
    private string _reference = string.Empty;
    private string _note = string.Empty;
    private string _code = string.Empty;
    private bool _saving;
    private bool _checkingProvider;
    private bool _creatingQr;
    private bool _initialized;
    private bool _initializing = true;
    private bool _disposed;
    private bool _unknownOutcome;
    private bool _checkingOutcome;
    private bool _requiresTableReconciliation;
    private string _initializationStage = "starting";
    private string _paymentError = string.Empty;
    private string _printWarning = string.Empty;
    private string _paymentStatus = string.Empty;
    private string _invoiceStatus = string.Empty;
    private string _cartValidationError = string.Empty;
    private string _recoveryMessage = string.Empty;
    private string _transientProviderQrPayload = string.Empty;
    private PaymentSession? _paymentSession;
    private PaymentSettings _settings = new();
    private CheckoutCapabilities _capabilities = new(new PaymentSettings(), false, false, false);
    private CheckoutPaid? _paid;
    private CancellationTokenSource? _pollingCts;
    private readonly ISettingsStore? _settingsStore;

    public CheckoutModel(
        CartMvuxBridge cartBridge,
        ICheckoutGateway gateway,
        IProductStore products,
        IOptionGroupStore optionGroups,
        IProductOptionAssignmentStore optionAssignments,
        IComboStore combos,
        ISalesBillWorkspace? workspace = null,
        NavigationCoordinator? navigation = null,
        ISettingsStore? settingsStore = null)
    {
        _cartBridge = cartBridge ?? throw new ArgumentNullException(nameof(cartBridge));
        _gateway = gateway ?? throw new ArgumentNullException(nameof(gateway));
        _products = products ?? throw new ArgumentNullException(nameof(products));
        _optionGroups = optionGroups ?? throw new ArgumentNullException(nameof(optionGroups));
        _optionAssignments = optionAssignments ?? throw new ArgumentNullException(nameof(optionAssignments));
        _combos = combos ?? throw new ArgumentNullException(nameof(combos));
        _workspace = workspace;
        _navigation = navigation;
        _settingsStore = settingsStore;

        _cartBridge.SnapshotChanged += OnCartSnapshotChanged;
    }

    [Value]
    public IState<CartSnapshot> Cart => State.Value(this, () => _cartBridge.Current);

    [Value]
    public IState<CheckoutStateSnapshot> View => State.Value(this, () => BuildSnapshot());

    public IState<string> CashAllocationText => State.Value(this, () => string.Empty);
    public IState<string> SplitTenderedText => State.Value(this, () => string.Empty);
    public IState<string> CardReference => State.Value(this, () => string.Empty);
    public IState<bool> ManualCardConfirmed => State.Value(this, () => false);
    public IState<string> OrderNote => State.Value(this, () => string.Empty);

    public async ValueTask InitializeAsync(CancellationToken ct = default)
    {
        if (_cartBridge.Cart.IsEmpty)
        {
            _initializationStage = "empty-redirect";
            _initializing = false;
            await PublishSnapshotAsync(ct);
            if (_navigation is not null)
                await _navigation.ResolveAndNavigateAsync("/");
            return;
        }

        // A cart assembled before any VAT read (deep link, restored draft, direct add) has no captured shop policy
        // and would silently fall back to the built-in default rate. Capture the shop policy once, exactly like the
        // sales screen does; a cart that already carries a revision keeps it.
        if (_settingsStore is not null && _cartBridge.Cart.VatPolicyRevision == 0)
        {
            try
            {
                _cartBridge.SetVatPolicy(await _settingsStore.GetVatPolicyAsync());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A damaged VAT row must not block checkout: the cart keeps the built-in default rate and the
                // operator sees why the total may differ.
                _recoveryMessage = "Không đọc được chính sách VAT của cửa hàng: " + ex.Message;
            }
        }

        _initializing = true;
        _initializationStage = "saving-bill";
        await PublishSnapshotAsync(ct);

        try
        {
            if (_workspace is not null)
                await _workspace.SaveCurrentAsync();

            _initializationStage = "validating-catalogue";
            await PublishSnapshotAsync(ct);
            await ValidateCartInternalAsync();

            _initializationStage = "opening-session";
            await PublishSnapshotAsync(ct);
            var opened = await _gateway.OpenAsync(_cartBridge.Cart, ct);
            _settings = opened.Capabilities.Settings;
            _capabilities = opened.Capabilities;
            _paymentSession = opened.Session;
            _code = opened.OrderCode;

            var enabled = ComputeEnabledMethods();
            if (enabled.Count == 0)
                throw new InvalidOperationException("Không có phương thức thanh toán khả dụng. Hãy kiểm tra cấu hình thanh toán.");

            _mode = _operatorSelectedMethod ?? enabled[0].Method;

            if (opened.Recovered && _operatorSelectedMethod is null)
            {
                var unresolved = _paymentSession.Lines.FirstOrDefault(line =>
                    line.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown);
                var recoveredQr = _paymentSession.Lines.FirstOrDefault(line => line.Method == PaymentMethod.QrTransfer
                    && line.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown or PaymentLineStatus.Succeeded);

                if (RecoveringSplit && SplitAvailable && recoveredQr is not null)
                {
                    _mode = CheckoutTenderOption.Split;
                    _cashAllocationText = (_paymentSession.Total - recoveredQr.Amount).ToString(CultureInfo.InvariantCulture);
                    await CashAllocationText.UpdateAsync(_ => _cashAllocationText, ct);
                }
                else if (unresolved?.Method == PaymentMethod.QrTransfer || recoveredQr?.Status == PaymentLineStatus.Succeeded)
                {
                    _mode = CheckoutTenderOption.Qr;
                }
                else if (unresolved?.Method == PaymentMethod.Card)
                {
                    _mode = CheckoutTenderOption.Card;
                }

                _recoveryMessage = opened.RecoveryMessage ?? string.Empty;
            }

            _initialized = true;
            _initializing = false;
            _initializationStage = "ready";
            await PublishSnapshotAsync(ct);

            try { _unknownOutcome = await _gateway.HasUnknownPaymentAsync(ct); }
            catch { /* Best-effort unknown-outcome probe */ }

            if (_mode == CheckoutTenderOption.Qr && _paymentSession.Status == PaymentSessionStatus.Paid
                && string.Equals(ProviderSucceededLine?.Provider, "PayOS", StringComparison.OrdinalIgnoreCase))
            {
                await ConfirmAsync(ct);
            }
            else if (HasPendingPayOsQr)
            {
                StartProviderPolling();
            }
            else if (_mode == CheckoutTenderOption.Qr && _paymentSession.Lines.Count == 0)
            {
                await CreateDynamicQrAsync(ct);
            }
            else
            {
                await PublishSnapshotAsync(ct);
            }
        }
        catch (Exception ex)
        {
            _initializationStage = "releasing-after-error";
            try { await _gateway.ReleaseHoldsAsync(null, CancellationToken.None); }
            catch { /* Preserve initialization failure */ }
            _initializing = false;
            _paymentError = "Không mở được thanh toán: " + ex.Message;
            _initializationStage = "failed";
            await PublishSnapshotAsync(ct);
        }
    }

    public async ValueTask SelectMethodAsync(CheckoutTenderOption method, CancellationToken ct = default)
    {
        if (ComputeEnabledMethods().All(x => x.Method != method)) return;

        _operatorSelectedMethod = method;

        // The payment session may still be opening; keep the choice and let initialization apply it.
        if (!_initialized)
        {
            await PublishSnapshotAsync(ct);
            return;
        }

        _mode = method;
        _paymentError = string.Empty;
        _manualConfirmed = false;
        _reference = string.Empty;
        await ManualCardConfirmed.SetAsync(false, ct);
        await CardReference.UpdateAsync(_ => string.Empty, ct);
        if (method != CheckoutTenderOption.Cash)
            _tendered = 0m;

        await PublishSnapshotAsync(ct);

        if (method == CheckoutTenderOption.Qr && _paymentSession?.Lines.Count == 0)
            await CreateDynamicQrAsync(ct);
    }

    public async ValueTask PressKeypadAsync(string key, CancellationToken ct = default)
    {
        if (_paid is not null || string.IsNullOrWhiteSpace(key)) return;
        if (!decimal.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return;
        var next = _tendered * (key.Length == 3 ? 1000m : 10m) + parsed;
        if (next <= 1_000_000_000m)
            _tendered = next;
        await PublishSnapshotAsync(ct);
    }

    public async ValueTask BackspaceKeypadAsync(CancellationToken ct = default)
    {
        if (_paid is not null) return;
        _tendered = decimal.Truncate(_tendered / 10m);
        await PublishSnapshotAsync(ct);
    }

    public async ValueTask ClearKeypadAsync(CancellationToken ct = default)
    {
        if (_paid is not null) return;
        _tendered = 0m;
        await PublishSnapshotAsync(ct);
    }

    public async ValueTask SetTenderedExactAsync(CancellationToken ct = default)
    {
        if (_paid is not null) return;
        _tendered = PaymentRemaining;
        await PublishSnapshotAsync(ct);
    }

    public async ValueTask SetTenderedAmountAsync(decimal amount, CancellationToken ct = default)
    {
        if (_paid is not null) return;
        _tendered = Math.Max(0m, Math.Min(1_000_000_000m, amount));
        await PublishSnapshotAsync(ct);
    }

    public async ValueTask SetSplitInputsAsync(string cashAllocationText, string splitTenderedText, CancellationToken ct = default)
    {
        _cashAllocationText = cashAllocationText;
        _splitTenderedText = splitTenderedText;
        await CashAllocationText.UpdateAsync(_ => _cashAllocationText, ct);
        await SplitTenderedText.UpdateAsync(_ => _splitTenderedText, ct);
        await PublishSnapshotAsync(ct);
    }

    public async ValueTask SetManualCardInputsAsync(string reference, bool confirmed, CancellationToken ct = default)
    {
        _reference = reference;
        _manualConfirmed = confirmed;
        await CardReference.UpdateAsync(_ => _reference, ct);
        await ManualCardConfirmed.SetAsync(_manualConfirmed, ct);
        await PublishSnapshotAsync(ct);
    }

    public async ValueTask SetOrderNoteAsync(string note, CancellationToken ct = default)
    {
        if (_paid is not null) return;
        _note = note;
        await OrderNote.UpdateAsync(_ => _note, ct);
        await PublishSnapshotAsync(ct);
    }

    public async ValueTask ApplyDepositAsync(CancellationToken ct = default)
    {
        if (_paymentSession is null || _cartBridge.Cart.Reservation is null) return;
        try
        {
            var update = await _gateway.ApplyDepositAsync(_cartBridge.Cart, _code, ct);
            _paymentSession = update.Session;
            _paymentStatus = update.Status ?? string.Empty;
            _tendered = 0m;
            _paymentError = string.Empty;
        }
        catch (Exception ex)
        {
            _paymentError = ex.Message;
        }
        await PublishSnapshotAsync(ct);
    }

    public async ValueTask CreateDynamicQrAsync(CancellationToken ct = default)
    {
        if (_paymentSession is null || !CanUseDynamicQr || _creatingQr || _paymentSession.Lines.Count != 0
            || (_mode == CheckoutTenderOption.Split && !SplitAvailable))
            return;

        _creatingQr = true;
        _paymentError = string.Empty;
        await PublishSnapshotAsync(ct);

        try
        {
            var amount = _mode == CheckoutTenderOption.Split ? SplitQrAmount : _paymentSession.Remaining;
            if (amount <= 0m)
                throw new InvalidOperationException("Vui lòng nhập phần tiền mặt hợp lệ trước khi tạo QR.");
            var update = await _gateway.CreateQrAsync(_cartBridge.Cart, _code, amount, ct);
            _paymentSession = update.Session;
            _transientProviderQrPayload = update.TransientQrPayload ?? string.Empty;
            _paymentStatus = update.Status ?? string.Empty;
            if (HasPendingPayOsQr)
                StartProviderPolling();
        }
        catch (CheckoutOperationException ex)
        {
            if (ex.Session is not null) _paymentSession = ex.Session;
            _paymentError = ex.Message;
        }
        catch (Exception ex)
        {
            _paymentError = ex.Message;
        }
        finally
        {
            _creatingQr = false;
            await PublishSnapshotAsync(ct);
        }
    }

    public async ValueTask CreateIntegratedEdcAsync(CancellationToken ct = default)
    {
        if (_paymentSession is null) return;
        _paymentError = string.Empty;
        try
        {
            var update = await _gateway.CreateEdcAsync(_cartBridge.Cart, _code, ct);
            _paymentSession = update.Session;
            _paymentStatus = update.Status ?? string.Empty;
        }
        catch (Exception ex)
        {
            _paymentError = ex.Message;
        }
        await PublishSnapshotAsync(ct);
    }

    public ValueTask CheckProviderStatusAsync(CancellationToken ct = default)
        => CheckProviderStatusInternalAsync(automatic: false, ct);

    public async ValueTask CheckOutcomeAsync(CancellationToken ct = default)
    {
        if (_checkingOutcome) return;
        _checkingOutcome = true;
        _paymentError = string.Empty;
        await PublishSnapshotAsync(ct);

        try
        {
            var recovered = await _gateway.ReconcileUnknownPaymentAsync(ct);
            if (recovered is null)
            {
                _paymentError = "Chưa tìm thấy kết quả đã ghi nhận cho yêu cầu này. Không thu lại tiền; liên hệ hỗ trợ để đối soát.";
                return;
            }

            _unknownOutcome = false;
            _paid = recovered;
            _paymentSession = recovered.Session;
            _paymentStatus = $"Đã thanh toán đơn {recovered.OrderCode}.";
            if (!string.IsNullOrWhiteSpace(recovered.Warning))
                _printWarning = recovered.Warning;
        }
        catch (Exception ex)
        {
            _paymentError = $"Không kiểm tra được kết quả thanh toán: {ex.Message}";
        }
        finally
        {
            _checkingOutcome = false;
            await PublishSnapshotAsync(ct);
        }
    }

    public async ValueTask ConfirmAsync(CancellationToken ct = default)
    {
        await ValidateCartInternalAsync();
        if (!CanConfirm)
        {
            await PublishSnapshotAsync(ct);
            return;
        }

        _saving = true;
        _paymentError = string.Empty;
        await PublishSnapshotAsync(ct);

        if (_paid is null)
        {
            _printWarning = string.Empty;
            _requiresTableReconciliation = false;
            try
            {
                var tender = _mode switch
                {
                    CheckoutTenderOption.Cash => CheckoutTender.Cash,
                    CheckoutTenderOption.Qr => CheckoutTender.Qr,
                    CheckoutTenderOption.Card => CheckoutTender.Card,
                    _ => CheckoutTender.Split
                };
                _paid = await _gateway.CommitAsync(_cartBridge.Cart, new CheckoutConfirmRequest(
                    _code, tender, _tendered, CashAllocation, SplitTendered, _reference, _note, _manualConfirmed), ct);
                _requiresTableReconciliation = _paid.TableNeedsReconciliation;
                _printWarning = _paid.Warning ?? string.Empty;
                _paymentStatus = $"Đã thanh toán đơn {_paid.OrderCode}.";
                _paymentSession = _paid.Session;
            }
            catch (CheckoutOperationException ex) when (ex.OutcomeUnknown)
            {
                _unknownOutcome = true;
                _paymentError = $"Không hoàn tất được thanh toán: {ex.Message}";
                _paid = null;
                _saving = false;
                await PublishSnapshotAsync(ct);
                return;
            }
            catch (IOException ex)
            {
                _unknownOutcome = true;
                _paymentError = $"Không rõ kết quả thanh toán: {ex.Message}";
                _paid = null;
                _saving = false;
                await PublishSnapshotAsync(ct);
                return;
            }
            catch (Exception ex)
            {
                _paymentError = $"Không hoàn tất được thanh toán: {ex.Message}";
                _paid = null;
                _saving = false;
                await PublishSnapshotAsync(ct);
                return;
            }
        }

        CheckoutReceiptResult receipt;
        try
        {
            receipt = await _gateway.CompleteAsync(_paid.OrderCode, ct);
        }
        catch (Exception)
        {
            _printWarning = "Đơn đã lưu nhưng chưa hoàn tất bill/hóa đơn. Kiểm tra lịch sử; không thu tiền lần hai.";
            _saving = false;
            await PublishSnapshotAsync(ct);
            return;
        }

        if (!receipt.Succeeded)
        {
            _printWarning = string.IsNullOrWhiteSpace(_printWarning)
                ? receipt.Warning ?? string.Empty
                : $"{_printWarning} {receipt.Warning}".Trim();
            _saving = false;
            await PublishSnapshotAsync(ct);
            return;
        }

        if (receipt.PrintStatusIsAdditive)
        {
            _printWarning = string.IsNullOrWhiteSpace(_printWarning)
                ? receipt.PrintStatus ?? string.Empty
                : $"{_printWarning} {receipt.PrintStatus}".Trim();
        }
        else if (string.IsNullOrEmpty(_printWarning))
        {
            _printWarning = receipt.PrintStatus ?? string.Empty;
        }

        _invoiceStatus = receipt.InvoiceStatus ?? string.Empty;
        _cartBridge.Clear();
        _saving = false;
        await PublishSnapshotAsync(ct);

        if (!_requiresTableReconciliation && receipt.CanLeaveAutomatically && _navigation is not null)
            await _navigation.ResolveAndNavigateAsync("/");
    }

    public async ValueTask BackToSalesAsync(CancellationToken ct = default)
    {
        StopPolling();
        if (!_initialized && _paymentSession is null)
        {
            if (_navigation is not null)
                await _navigation.ResolveAndNavigateAsync("/");
            return;
        }

        try
        {
            await _gateway.ReleaseAsync(_cartBridge.Cart, string.IsNullOrEmpty(_code) ? null : _code, ct);
            if (_navigation is not null)
                await _navigation.ResolveAndNavigateAsync("/");
        }
        catch (Exception ex)
        {
            _paymentError = ex.Message;
            await PublishSnapshotAsync(ct);
        }
    }

    private async ValueTask CheckProviderStatusInternalAsync(bool automatic, CancellationToken ct)
    {
        if (_checkingProvider) return;
        var attempt = ProviderPendingAttempt;
        if (_paymentSession is null || attempt is null) return;

        _checkingProvider = true;
        _paymentError = string.Empty;
        await PublishSnapshotAsync(ct);

        try
        {
            var update = await _gateway.CheckProviderAsync(_cartBridge.Cart, _code, ct);
            _paymentSession = update.Session;
            _paymentStatus = update.Status ?? string.Empty;
            if (!_disposed && _mode == CheckoutTenderOption.Qr
                && string.Equals(ProviderSucceededLine?.Provider, "PayOS", StringComparison.OrdinalIgnoreCase)
                && _paymentSession.Status == PaymentSessionStatus.Paid && _paid is null)
            {
                await ConfirmAsync(ct);
            }
        }
        catch (Exception ex)
        {
            _paymentError = ex.Message;
            if (automatic)
                StopPolling();
        }
        finally
        {
            _checkingProvider = false;
            await PublishSnapshotAsync(ct);
        }
    }

    private void StartProviderPolling()
    {
        StopPolling();
        _pollingCts = new CancellationTokenSource();
        _ = PollProviderAsync(_pollingCts.Token);
    }

    private void StopPolling()
    {
        _pollingCts?.Cancel();
        _pollingCts?.Dispose();
        _pollingCts = null;
    }

    private async Task PollProviderAsync(CancellationToken cancellationToken)
    {
        var delay = TimeSpan.FromSeconds(2);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await Task.Delay(delay, cancellationToken);
                if (_disposed || !HasPendingPayOsQr) return;
                await CheckProviderStatusInternalAsync(automatic: true, cancellationToken);
                if (_disposed || !HasPendingPayOsQr) return;
                delay = TimeSpan.FromSeconds(Math.Min(delay.TotalSeconds * 2, 15));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
    }

    private async Task ValidateCartInternalAsync()
    {
        if (_cartBridge.Cart.IsEmpty)
        {
            _cartValidationError = string.Empty;
            return;
        }

        var result = _cartBridge.Cart.ValidateAgainstCatalog(
            await _products.SellableAsync(),
            await _optionGroups.AllAsync(),
            await _optionAssignments.AllAsync(),
            await _combos.SellableAsync());
        _cartValidationError = result.Success ? string.Empty : result.Error ?? "Giỏ hàng không hợp lệ.";
    }

    private decimal PaymentRemaining => _paymentSession?.Remaining ?? _cartBridge.Cart.Total;
    private bool CashSettled => Payment.IsSettled(_tendered, PaymentRemaining);
    private decimal ChangeDue => _tendered > PaymentRemaining ? _tendered - PaymentRemaining : 0m;
    private decimal CashAllocation => decimal.TryParse(_cashAllocationText, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : 0m;
    private decimal SplitTendered => decimal.TryParse(_splitTenderedText, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : 0m;

    private decimal SplitQrAmount
    {
        get
        {
            var existingQr = _paymentSession?.Lines.FirstOrDefault(line => line.Method == PaymentMethod.QrTransfer
                && line.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown or PaymentLineStatus.Succeeded);
            return existingQr?.Amount ?? (CashAllocation > 0m && CashAllocation < PaymentRemaining ? PaymentRemaining - CashAllocation : 0m);
        }
    }

    private decimal SplitChangeDue => SplitTendered > CashAllocation && CashAllocation > 0m ? SplitTendered - CashAllocation : 0m;

    private bool RecoveringSplit => _paymentSession is { } session && session.Lines.Any(line =>
        (line.Method == PaymentMethod.QrTransfer && line.Amount < session.Total)
        || (line.Method == PaymentMethod.Cash && session.Lines.Any(qr => qr.Method == PaymentMethod.QrTransfer)));

    private bool SplitAvailable => _settings.IsEnabled(PaymentMethod.Combined) && (_capabilities.SplitFeatureEnabled || RecoveringSplit);
    private bool ManualReady => _manualConfirmed && !string.IsNullOrWhiteSpace(_reference);
    private bool CanUseDynamicQr => _initialized && _capabilities.QrAvailable;

    private PaymentLine? ProviderPendingLine => _paymentSession?.Lines.FirstOrDefault(line =>
        line.Method == (_mode == CheckoutTenderOption.Card ? PaymentMethod.Card : PaymentMethod.QrTransfer)
        && line.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown);

    private PaymentAttempt? ProviderPendingAttempt => ProviderPendingLine?.Attempts.LastOrDefault(attempt =>
        attempt.Status is PaymentAttemptStatus.Pending or PaymentAttemptStatus.Unknown);

    private bool HasPendingPayOsQr => ProviderPendingLine?.Method == PaymentMethod.QrTransfer
        && string.Equals(ProviderPendingAttempt?.Provider, "PayOS", StringComparison.OrdinalIgnoreCase);

    private PaymentLine? ProviderSucceededLine => _paymentSession?.Lines.FirstOrDefault(line =>
        line.Method == (_mode == CheckoutTenderOption.Card ? PaymentMethod.Card : PaymentMethod.QrTransfer)
        && line.Status == PaymentLineStatus.Succeeded && line.ConfirmationSource == PaymentConfirmationSource.Provider);

    private string ProviderQrPayload => !string.IsNullOrWhiteSpace(_transientProviderQrPayload)
        ? _transientProviderQrPayload
        : ProviderPendingAttempt?.SafeMetadata.TryGetValue("qrPayload", out var payload) == true ? payload : string.Empty;

    private bool SplitReady => CashAllocation > 0m && SplitTendered >= CashAllocation
        && _paymentSession is { Status: PaymentSessionStatus.PartiallyPaid } session
        && session.Remaining == CashAllocation
        && ProviderSucceededLine is { } qrLine
        && qrLine.Attempts.Any(attempt => attempt.Status == PaymentAttemptStatus.Succeeded
            && attempt.Verification != PaymentVerificationLevel.Unverified
            && !string.IsNullOrWhiteSpace(attempt.ProviderTransactionId))
        && CashAllocation + qrLine.Amount == session.Total;

    private bool CanConfirm => _initialized && !_cartBridge.Cart.IsEmpty && !_saving && string.IsNullOrEmpty(_cartValidationError)
        && (_paid is not null || (_paymentSession is not null && (_mode switch
        {
            CheckoutTenderOption.Cash => CashSettled,
            CheckoutTenderOption.Split => SplitAvailable && SplitReady,
            CheckoutTenderOption.Card when _settings.CardMode == EdcMode.Integrated => _paymentSession.Status == PaymentSessionStatus.Paid,
            CheckoutTenderOption.Qr => _paymentSession.Status == PaymentSessionStatus.Paid,
            CheckoutTenderOption.Card => ManualReady,
            _ => false
        })));

    private IImmutableList<CheckoutMethodChoice> ComputeEnabledMethods()
    {
        var all = new (CheckoutTenderOption Option, string Label, string Glyph)[]
        {
            (CheckoutTenderOption.Cash, "Tiền mặt", "\uE8C7"),
            (CheckoutTenderOption.Qr, "QR PayOS", "\uED14"),
            (CheckoutTenderOption.Card, "Thẻ", "\uE8C7"),
            (CheckoutTenderOption.Split, "Kết hợp", "\uE8AB")
        };

        return all.Where(item =>
                (item.Option != CheckoutTenderOption.Split || SplitAvailable)
                && _settings.IsEnabled(ToPaymentMethod(item.Option))
                && !(item.Option is CheckoutTenderOption.Qr or CheckoutTenderOption.Split && !_capabilities.QrAvailable)
                && !(item.Option == CheckoutTenderOption.Card && _settings.CardMode == EdcMode.Integrated && !_capabilities.IntegratedEdcAvailable))
            .Select(item => new CheckoutMethodChoice(
                item.Option,
                item.Label,
                item.Glyph,
                MethodHint(item.Option),
                item.Option == _mode))
            .ToImmutableList();
    }

    private string MethodHint(CheckoutTenderOption method) => method switch
    {
        CheckoutTenderOption.Card when _settings.CardMode == EdcMode.Integrated => "Số tiền và mã đơn được gửi tự động đến máy EDC.",
        CheckoutTenderOption.Card => "Nhập đúng số tiền trên máy EDC độc lập.",
        CheckoutTenderOption.Cash => "Nhập số tiền khách đưa bằng bàn phím nhanh bên dưới.",
        _ => "Tạo QR PayOS theo đơn và chờ xác minh tự động."
    };

    private string ConfirmGuidanceText() => _mode switch
    {
        CheckoutTenderOption.Cash => "Nhập đủ tiền khách đưa.",
        CheckoutTenderOption.Qr => "Chờ PayOS tạo QR và xác minh thanh toán.",
        CheckoutTenderOption.Split => "Nhập phần tiền mặt, tạo QR cho phần còn lại và chờ PayOS xác minh.",
        _ => "Nhập mã duyệt và xác nhận máy EDC đã báo thành công."
    };

    private static PaymentMethod ToPaymentMethod(CheckoutTenderOption option) => option switch
    {
        CheckoutTenderOption.Qr => PaymentMethod.QrTransfer,
        CheckoutTenderOption.Card => PaymentMethod.Card,
        CheckoutTenderOption.Split => PaymentMethod.Combined,
        _ => PaymentMethod.Cash
    };

    private CheckoutStateSnapshot BuildSnapshot()
    {
        var enabled = ComputeEnabledMethods();
        var selectedLabel = enabled.FirstOrDefault(x => x.Method == _mode)?.Label ?? "Tiền mặt";
        var canLeave = _initialized || _initializationStage == "failed";
        var qrPayload = ProviderQrPayload;
        var canApplyDeposit = _initialized && _paid is null && _cartBridge.Cart.Reservation is not null
            && (_paymentSession?.Lines.All(l => l.Method != PaymentMethod.DepositCredit) ?? false);

        return new CheckoutStateSnapshot(
            Initialized: _initialized,
            Initializing: _initializing,
            Saving: _saving,
            CheckingProvider: _checkingProvider,
            CreatingQr: _creatingQr,
            CheckingOutcome: _checkingOutcome,
            UnknownOutcome: _unknownOutcome,
            CanLeave: canLeave,
            CanConfirm: CanConfirm,
            IsPaid: _paid is not null,
            RequiresTableReconciliation: _requiresTableReconciliation,
            OrderCode: _code,
            PaidOrderCode: _paid?.OrderCode ?? string.Empty,
            InitializationStage: _initializationStage,
            SelectedMode: _mode,
            SelectedModeLabel: selectedLabel,
            MethodHint: MethodHint(_mode),
            ShowCashSection: _mode == CheckoutTenderOption.Cash,
            ShowQrSection: _mode == CheckoutTenderOption.Qr,
            ShowCardSection: _mode == CheckoutTenderOption.Card,
            ShowSplitSection: _mode == CheckoutTenderOption.Split,
            ShowIntegratedCardButton: _mode == CheckoutTenderOption.Card && _settings.CardMode == EdcMode.Integrated,
            ShowManualCardFields: _mode == CheckoutTenderOption.Card && _settings.CardMode != EdcMode.Integrated,
            CanApplyDeposit: canApplyDeposit,
            HasPendingPayOsQr: HasPendingPayOsQr,
            HasProviderQrPayload: !string.IsNullOrWhiteSpace(qrPayload),
            ProviderQrPayload: qrPayload,
            PaymentRemaining: PaymentRemaining,
            PaymentRemainingFormatted: Money.Format(PaymentRemaining),
            TenderedAmount: _tendered,
            TenderedFormatted: Money.Format(_tendered),
            ChangeDue: ChangeDue,
            ChangeDueFormatted: Money.Format(ChangeDue),
            CashSettled: CashSettled,
            SplitQrAmount: SplitQrAmount,
            SplitQrAmountFormatted: Money.Format(SplitQrAmount),
            SplitChangeDue: SplitChangeDue,
            SplitChangeDueFormatted: Money.Format(SplitChangeDue),
            ConfirmButtonText: _saving ? "Đang xử lý..." : _paid is null ? "Xác nhận thanh toán" : "In lại",
            ConfirmGuidance: (!CanConfirm && !_saving && _paid is null && string.IsNullOrEmpty(_cartValidationError)) ? ConfirmGuidanceText() : string.Empty,
            RecoveryMessage: _recoveryMessage,
            PaymentStatus: _paymentStatus,
            PrintWarning: _printWarning,
            InvoiceStatus: _invoiceStatus,
            PaymentError: _paymentError,
            CartValidationError: _cartValidationError,
            EnabledMethods: enabled);
    }

    private ValueTask PublishSnapshotAsync(CancellationToken ct = default)
        => View.UpdateAsync(_ => BuildSnapshot(), ct);

    private void OnCartSnapshotChanged(CartSnapshot snapshot)
    {
        _ = Cart.UpdateAsync(_ => snapshot);
        _ = PublishSnapshotAsync();
    }

    public void Dispose()
    {
        _disposed = true;
        StopPolling();
        _cartBridge.SnapshotChanged -= OnCartSnapshotChanged;
    }
}
