using System.Text.Json;
using Pos.Core;

namespace Pos.App;

public static partial class MauiProgram
{
    private static IDisposable RegisterLanClient(MauiAppBuilder builder)
    {
        builder.Services.AddSingleton(_ => new ConfiguredLanClient(Environment.GetCommandLineArgs()));
        builder.Services.AddSingleton<ILanSessionClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanSessionReadClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanLicenseClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanBusinessClient>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanClientEnrollment>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanClientEnrollmentReset>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanUnauthorizedNotifier>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanCheckoutPaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanQrPaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanCashPaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanReleasePaymentIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanBillEditIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanDraftBillIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanCheckoutPreparationIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanPreparedSettlementIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
    builder.Services.AddSingleton<ILanPreparedDepositIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
    builder.Services.AddSingleton<ILanSessionQrIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
    builder.Services.AddSingleton<ILanSessionQrSettlementIntentStore>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        builder.Services.AddSingleton<ILanServiceInvoker>(sp => sp.GetRequiredService<ConfiguredLanClient>());
        // Shared remote service layer: every page and component is the Server's own; each service contract
        // they use is a pinned-HTTPS proxy executed by the Server for this bearer's actor.
        LanRemoteServiceRegistration.AddRemoteServices(builder.Services);
        builder.Services.AddSingleton<IPosSession, LanClientPosSession>();
        // Shared pages, but saves carry intent only: generic remote IOpenBillStore.SaveAsync
        // must never be used to persist the Client's provisional prices or totals.
        builder.Services.AddSingleton<ISalesBillWorkspace, LanSalesBillWorkspace>();
        builder.Services.AddSingleton<ISalesOrderCodeIssuer, OrderStoreCodeIssuer>();
        builder.Services.AddSingleton<CustomerLookupService>();
        builder.Services.AddSingleton<CustomerPurchaseHistoryService>();
        builder.Services.AddSingleton<CouponService>();
        builder.Services.AddSingleton<PromotionEvaluationService>();
        builder.Services.AddSingleton(sp => new WorkforceReportService(
            sp.GetRequiredService<IWorkforceStore>(), sp.GetRequiredService<IOrderStore>()));
        builder.Services.AddSingleton(sp => new CatalogAdministration(
            sp.GetRequiredService<ICategoryStore>(), sp.GetRequiredService<IOptionGroupStore>(),
            sp.GetRequiredService<IProductOptionAssignmentStore>(), sp.GetRequiredService<IComboStore>(),
            sp.GetRequiredService<IProductStore>()));
        // Payment keeps the Server-authoritative prepare/settle protocol with durable intents.
        builder.Services.AddTransient<ICheckoutGateway, LanCheckoutGateway>();
        builder.Services.AddSingleton<LanDraftBillWorkflow>();
        builder.Services.AddSingleton<ILicenseStatusSource, LanClientLicenseStatusSource>();
        builder.Services.AddSingleton<IPosAppRuntime, LanClientPosAppRuntime>();
        builder.Services.AddSingleton<E2eStartupOptions>();

        LanClientServiceBoundary.Validate(builder.Services);
        return EmptyDisposable.Instance;
    }
}

/// <summary>Process-local pinned transport with device-protected enrolment preferences.</summary>
internal sealed class EmptyDisposable : IDisposable
{
    public static readonly EmptyDisposable Instance = new();
    private EmptyDisposable() { }
    public void Dispose() { }
}

internal sealed partial class ConfiguredLanClient : ILanSessionClient, ILanSessionReadClient, ILanLicenseClient, ILanBusinessClient,
    ILanServiceInvoker, ILanClientEnrollment, ILanUnauthorizedNotifier, ILanCashPaymentIntentStore, ILanCheckoutPaymentIntentStore, ILanReleasePaymentIntentStore, ILanBillEditIntentStore, ILanDraftBillIntentStore, IDisposable
{
    private const string EndpointKey = "pos.lan.client.endpoint.v1";
    private const string PinKey = "pos.lan.client.pin.v1";
    private const string CashIntentKey = "pos.lan.client.cash-intent.v1";
    private const string ReleaseIntentKey = "pos.lan.client.release-payment-intent.v1";
    private const string BillEditIntentKey = "pos.lan.client.bill-edit-intent.v1";
    private const int CashIntentPayloadVersion = 1;
    private const int ReleaseIntentPayloadVersion = 1;
    private const int BillEditIntentPayloadVersion = 2;
    private const int MaxCashIntentPayloadLength = 4096;
    private const int MaxReleaseIntentPayloadLength = 2048;
    private const int MaxBillEditIntentPayloadLength = 4096;
    private static readonly JsonSerializerOptions CashIntentJson = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions ReleaseIntentJson = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly ISecureStorage? _billEditStorage;
    private ISecureStorage BillEditStorage => _billEditStorage ?? SecureStorage.Default;
    private readonly string? _argumentEndpoint;
    private readonly string? _argumentPin;
    private LanPinnedClient? _inner;
    private bool _loaded;
    public event Action? Unauthorized;

    internal ConfiguredLanClient(IEnumerable<string> arguments, ISecureStorage? billEditStorage = null)
    {
        _billEditStorage = billEditStorage;
        var args = arguments.ToArray();
#if DEBUG
        if (args.Any(argument => argument.Equals("--e2e-reset-lan-cash-intent", StringComparison.OrdinalIgnoreCase)))
            SecureStorage.Default.Remove(CashIntentKey);
        // Test-only: lets a native run start from an unenrolled device. Never exposed in Release builds.
        if (args.Contains("--e2e-reset-lan-enrollment"))
        {
            (_billEditStorage ?? SecureStorage.Default).Remove(EndpointKey);
            (_billEditStorage ?? SecureStorage.Default).Remove(PinKey);
        }
        if (args.Contains("--e2e-reset-lan-checkout-intent"))
        {
            (_billEditStorage ?? SecureStorage.Default).Remove(CheckoutIntentKey);
            (_billEditStorage ?? SecureStorage.Default).Remove(CheckoutPrepareIntentKey);
            (_billEditStorage ?? SecureStorage.Default).Remove(CheckoutSettleIntentKey);
            (_billEditStorage ?? SecureStorage.Default).Remove(CheckoutDepositIntentKey);
            (_billEditStorage ?? SecureStorage.Default).Remove(CheckoutSessionQrIntentKey);
            (_billEditStorage ?? SecureStorage.Default).Remove(CheckoutSessionQrSettlementIntentKey);
        }
        if (args.Contains("--e2e-reset-lan-bill-edit-intent"))
            (_billEditStorage ?? SecureStorage.Default).Remove(BillEditIntentKey);
        // These two keys are the ones a scenario most easily leaves behind, and a leftover intent naming another
        // server correctly blocks checkout ("Yêu cầu thuộc máy chủ/chứng chỉ khác"). MAUI SecureStorage is per OS
        // user, so every native scenario that wants a clean device must be able to clear them explicitly.
        if (args.Contains("--e2e-reset-lan-draft-intent"))
            (_billEditStorage ?? SecureStorage.Default).Remove(ConfiguredLanClient.DraftIntentKey);
        if (args.Contains("--e2e-reset-lan-qr-intent"))
            (_billEditStorage ?? SecureStorage.Default).Remove(ConfiguredLanClient.QrIntentKey);
#endif
        _argumentEndpoint = Read(args, "--lan-server=");
        _argumentPin = Read(args, "--lan-cert-sha256=");
        if ((_argumentEndpoint is null) != (_argumentPin is null))
            throw new InvalidOperationException("LAN Client requires both --lan-server and --lan-cert-sha256.");
        if (_argumentEndpoint is not null) _inner = Attach(Create(_argumentEndpoint, _argumentPin!));
    }

    public async Task<bool> IsConfiguredAsync(CancellationToken cancellationToken = default) =>
        await InnerAsync(cancellationToken).ConfigureAwait(false) is not null;

    public async Task<(bool Success, string? Error)> ConfigureAsync(string endpoint, string certificateSha256,
        CancellationToken cancellationToken = default)
    {
        LanPinnedClient candidate;
        try { candidate = Create(endpoint, certificateSha256); }
        catch (ArgumentException) { return (false, "Địa chỉ HTTPS hoặc mã xác nhận máy chủ không hợp lệ."); }
        try
        {
            if (!await candidate.HealthAsync(cancellationToken).ConfigureAwait(false))
            { candidate.Dispose(); return (false, "Máy chủ không tương thích hoặc chưa sẵn sàng."); }
            await SecureStorage.Default.SetAsync(EndpointKey, candidate.Endpoint.ToString()).ConfigureAwait(false);
            await SecureStorage.Default.SetAsync(PinKey, certificateSha256.Trim()).ConfigureAwait(false);
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                DisposeInner();
                _inner = Attach(candidate);
                _loaded = true;
            }
            finally { _gate.Release(); }
            return (true, null);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested &&
            error is HttpRequestException or OperationCanceledException or IOException)
        {
            candidate.Dispose();
            return (false, "Không thể xác nhận máy chủ bằng kết nối và mã đã nhập.");
        }
    }

    public async Task<bool> HealthAsync(CancellationToken cancellationToken = default) =>
        await Delegate(false, x => x.HealthAsync(cancellationToken), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Shared remote service layer. The enrolment gate is held only while resolving the transport so
    /// that independent page reads run concurrently, as they do against the Server's own stores.
    /// </summary>
    public async Task<JsonElement?> InvokeServiceAsync(LanServiceCall call, CancellationToken cancellationToken = default)
    {
        var inner = await InnerAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new UnauthorizedAccessException("Máy này chưa được ghép với máy chủ POS.");
        return await inner.InvokeServiceAsync(call, cancellationToken).ConfigureAwait(false);
    }
    public async Task<bool> LoginAsync(string username, string password, CancellationToken cancellationToken = default) =>
        await Delegate(false, x => x.LoginAsync(username, password, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanSessionSnapshot?> SessionAsync(CancellationToken cancellationToken = default)
    {
        var result = await ReadSessionAsync(cancellationToken).ConfigureAwait(false);
        return result.Status == LanSessionReadStatus.Authenticated ? result.Snapshot : null;
    }
    public async Task<LanSessionReadResult> ReadSessionAsync(CancellationToken cancellationToken = default) =>
        await UseInnerAsync(LanSessionReadResult.Unauthorized(), x => x.ReadSessionAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LicenseStatus?> LicenseAsync(CancellationToken cancellationToken = default) =>
        await Delegate<LicenseStatus?>(null, x => x.LicenseAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanWorkspaceSnapshot?> WorkspaceSnapshotAsync(CancellationToken cancellationToken = default) =>
        await Delegate<LanWorkspaceSnapshot?>(null, x => x.WorkspaceSnapshotAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanWorkspaceEventPage?> WorkspaceEventsAsync(string? epoch, long afterSequence, int limit = 64,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanWorkspaceEventPage?>(null, x => x.WorkspaceEventsAsync(epoch, afterSequence, limit, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanTablesSnapshot?> TablesAsync(CancellationToken cancellationToken = default) =>
        await Delegate<LanTablesSnapshot?>(null, x => x.TablesAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanMenuSnapshot?> MenuAsync(CancellationToken cancellationToken = default) =>
        await Delegate<LanMenuSnapshot?>(null, x => x.MenuAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanSalesCatalogSnapshot?> SalesCatalogAsync(CancellationToken cancellationToken = default) =>
        await Delegate<LanSalesCatalogSnapshot?>(null, x => x.SalesCatalogAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanActiveBillsSnapshot?> ActiveBillsAsync(CancellationToken cancellationToken = default) =>
        await Delegate<LanActiveBillsSnapshot?>(null, x => x.ActiveBillsAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanActiveBillCursorSnapshot?> ActiveBillCursorAsync(CancellationToken cancellationToken = default) =>
        await Delegate<LanActiveBillCursorSnapshot?>(null, x => x.ActiveBillCursorAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEventPage?> BillEventsAsync(string? epoch, long afterSequence,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEventPage?>(null, x => x.BillEventsAsync(epoch, afterSequence, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanSalesBillSnapshot?> SalesBillSnapshotAsync(string id, CancellationToken cancellationToken = default) =>
        await Delegate<LanSalesBillSnapshot?>(null, x => x.SalesBillSnapshotAsync(id, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillDetail?> BillDetailAsync(string id, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillDetail?>(null, x => x.BillDetailAsync(id, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanTableReservationResult?> ReserveTableAsync(LanReserveTableCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanTableReservationResult?>(null, x => x.ReserveTableAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanTableReservationResult?> MoveTableReservationAsync(LanMoveTableReservationCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanTableReservationResult?>(null, x => x.MoveTableReservationAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanTableReservationResult?> ReleaseTableReservationAsync(LanReleaseTableReservationCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanTableReservationResult?>(null, x => x.ReleaseTableReservationAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanTableReservationResult?> FindTableReservationAsync(Guid reservationId, CancellationToken cancellationToken = default) =>
        await Delegate<LanTableReservationResult?>(null, x => x.FindTableReservationAsync(reservationId, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanTableReservationResult?> FindCurrentTableReservationAsync(CancellationToken cancellationToken = default) =>
        await Delegate<LanTableReservationResult?>(null, x => x.FindCurrentTableReservationAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanDraftBillResult?> SaveDraftBillAsync(LanSaveDraftBillCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanDraftBillResult?>(null, x => x.SaveDraftBillAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanDraftBillResult?> FindDraftBillReceiptAsync(LanSaveDraftBillCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanDraftBillResult?>(null, x => x.FindDraftBillReceiptAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanCreateBillResult?> CreatePlainBillAsync(LanCreatePlainBillCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanCreateBillResult?>(null, x => x.CreatePlainBillAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanCreateBillResult?> FindCommittedPlainBillAsync(LanCreatePlainBillCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanCreateBillResult?>(null, x => x.FindCommittedPlainBillAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> ChangeBillQuantityAsync(LanChangeBillQuantityCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.ChangeBillQuantityAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> FindCommittedBillQuantityAsync(LanChangeBillQuantityCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.FindCommittedBillQuantityAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> ChangeBillLineNoteAsync(LanChangeBillLineNoteCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.ChangeBillLineNoteAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> FindCommittedBillLineNoteAsync(LanChangeBillLineNoteCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.FindCommittedBillLineNoteAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> AddBillLineAsync(LanAddBillLineCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.AddBillLineAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> FindCommittedBillLineAdditionAsync(LanAddBillLineCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.FindCommittedBillLineAdditionAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> RemoveBillLineAsync(LanRemoveBillLineCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.RemoveBillLineAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanSplitBillResult?> SplitBillAsync(LanSplitBillCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanSplitBillResult?>(null, x => x.SplitBillAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanSplitBillResult?> FindCommittedBillSplitAsync(LanSplitBillCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanSplitBillResult?>(null, x => x.FindCommittedBillSplitAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanMergeBillResult?> MergeBillAsync(LanMergeBillCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanMergeBillResult?>(null, x => x.MergeBillAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanMergeBillResult?> FindCommittedBillMergeAsync(LanMergeBillCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanMergeBillResult?>(null, x => x.FindCommittedBillMergeAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanTransferBillResult?> TransferBillAsync(LanTransferBillCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanTransferBillResult?>(null, x => x.TransferBillAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanTransferBillResult?> FindCommittedBillTransferAsync(LanTransferBillCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanTransferBillResult?>(null, x => x.FindCommittedBillTransferAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanVoidFinalLineResult?> VoidFinalLineAsync(LanVoidFinalLineCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanVoidFinalLineResult?>(null, x => x.VoidFinalLineAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanVoidFinalLineResult?> FindCommittedFinalLineVoidAsync(LanVoidFinalLineCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanVoidFinalLineResult?>(null, x => x.FindCommittedFinalLineVoidAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> FindCommittedBillLineRemovalAsync(LanRemoveBillLineCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.FindCommittedBillLineRemovalAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> ChangeBillLineOptionsAsync(LanChangeBillLineOptionsCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.ChangeBillLineOptionsAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanBillEditResult?> FindCommittedBillLineOptionsAsync(LanChangeBillLineOptionsCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanBillEditResult?>(null, x => x.FindCommittedBillLineOptionsAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanLockBillResult?> LockBillAsync(LanLockBillCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanLockBillResult?>(null, x => x.LockBillAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanLockBillResult?> FindCommittedBillLockAsync(LanLockBillCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanLockBillResult?>(null, x => x.FindCommittedBillLockAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanCashPaymentResult?> PayCashAsync(LanCashPaymentCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanCashPaymentResult?>(null, x => x.PayCashAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanCashPaymentResult?> FindCommittedCashPaymentAsync(LanCashPaymentCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanCashPaymentResult?>(null, x => x.FindCommittedCashPaymentAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanReleasePaymentResult?> ReleasePaymentAsync(LanReleasePaymentCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanReleasePaymentResult?>(null, x => x.ReleasePaymentAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanReleasePaymentResult?> FindCommittedReleasePaymentAsync(LanReleasePaymentCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanReleasePaymentResult?>(null, x => x.FindCommittedReleasePaymentAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanCleanTableResult?> MarkCleanAsync(LanCleanTableCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanCleanTableResult?>(null, x => x.MarkCleanAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanCleanTableResult?> FindCommittedCleanAsync(LanCleanTableCommand intent, CancellationToken cancellationToken = default) =>
        await Delegate<LanCleanTableResult?>(null, x => x.FindCommittedCleanAsync(intent, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        await UseInnerAsync<object?>(null, async x => { await x.LogoutAsync(cancellationToken).ConfigureAwait(false); return null; }, cancellationToken).ConfigureAwait(false);
    }

    public async Task SavePendingCashIntentAsync(LanCashPaymentCommand command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsValidCashCommand(command))
            throw new InvalidOperationException("Invalid LAN cash intent.");
        var existing = await LoadPendingCashIntentAsync(cancellationToken).ConfigureAwait(false);
        if (existing.Status is LanCashPaymentIntentLoadStatus.Invalid or LanCashPaymentIntentLoadStatus.ServerMismatch)
            throw new InvalidOperationException("LAN cash recovery is support-blocked; existing secure storage must not be overwritten.");
        if (existing.Command is { } pending && pending.CommandId != command.CommandId)
            throw new InvalidOperationException("A different LAN cash intent is already pending; reconcile it before saving a new intent.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false) ??
            throw new InvalidOperationException("LAN client is not configured.");
        var payload = new StoredCashIntent(CashIntentPayloadVersion, binding.Endpoint, binding.Pin, command,
            DateTimeOffset.UtcNow);
        var json = JsonSerializer.Serialize(payload, CashIntentJson);
        if (json.Length > MaxCashIntentPayloadLength)
            throw new InvalidOperationException("LAN cash intent payload is too large.");
        // SecureStorage SetAsync is awaited before the POST caller sends the command. The payload
        // contains only the immutable command and server binding, never bearer/session state.
        await SecureStorage.Default.SetAsync(CashIntentKey, json).ConfigureAwait(false);
    }

    public async Task<LanCashPaymentIntentLoadResult> LoadPendingCashIntentAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? json;
        try { json = await SecureStorage.Default.GetAsync(CashIntentKey).ConfigureAwait(false); }
        catch (Exception) { return LanCashPaymentIntentLoadResult.Invalid("Không đọc được trạng thái thanh toán LAN đã lưu. Dừng thu tiền và liên hệ hỗ trợ."); }
        if (string.IsNullOrWhiteSpace(json)) return LanCashPaymentIntentLoadResult.None();
        if (json.Length > MaxCashIntentPayloadLength)
            return LanCashPaymentIntentLoadResult.Invalid("Trạng thái thanh toán LAN đã lưu quá lớn hoặc hỏng. Dừng thu tiền và liên hệ hỗ trợ để xóa an toàn.");
        StoredCashIntent? payload;
        try { payload = JsonSerializer.Deserialize<StoredCashIntent>(json, CashIntentJson); }
        catch (JsonException) { return LanCashPaymentIntentLoadResult.Invalid("Trạng thái thanh toán LAN đã lưu không hợp lệ. Dừng thu tiền và liên hệ hỗ trợ để xóa an toàn."); }
        if (payload?.Version != CashIntentPayloadVersion || !IsValidCashCommand(payload.Command) ||
            string.IsNullOrWhiteSpace(payload.Endpoint) || string.IsNullOrWhiteSpace(payload.CertificateSha256))
            return LanCashPaymentIntentLoadResult.Invalid("Phiên bản/trạng thái thanh toán LAN đã lưu không hợp lệ. Dừng thu tiền và liên hệ hỗ trợ để xóa an toàn.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false);
        if (binding is null || !string.Equals(payload.Endpoint, binding.Value.Endpoint, StringComparison.Ordinal) ||
            !string.Equals(payload.CertificateSha256, binding.Value.Pin, StringComparison.OrdinalIgnoreCase))
            return LanCashPaymentIntentLoadResult.ServerMismatch("Yêu cầu thanh toán LAN đã lưu thuộc máy chủ/ghim chứng chỉ khác. Kết nối lại đúng máy chủ hoặc nhờ hỗ trợ đối soát trước khi xóa.");
        return LanCashPaymentIntentLoadResult.Restored(payload.Command);
    }

    public async Task ClearPendingCashIntentAsync(Guid commandId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var loaded = await LoadPendingCashIntentAsync(cancellationToken).ConfigureAwait(false);
        if (loaded.Status == LanCashPaymentIntentLoadStatus.None ||
            (loaded.Command is not null && loaded.Command.CommandId == commandId))
            SecureStorage.Default.Remove(CashIntentKey);
    }

    public async Task SavePendingReleasePaymentIntentAsync(LanReleasePaymentCommand command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsValidReleaseCommand(command)) throw new InvalidOperationException("Invalid LAN release intent.");
        var existing = await LoadPendingReleasePaymentIntentAsync(cancellationToken).ConfigureAwait(false);
        if (existing.Status is LanReleasePaymentIntentLoadStatus.Invalid or LanReleasePaymentIntentLoadStatus.ServerMismatch)
            throw new InvalidOperationException("LAN release recovery is support-blocked; existing secure storage must not be overwritten.");
        if (existing.Command is { } pending && pending.CommandId != command.CommandId)
            throw new InvalidOperationException("A different LAN release intent is already pending; reconcile it before saving a new intent.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("LAN client is not configured.");
        var payload = new StoredReleaseIntent(ReleaseIntentPayloadVersion, binding.Endpoint, binding.Pin, command, DateTimeOffset.UtcNow);
        var json = JsonSerializer.Serialize(payload, ReleaseIntentJson);
        if (json.Length > MaxReleaseIntentPayloadLength) throw new InvalidOperationException("LAN release intent payload is too large.");
        await SecureStorage.Default.SetAsync(ReleaseIntentKey, json).ConfigureAwait(false);
    }

    public async Task<LanReleasePaymentIntentLoadResult> LoadPendingReleasePaymentIntentAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? json;
        try { json = await SecureStorage.Default.GetAsync(ReleaseIntentKey).ConfigureAwait(false); }
        catch (Exception) { return LanReleasePaymentIntentLoadResult.Invalid("Không đọc được trạng thái hủy thanh toán LAN đã lưu. Dừng thao tác và liên hệ hỗ trợ."); }
        if (string.IsNullOrWhiteSpace(json)) return LanReleasePaymentIntentLoadResult.None();
        if (json.Length > MaxReleaseIntentPayloadLength) return LanReleasePaymentIntentLoadResult.Invalid("Trạng thái hủy thanh toán LAN đã lưu quá lớn hoặc hỏng. Dừng thao tác và liên hệ hỗ trợ.");
        StoredReleaseIntent? payload;
        try { payload = JsonSerializer.Deserialize<StoredReleaseIntent>(json, ReleaseIntentJson); }
        catch (JsonException) { return LanReleasePaymentIntentLoadResult.Invalid("Trạng thái hủy thanh toán LAN đã lưu không hợp lệ. Dừng thao tác và liên hệ hỗ trợ."); }
        if (payload?.Version != ReleaseIntentPayloadVersion || !IsValidReleaseCommand(payload.Command) ||
            string.IsNullOrWhiteSpace(payload.Endpoint) || string.IsNullOrWhiteSpace(payload.CertificateSha256))
            return LanReleasePaymentIntentLoadResult.Invalid("Phiên bản/trạng thái hủy thanh toán LAN đã lưu không hợp lệ. Dừng thao tác và liên hệ hỗ trợ.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false);
        if (binding is null || !string.Equals(payload.Endpoint, binding.Value.Endpoint, StringComparison.Ordinal) ||
            !string.Equals(payload.CertificateSha256, binding.Value.Pin, StringComparison.OrdinalIgnoreCase))
            return LanReleasePaymentIntentLoadResult.ServerMismatch("Yêu cầu hủy thanh toán LAN đã lưu thuộc máy chủ/ghim chứng chỉ khác. Kết nối lại đúng máy chủ hoặc nhờ hỗ trợ đối soát trước khi xóa.");
        return LanReleasePaymentIntentLoadResult.Restored(payload.Command);
    }

    public async Task ClearPendingReleasePaymentIntentAsync(Guid commandId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var loaded = await LoadPendingReleasePaymentIntentAsync(cancellationToken).ConfigureAwait(false);
        if (loaded.Status == LanReleasePaymentIntentLoadStatus.None ||
            (loaded.Command is not null && loaded.Command.CommandId == commandId))
            SecureStorage.Default.Remove(ReleaseIntentKey);
    }

    public async Task SavePendingBillEditAsync(LanBillEditIntent intent, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsValidBillEdit(intent)) throw new InvalidOperationException("Invalid LAN bill edit intent.");
        var existing = await LoadPendingBillEditAsync(cancellationToken).ConfigureAwait(false);
        if (existing.Status is LanBillEditIntentLoadStatus.Invalid or LanBillEditIntentLoadStatus.ServerMismatch ||
            existing.Intent is { } pending && !SameBillEdit(pending, intent))
            throw new InvalidOperationException("Reconcile the pending LAN bill edit before replacing it.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false) ?? throw new InvalidOperationException("LAN client is not configured.");
        var json = JsonSerializer.Serialize(new StoredBillEditIntent(BillEditIntentPayloadVersion, binding.Endpoint, binding.Pin, intent, DateTimeOffset.UtcNow), ReleaseIntentJson);
        if (json.Length > MaxBillEditIntentPayloadLength) throw new InvalidOperationException("LAN bill edit intent payload is too large.");
        await BillEditStorage.SetAsync(BillEditIntentKey, json).ConfigureAwait(false);
    }

    public async Task<LanBillEditIntentLoadResult> LoadPendingBillEditAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? json;
        try { json = await BillEditStorage.GetAsync(BillEditIntentKey).ConfigureAwait(false); }
        catch (Exception) { return new(LanBillEditIntentLoadStatus.Invalid, null, "Không đọc được yêu cầu sửa đơn đã lưu. Liên hệ hỗ trợ."); }
        if (string.IsNullOrWhiteSpace(json)) return new(LanBillEditIntentLoadStatus.None);
        if (json.Length > MaxBillEditIntentPayloadLength) return new(LanBillEditIntentLoadStatus.Invalid, null, "Yêu cầu sửa đơn quá lớn hoặc hỏng. Liên hệ hỗ trợ.");
        StoredBillEditIntent? stored;
        try { stored = JsonSerializer.Deserialize<StoredBillEditIntent>(json, ReleaseIntentJson); }
        catch (JsonException) { return new(LanBillEditIntentLoadStatus.Invalid, null, "Yêu cầu sửa đơn không hợp lệ. Liên hệ hỗ trợ."); }
        if (stored?.Version != BillEditIntentPayloadVersion || !IsValidBillEdit(stored.Intent) ||
            string.IsNullOrWhiteSpace(stored.Endpoint) || string.IsNullOrWhiteSpace(stored.CertificateSha256))
            return new(LanBillEditIntentLoadStatus.Invalid, null, "Yêu cầu sửa đơn không hợp lệ. Liên hệ hỗ trợ.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false);
        if (binding is null || !string.Equals(stored.Endpoint, binding.Value.Endpoint, StringComparison.Ordinal) ||
            !string.Equals(stored.CertificateSha256, binding.Value.Pin, StringComparison.OrdinalIgnoreCase))
            return new(LanBillEditIntentLoadStatus.ServerMismatch, null, "Yêu cầu sửa đơn thuộc máy chủ khác. Kết nối lại đúng máy chủ hoặc liên hệ hỗ trợ.");
        return new(LanBillEditIntentLoadStatus.Restored, stored.Intent);
    }

    public async Task ClearPendingBillEditAsync(Guid commandId, CancellationToken cancellationToken = default)
    {
        var loaded = await LoadPendingBillEditAsync(cancellationToken).ConfigureAwait(false);
        if (loaded.Status == LanBillEditIntentLoadStatus.None || loaded.Intent?.CommandId == commandId)
            BillEditStorage.Remove(BillEditIntentKey);
    }

    // Collection-bearing records do not compare structurally after JSON restoration.
    private static bool SameBillEdit(LanBillEditIntent left, LanBillEditIntent right) =>
        string.Equals(JsonSerializer.Serialize(left, ReleaseIntentJson),
            JsonSerializer.Serialize(right, ReleaseIntentJson), StringComparison.Ordinal);

    private static bool IsValidBillEdit(LanBillEditIntent? intent) => intent is not null &&
        new object?[] { intent.Quantity, intent.LineNote, intent.LineOptions, intent.LineRemoval,
            intent.LineAddition, intent.FinalLineVoid, intent.Transfer, intent.Merge, intent.Split }.Count(payload => payload is not null) == 1 &&
        (intent.Kind switch
        {
            LanBillEditIntentKind.Quantity => IsValidQuantityEdit(intent.Quantity),
            LanBillEditIntentKind.LineNote => IsValidLineNoteEdit(intent.LineNote),
            LanBillEditIntentKind.LineOptions => IsValidLineOptionsEdit(intent.LineOptions),
            LanBillEditIntentKind.LineRemoval => IsValidLineRemoval(intent.LineRemoval),
            LanBillEditIntentKind.LineAddition => IsValidLineAddition(intent.LineAddition),
            LanBillEditIntentKind.FinalLineVoid => IsValidFinalLineVoid(intent.FinalLineVoid),
            LanBillEditIntentKind.Transfer => IsValidTransfer(intent.Transfer),
            LanBillEditIntentKind.Merge => IsValidMerge(intent.Merge),
        LanBillEditIntentKind.Split => IsValidSplit(intent.Split),
            _ => false
        });

    private static bool IsValidSplit(LanSplitBillCommand? c) => c is not null &&
        IsValidTransfer(new(c.CommandId, c.SourceBillId, c.ExpectedSourceRevision, c.SourceTableId,
            c.ExpectedSourceTableRevision, c.TargetTableId, c.ExpectedTargetTableRevision)) &&
        c.Lines is { Count: > 0 and <= 1000 } && c.Lines.All(l => l is not null &&
            l.LineIndex is >= 0 and < 1000 && l.Quantity is > 0 and <= 100 &&
            l.ExpectedLineFingerprint is { Length: 64 } && l.ExpectedLineFingerprint.All(Uri.IsHexDigit)) &&
        c.Lines.Select(l => l.LineIndex).Distinct().Count() == c.Lines.Count;

    private static bool IsValidMerge(LanMergeBillCommand? c) => c is not null &&
        c.ExpectedSourceRevision > 0 && c.ExpectedTargetRevision > 0 &&
        !string.IsNullOrWhiteSpace(c.TargetBillId) && c.TargetBillId.Length <= 128 && c.SourceBillId != c.TargetBillId &&
        IsValidTransfer(new(c.CommandId, c.SourceBillId, c.ExpectedSourceRevision, c.SourceTableId,
            c.ExpectedSourceTableRevision, c.TargetTableId, c.ExpectedTargetTableRevision));

    private static bool IsValidTransfer(LanTransferBillCommand? command) =>
        command is not null && command.CommandId != Guid.Empty && command.ExpectedRevision > 0 &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(command.SourceTableId) && command.SourceTableId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(command.TargetTableId) && command.TargetTableId.Length <= 128 &&
        command.SourceTableId != command.TargetTableId &&
        !string.IsNullOrWhiteSpace(command.ExpectedSourceTableRevision) && command.ExpectedSourceTableRevision.Length <= 64 &&
        !string.IsNullOrWhiteSpace(command.ExpectedTargetTableRevision) && command.ExpectedTargetTableRevision.Length <= 64;

    private static bool IsValidFinalLineVoid(LanVoidFinalLineCommand? command) =>
        command is not null && command.CommandId != Guid.Empty && command.ExpectedRevision > 0 &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(command.TableId) && command.TableId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(command.ExpectedTableRevision) && command.ExpectedTableRevision.Length <= 64 &&
        command.ExpectedLineFingerprint is { Length: 64 } && command.ExpectedLineFingerprint.All(Uri.IsHexDigit);

    private static bool IsValidLineAddition(LanAddBillLineCommand? command) =>
        command is not null && command.CommandId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 && command.ExpectedRevision > 0 &&
        !string.IsNullOrWhiteSpace(command.ProductId) && command.ProductId.Length <= 128 &&
        command.Quantity is >= 1 and <= 100 && command.Note is { Length: <= 500 } &&
        command.Selections is { Count: <= 64 } && command.Selections.All(x => x is not null &&
            !string.IsNullOrWhiteSpace(x.GroupId) && x.GroupId.Length <= 128 &&
            !string.IsNullOrWhiteSpace(x.ValueId) && x.ValueId.Length <= 128) &&
        command.Selections.Distinct().Count() == command.Selections.Count;

    private static bool IsValidLineRemoval(LanRemoveBillLineCommand? command) =>
        command is not null && command.CommandId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        command.ExpectedRevision > 0 && command.LineIndex is >= 0 and <= 255 &&
        command.ExpectedLineFingerprint is { Length: 64 } && command.ExpectedLineFingerprint.All(Uri.IsHexDigit);

    private static bool IsValidQuantityEdit(LanChangeBillQuantityCommand? command) =>
        command is not null && command.CommandId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        !string.IsNullOrWhiteSpace(command.ProductId) && command.ProductId.Length <= 128 &&
        command.ExpectedRevision > 0 && command.Delta is >= -100 and <= 100 and not 0;

    private static bool IsValidLineNoteEdit(LanChangeBillLineNoteCommand? command) =>
        command is not null && command.CommandId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        command.ExpectedRevision > 0 && command.LineIndex >= 0 && command.LineIndex <= 999 &&
        !string.IsNullOrWhiteSpace(command.ExpectedLineFingerprint) && command.ExpectedLineFingerprint.Length == 64 &&
        command.ExpectedLineFingerprint.All(Uri.IsHexDigit) && command.Note is not { Length: > 500 };

    private static bool IsValidLineOptionsEdit(LanChangeBillLineOptionsCommand? command) =>
        command is not null && command.CommandId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        command.ExpectedRevision > 0 && command.LineIndex is >= 0 and <= 999 &&
        command.ExpectedLineFingerprint is { Length: 64 } && command.ExpectedLineFingerprint.All(Uri.IsHexDigit) &&
        command.Selections is { Count: <= 64 } &&
        command.Selections.All(x => x is not null && !string.IsNullOrWhiteSpace(x.GroupId) && x.GroupId.Length <= 128 &&
            !string.IsNullOrWhiteSpace(x.ValueId) && x.ValueId.Length <= 128) &&
        command.Selections.Distinct().Count() == command.Selections.Count;

    private async Task<(string Endpoint, string Pin)?> CurrentBindingAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var inner = await LoadInnerUnderGateAsync().ConfigureAwait(false);
            if (inner is null) return null;
            string? pin = _argumentPin ?? await SecureStorage.Default.GetAsync(PinKey).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(pin) ? null : (inner.Endpoint.ToString(), pin.Trim());
        }
        finally { _gate.Release(); }
    }

    private static bool IsValidCashCommand(LanCashPaymentCommand command) =>
        command.CommandId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        command.ExpectedBillRevision > 0 &&
        command.Tendered >= 0 && command.Tendered <= 1_000_000_000m && decimal.Truncate(command.Tendered) == command.Tendered &&
        (command.CustomerName is null || command.CustomerName.Length <= 256) &&
        (command.Note is null || command.Note.Length <= 1024);

    private static bool IsValidReleaseCommand(LanReleasePaymentCommand command) =>
        command.CommandId != Guid.Empty &&
        !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128 &&
        command.ExpectedBillRevision > 0 &&
        (command.ExpectedTableId is null || command.ExpectedTableId.Length <= 128) &&
        (command.ExpectedTableRevision is null || command.ExpectedTableRevision.Length <= 64) &&
        ((command.ExpectedTableId is null) == (command.ExpectedTableRevision is null));

    private sealed record StoredCashIntent(int Version, string Endpoint, string CertificateSha256,
        LanCashPaymentCommand Command, DateTimeOffset CreatedAt);
    private sealed record StoredReleaseIntent(int Version, string Endpoint, string CertificateSha256,
        LanReleasePaymentCommand Command, DateTimeOffset CreatedAt);
    private sealed record StoredBillEditIntent(int Version, string Endpoint, string CertificateSha256,
        LanBillEditIntent Intent, DateTimeOffset CreatedAt);

    private Task<T> Delegate<T>(T unavailable, Func<LanPinnedClient, Task<T>> action, CancellationToken cancellationToken) =>
        UseInnerAsync(unavailable, action, cancellationToken);

    private async Task<T> UseInnerAsync<T>(T unavailable, Func<LanPinnedClient, Task<T>> action, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var inner = await LoadInnerUnderGateAsync().ConfigureAwait(false);
            return inner is null ? unavailable : await action(inner).ConfigureAwait(false);
        }
        finally { _gate.Release(); }
    }

    private async Task<LanPinnedClient?> InnerAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await LoadInnerUnderGateAsync().ConfigureAwait(false); }
        finally { _gate.Release(); }
    }

    private async Task<LanPinnedClient?> LoadInnerUnderGateAsync()
    {
        if (_inner is not null || _loaded) return _inner;
        _loaded = true;
        if (_argumentEndpoint is not null) return _inner;
        var endpoint = await SecureStorage.Default.GetAsync(EndpointKey).ConfigureAwait(false);
        var pin = await SecureStorage.Default.GetAsync(PinKey).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(endpoint) || string.IsNullOrWhiteSpace(pin)) return null;
        try { _inner = Attach(Create(endpoint, pin)); }
        catch (ArgumentException) { return null; }
        return _inner;
    }

    private static LanPinnedClient Create(string endpoint, string pin)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var origin))
            throw new ArgumentException("Invalid LAN origin.", nameof(endpoint));
        return new LanPinnedClient(origin, pin.Trim());
    }

    private LanPinnedClient Attach(LanPinnedClient client)
    {
        client.Unauthorized += OnInnerUnauthorized;
        return client;
    }

    private void OnInnerUnauthorized()
    {
        var handler = Unauthorized;
        handler?.Invoke();
    }

    private void DisposeInner()
    {
        if (_inner is null) return;
        _inner.Unauthorized -= OnInnerUnauthorized;
        _inner.Dispose();
        _inner = null;
    }

    public void Dispose()
    {
        _gate.Wait();
        try { DisposeInner(); }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private static string? Read(IEnumerable<string> args, string prefix) => args
        .FirstOrDefault(value => value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))?[prefix.Length..].Trim('"');
}


