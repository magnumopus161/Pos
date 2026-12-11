using System.Globalization;
using System.Text.Json;
using Pos.Core;
using Pos.Data;

namespace Pos.Uno.Services;

/// <summary>Opt-in deployment gate for new cash + PayOS QR checkouts; existing payment sessions remain recoverable.</summary>
public static class UnoSplitPaymentFeature
{
    public const string EnvironmentVariable = "POS_SPLIT_CASH_QR_ENABLED";
    public static bool Enabled => string.Equals(Environment.GetEnvironmentVariable(EnvironmentVariable), "1", StringComparison.Ordinal);
}

/// <summary>Fail-closed credential store fallback on non-Windows targets when DPAPI is unavailable.</summary>
public sealed class FallbackUnavailableCredentialStore : IPaymentSecretResolver, IProtectedCredentialStore
{
    public bool IsConfigured(string reference) => false;

    public string Resolve(string reference)
        => throw new PlatformNotSupportedException("Kho credential bảo mật chưa khả dụng trên nền tảng này.");

    public Task SaveAsync(string reference, string value, CancellationToken cancellationToken = default)
        => throw new PlatformNotSupportedException("Kho credential bảo mật chưa khả dụng trên nền tảng này.");

    public Task DeleteAsync(string reference, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

/// <summary>
/// In-process checkout boundary for Uno Platform Local and LAN Server builds.
/// Ported cleanly from <c>Pos.App.LocalCheckoutGateway</c> without MAUI coupling.
/// </summary>
internal sealed class UnoLocalCheckoutGateway(
    IOrderStore store,
    ISettingsStore settings,
    IPosSession auth,
    IServiceProvider services) : ICheckoutGateway
{
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly Dictionary<string, (string SnapshotKey, List<CouponReservation> Reservations)> _holds = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Order> _paid = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (CheckoutConfirmRequest Request, string Snapshot, CheckoutPaid Result)> _commits = new(StringComparer.Ordinal);
    private UserAccount? _actor;
    private WorkSession? _shift;

    private void Authorize()
    {
        if (!auth.IsAuthenticated || !auth.HasOpenShift || auth.User is null || auth.WorkSession is null || !auth.HasPermission(PosPermission.SalesCheckout))
            throw new InvalidOperationException("Checkout requires authentication, an open shift and checkout permission.");
        if (_actor is null || _shift is null || !ReferenceEquals(_actor, auth.User) || !ReferenceEquals(_shift, auth.WorkSession))
            throw new InvalidOperationException("Actor or shift changed; reopen checkout.");
    }

    private async Task<T> Guard<T>(Task<T> task) { var result = await task; Authorize(); return result; }
    private async Task Guard(Task task) { await task; Authorize(); }

    private async Task<T> Serialized<T>(Func<Task<T>> action, CancellationToken token)
    {
        await _operationGate.WaitAsync(token);
        try { var result = await action(); Authorize(); return result; } finally { _operationGate.Release(); }
    }

    private async Task Serialized(Func<Task> action, CancellationToken token)
    {
        await _operationGate.WaitAsync(token);
        try { await action(); } finally { _operationGate.Release(); }
    }

    public Task<CheckoutOpenResult> OpenAsync(Cart cart, CancellationToken cancellationToken = default)
        => Serialized(() => OpenInternalAsync(cart, cancellationToken), cancellationToken);

    public Task<bool> HasUnknownPaymentAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(false);

    public Task<CheckoutPaid?> ReconcileUnknownPaymentAsync(CancellationToken cancellationToken = default)
        => Task.FromResult<CheckoutPaid?>(null);

    public Task<CheckoutSessionUpdate> ApplyDepositAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default)
        => Serialized(() => ApplyDepositInternalAsync(cart, orderCode, cancellationToken), cancellationToken);

    public Task<CheckoutSessionUpdate> CreateQrAsync(Cart cart, string orderCode, decimal amount, CancellationToken cancellationToken = default)
        => Serialized(() => CreateQrInternalAsync(cart, orderCode, amount, cancellationToken), cancellationToken);

    public Task<CheckoutSessionUpdate> CreateEdcAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default)
        => Serialized(() => CreateEdcInternalAsync(cart, orderCode, cancellationToken), cancellationToken);

    public Task<CheckoutSessionUpdate> CheckProviderAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default)
        => Serialized(() => CheckProviderInternalAsync(cart, orderCode, cancellationToken), cancellationToken);

    public Task<CheckoutPaid> CommitAsync(Cart cart, CheckoutConfirmRequest request, CancellationToken cancellationToken = default)
        => Serialized(() => CommitInternalAsync(cart, request, cancellationToken), cancellationToken);

    public Task<CheckoutReceiptResult> CompleteAsync(string orderCode, CancellationToken cancellationToken = default)
        => Serialized(() => CompleteInternalAsync(orderCode, cancellationToken), cancellationToken);

    public Task ReleaseHoldsAsync(string? orderCode, CancellationToken cancellationToken = default)
        => Serialized(() => ReleaseHoldsInternalAsync(orderCode, cancellationToken), cancellationToken);

    public Task ReleaseAsync(Cart cart, string? orderCode, CancellationToken cancellationToken = default)
        => Serialized(() => ReleaseInternalAsync(cart, orderCode, cancellationToken), cancellationToken);

    private static string CommitSnapshot(Cart cart) => JsonSerializer.Serialize(new
    {
        Key = cart.PaymentSnapshotKey(),
        cart.Lines,
        cart.Adjustments,
        cart.PriceOverrides,
        cart.OrderCode,
        cart.OpenBillId
    });

    private static void ValidateTender(PaymentSettings value, PaymentSession session, CheckoutTender tender)
    {
        var recoveringSplit = session.Lines.Any(l => l.Method == PaymentMethod.QrTransfer && l.Amount < session.Total);
        var enabled = tender switch
        {
            CheckoutTender.Cash => value.CashEnabled,
            CheckoutTender.Card => value.CardEnabled,
            CheckoutTender.Qr => value.QrEnabled,
            CheckoutTender.Split => value.IsEnabled(PaymentMethod.Combined) && (UnoSplitPaymentFeature.Enabled || recoveringSplit),
            _ => false
        };
        if (!enabled) throw new InvalidOperationException("Payment method disabled.");
    }

    private IDiningTableStore? Tables => services.GetService(typeof(IDiningTableStore)) as IDiningTableStore;

    private IPaymentProviderRegistry Registry =>
        services.GetService(typeof(IPaymentProviderRegistry)) as IPaymentProviderRegistry ?? new LocalPaymentProviderRegistry();

    private CheckoutCapabilities Capabilities(PaymentSettings value) => new(
        value,
        Registry.ResolveQr(value) is not null,
        Registry.ResolveEdc(value) is not null,
        UnoSplitPaymentFeature.Enabled);

    private async Task<CheckoutOpenResult> OpenInternalAsync(Cart cart, CancellationToken cancellationToken = default)
    {
        if (_actor is null) { _actor = auth.User; _shift = auth.WorkSession; }
        Authorize();
        var paymentSettings = await Guard(settings.GetPaymentSettingsAsync());
        var cashierId = _actor!.Id;
        var workSessionId = _shift!.Id;
        var snapshotKey = cart.PaymentSnapshotKey();
        var recoverable = cart.OrderCode is not null
            ? await Guard(store.FindPaymentSessionAsync(cart.OrderCode))
            : await Guard(store.FindOpenPaymentSessionAsync(cashierId, workSessionId));
        if (recoverable is not null && (recoverable.CashierId != cashierId || recoverable.WorkSessionId != workSessionId))
            throw new InvalidOperationException("Session belongs to another actor or shift.");

        PaymentSession session;
        string code;
        var recovered = false;
        string? message = null;
        if (recoverable is not null && recoverable.Total == cart.Total && recoverable.SnapshotKey == snapshotKey)
        {
            session = recoverable.RecoverAfterInterruption(DateTimeOffset.Now);
            if (session.Version != recoverable.Version) await Guard(store.SavePaymentSessionAsync(session));
            code = recoverable.OrderCode;
            recovered = true;
            message = session.Lines.Where(line => line.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown)
                .SelectMany(line => line.Attempts)
                .Any(attempt => attempt.Status is PaymentAttemptStatus.Pending or PaymentAttemptStatus.Unknown)
                ? "Đã khôi phục giao dịch có trạng thái chưa rõ. Không thanh toán lại; hãy kiểm tra tài khoản nhận tiền trước khi tiếp tục."
                : "Đã khôi phục phiên thanh toán chưa hoàn tất của ca hiện tại.";
        }
        else
        {
            if (recoverable?.Lines.Count > 0) throw new InvalidOperationException("Resolve existing payment before changing cart.");
            code = string.IsNullOrWhiteSpace(cart.OrderCode) ? await Guard(store.NextCodeAsync()) : cart.OrderCode;
            session = PaymentSession.Create(code, cart.Total, cashierId, _actor!.DisplayName, workSessionId, snapshotKey: snapshotKey);
            await Guard(store.SavePaymentSessionAsync(session));
        }

        await ReserveCouponsAsync(cart, session, code);
        if (cart.DiningTable is not null && Tables is { } tables)
        {
            var table = (await Guard(tables.TablesAsync())).FirstOrDefault(row => row.Id == cart.DiningTable.TableId)
                ?? throw new InvalidOperationException("Không tìm thấy bàn của giỏ hàng.");
            if (table.UpdatedAt is null ||
                table.Status is not (DiningTableStatus.Occupied or DiningTableStatus.AwaitingPayment) ||
                (!string.IsNullOrWhiteSpace(table.CurrentOrderCode) && table.CurrentOrderCode != code) ||
                (table.Status == DiningTableStatus.AwaitingPayment && table.CurrentOrderCode != code))
                throw new InvalidOperationException("Bàn đã thay đổi hoặc thuộc đơn khác. Tải lại bàn trước khi thanh toán.");
            await Guard(tables.SetTableStatusAsync(table.Id, DiningTableStatus.AwaitingPayment, code, table.UpdatedAt));
        }

        if (cart.OpenBillId is not null && services.GetService(typeof(IOpenBillStore)) is IOpenBillStore bills
            && await Guard(bills.FindAsync(cart.OpenBillId)) is { } locked)
        {
            cart.TrackBill(locked);
        }

        return new(code, session, Capabilities(paymentSettings), recovered, message);
    }

    private async Task<PaymentSession> RequireSessionAsync(string orderCode, Cart cart)
    {
        Authorize();
        var session = await Guard(store.FindPaymentSessionAsync(orderCode)) ?? throw new InvalidOperationException("Payment session missing.");
        if (session.CashierId != _actor!.Id || session.WorkSessionId != _shift!.Id || session.Total != cart.Total || session.SnapshotKey != cart.PaymentSnapshotKey())
            throw new InvalidOperationException("Session does not match actor, shift or cart.");
        return session;
    }

    private async Task<CheckoutSessionUpdate> ApplyDepositInternalAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default)
    {
        var session = await RequireSessionAsync(orderCode, cart);
        if (!auth.HasPermission(PosPermission.ReservationsDeposits)) throw new InvalidOperationException("Deposit permission denied.");
        if (session.Lines.Any(l => l.Method == PaymentMethod.DepositCredit)) throw new InvalidOperationException("Deposit already applied.");
        if (cart.Reservation is not { } reservation) throw new InvalidOperationException("Đơn không có booking.");
        var service = services.GetService(typeof(IReservationService)) as IReservationService
            ?? throw new InvalidOperationException("Chưa cấu hình dịch vụ tiền cọc booking.");
        var available = await Guard(service.DepositBalanceAsync(reservation.Id));
        if (!auth.HasPermission(PosPermission.ReservationsDeposits)) throw new InvalidOperationException("Deposit permission denied.");
        var amount = Math.Min(available, session.Remaining);
        if (amount <= 0m) throw new InvalidOperationException("Booking không còn tiền cọc khả dụng.");
        session = session.AddSucceededDeposit(reservation.Id, amount, DateTimeOffset.Now);
        await Guard(store.SavePaymentSessionAsync(session));
        return new(session, $"Đã áp dụng {Money.Format(amount)} tiền cọc. Khoản liability chỉ được khấu trừ khi đơn thanh toán thành công.");
    }

    private async Task<CheckoutSessionUpdate> CreateQrInternalAsync(Cart cart, string orderCode, decimal amount, CancellationToken cancellationToken = default)
    {
        var session = await RequireSessionAsync(orderCode, cart);
        string? qrPayload = null;
        try
        {
            if (session.Lines.Count != 0 || amount > session.Remaining) throw new InvalidOperationException("Existing lines or invalid QR amount; do not repost.");
            var now = DateTimeOffset.Now;
            if (amount <= 0m) throw new InvalidOperationException("Vui lòng nhập phần tiền mặt hợp lệ trước khi tạo QR.");
            var paymentSettings = await Guard(settings.GetPaymentSettingsAsync());
            if (!paymentSettings.QrEnabled || (amount < session.Remaining && (!paymentSettings.IsEnabled(PaymentMethod.Combined) || !UnoSplitPaymentFeature.Enabled)))
                throw new InvalidOperationException("QR/split disabled.");
            var provider = Registry.ResolveQr(paymentSettings)
                ?? throw new InvalidOperationException("PayOS chưa được cấu hình hoặc đang không khả dụng.");
            var idempotencyKey = $"{session.Id}:qr:{session.Version}:{amount}";
            var isRealPayOs = provider is PayOsPaymentProvider;
            if (isRealPayOs)
            {
                var providerOrderCode = PayOsPaymentProvider.CreateOrderCode(idempotencyKey).ToString(CultureInfo.InvariantCulture);
                session = session.AddPendingProvider(
                    PaymentMethod.QrTransfer, amount, provider.Key,
                    providerOrderCode, idempotencyKey, now,
                    safeMetadata: new Dictionary<string, string> { ["creationIntent"] = "payos-order-code" });
                await Guard(store.SavePaymentSessionAsync(session));
            }

            var result = await Guard(provider.CreateAsync(new PaymentProviderRequest(orderCode, amount, "VND", idempotencyKey), cancellationToken));
            qrPayload = result.QrPayload;
            if (!isRealPayOs)
            {
                session = session.AddPendingProvider(
                    PaymentMethod.QrTransfer, amount, provider.Key,
                    result.ProviderReference, idempotencyKey, now, result.ExpiresAt, result.QrPayload, result.SafeMetadata);
            }
            else
            {
                session = session.BindProviderReference(session.Lines[^1].Attempts[^1].Id, result.ProviderReference, now);
            }

            if (result.Status is not (PaymentAttemptStatus.Created or PaymentAttemptStatus.Pending))
                session = session.ApplyProviderResult(session.Lines[^1].Attempts[^1].Id, result, now);
            await Guard(store.SavePaymentSessionAsync(session));
            return new(session, "Đã tạo QR động. POS đang tự động kiểm tra trạng thái thanh toán.", qrPayload);
        }
        catch (Exception ex)
        {
            PaymentSession? latest = null;
            try { latest = await store.FindPaymentSessionAsync(orderCode); }
            catch { /* Preserve original failure */ }
            throw new CheckoutOperationException(
                latest?.Lines.Any(l => l.Method == PaymentMethod.QrTransfer) == true
                    ? "Chưa rõ PayOS đã nhận yêu cầu hay chưa. Giữ nguyên đơn, bấm Kiểm tra lại trên cùng giao dịch; không tạo QR mới. " + ex.Message
                    : ex.Message,
                latest,
                ex);
        }
    }

    private async Task<CheckoutSessionUpdate> CreateEdcInternalAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default)
    {
        var session = await RequireSessionAsync(orderCode, cart);
        var paymentSettings = await Guard(settings.GetPaymentSettingsAsync());
        if (!paymentSettings.CardEnabled || paymentSettings.CardMode != EdcMode.Integrated || session.Remaining <= 0m || session.Lines.Any(l => l.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown))
            throw new InvalidOperationException("EDC disabled or unresolved transaction exists.");
        var provider = Registry.ResolveEdc(paymentSettings)
            ?? throw new InvalidOperationException("Máy EDC tích hợp chưa sẵn sàng.");
        var now = DateTimeOffset.Now;
        var amount = session.Remaining;
        var idempotencyKey = $"{session.Id}:edc:{session.Version}:{amount}";
        var result = await Guard(provider.CreateAsync(new PaymentProviderRequest(orderCode, amount, "VND", idempotencyKey), cancellationToken));
        session = session.AddPendingProvider(
            PaymentMethod.Card, amount, provider.Key,
            result.ProviderReference, idempotencyKey, now, result.ExpiresAt, safeMetadata: result.SafeMetadata);
        if (result.Status is not (PaymentAttemptStatus.Created or PaymentAttemptStatus.Pending))
            session = session.ApplyProviderResult(session.Lines[^1].Attempts[^1].Id, result, now);
        await Guard(store.SavePaymentSessionAsync(session));
        return new(session, result.Status == PaymentAttemptStatus.Succeeded
            ? "EDC đã xác nhận thanh toán."
            : result.Status is PaymentAttemptStatus.Created or PaymentAttemptStatus.Pending
                ? "Đã gửi yêu cầu sang EDC. Không gửi lại khi terminal đang xử lý."
                : result.FailureMessage);
    }

    private async Task<CheckoutSessionUpdate> CheckProviderInternalAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default)
    {
        var session = await RequireSessionAsync(orderCode, cart);
        var line = session.Lines.FirstOrDefault(item => item.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown
            && item.Method is PaymentMethod.Card or PaymentMethod.QrTransfer);
        var attempt = line?.Attempts.LastOrDefault(item => item.Status is PaymentAttemptStatus.Pending or PaymentAttemptStatus.Unknown);
        if (line is null || attempt is null) return new(session, null);
        var paymentSettings = await Guard(settings.GetPaymentSettingsAsync());
        var provider = (line.Method == PaymentMethod.Card ? Registry.ResolveEdc(paymentSettings) : Registry.ResolveQr(paymentSettings))
            ?? throw new InvalidOperationException("Dịch vụ của giao dịch này không còn khả dụng; không được tạo giao dịch thay thế.");
        if (!string.Equals(provider.Key, attempt.Provider, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Cấu hình thanh toán đã thay đổi. Hãy khôi phục cấu hình cũ hoặc kiểm tra giao dịch trước khi tiếp tục.");

        var now = DateTimeOffset.Now;
        var result = await Guard(provider.GetStatusAsync(attempt.ProviderReference, cancellationToken));
        if (attempt.SafeMetadata.GetValueOrDefault("creationIntent") == "payos-order-code"
            && result.Status is (PaymentAttemptStatus.Pending or PaymentAttemptStatus.Succeeded)
            && !string.Equals(result.ProviderReference, attempt.ProviderReference, StringComparison.Ordinal))
        {
            if (!result.Amount.HasValue || result.Amount.Value != line.Amount)
                throw new InvalidOperationException("Số tiền PayOS không khớp ý định đã lưu; cần đối soát.");
            session = session.BindProviderReference(attempt.Id, result.ProviderReference, now);
            await Guard(store.SavePaymentSessionAsync(session));
        }

        if (result.Status == PaymentAttemptStatus.Pending && attempt.ExpiresAt.HasValue && attempt.ExpiresAt <= now)
        {
            result = new PaymentProviderResult(PaymentAttemptStatus.Expired, attempt.ProviderReference,
                FailureCode: "EXPIRED", FailureMessage: "Yêu cầu thanh toán đã hết hạn và chưa ghi nhận tiền.");
        }

        session = session.ApplyProviderResult(attempt.Id, result, now);
        await Guard(store.SavePaymentSessionAsync(session));
        return new(session, result.Status == PaymentAttemptStatus.Succeeded
            ? $"{provider.Key} đã xác minh giao dịch tự động."
            : string.IsNullOrWhiteSpace(result.FailureMessage) ? "Giao dịch chưa được xác nhận." : result.FailureMessage);
    }

    private async Task<CheckoutPaid> CommitInternalAsync(Cart cart, CheckoutConfirmRequest request, CancellationToken cancellationToken = default)
    {
        Authorize();
        var snapshot = CommitSnapshot(cart);
        if (_commits.TryGetValue(request.OrderCode, out var committed))
        {
            if (committed.Request != request || committed.Snapshot != snapshot) throw new InvalidOperationException("Changed replay refused.");
            var current = await RequireSessionAsync(request.OrderCode, cart);
            if (current.Id != committed.Result.Session.Id || current.Status != PaymentSessionStatus.Paid)
                throw new InvalidOperationException("Stored payment no longer matches the committed result.");
            return committed.Result;
        }

        var paymentSettings = await Guard(settings.GetPaymentSettingsAsync());
        var now = DateTimeOffset.Now;
        var session = await RequireSessionAsync(request.OrderCode, cart);
        ValidateTender(paymentSettings, session, request.Tender);
        if (request.Tender == CheckoutTender.Card && paymentSettings.CardMode == EdcMode.Independent
            && (!request.ConfirmIndependentEdc || string.IsNullOrWhiteSpace(request.Reference)))
            throw new InvalidOperationException("Confirm independent EDC success and supply its reference.");

        var pendingAttempt = session.Lines.SelectMany(line => line.Attempts)
            .LastOrDefault(item => item.Status is PaymentAttemptStatus.Pending or PaymentAttemptStatus.Unknown);
        var providerLine = session.Lines.FirstOrDefault(line =>
            line.Method == (request.Tender == CheckoutTender.Card ? PaymentMethod.Card : PaymentMethod.QrTransfer)
            && line.Status == PaymentLineStatus.Succeeded && line.ConfirmationSource == PaymentConfirmationSource.Provider);
        var splitQrAmount = session.Lines.FirstOrDefault(line => line.Method == PaymentMethod.QrTransfer
            && line.Status is PaymentLineStatus.Pending or PaymentLineStatus.Unknown or PaymentLineStatus.Succeeded)?.Amount
            ?? (request.CashAllocation > 0m && request.CashAllocation < session.Remaining ? session.Remaining - request.CashAllocation : 0m);

        session = request.Tender switch
        {
            _ when session.Status == PaymentSessionStatus.Paid => session,
            CheckoutTender.Cash => session.AddSucceededCash(session.Remaining, request.Tendered, now),
            CheckoutTender.Split when pendingAttempt is not null => throw new InvalidOperationException("QR PayOS chưa được xác minh hoặc không khớp phần còn lại."),
            CheckoutTender.Split when providerLine?.Amount == splitQrAmount => session.AddSucceededCash(request.CashAllocation, request.SplitTendered, now),
            CheckoutTender.Split => throw new InvalidOperationException("Phần QR chưa được PayOS xác minh."),
            CheckoutTender.Card when paymentSettings.CardMode == EdcMode.Integrated && session.Status == PaymentSessionStatus.Paid => session,
            CheckoutTender.Card when paymentSettings.CardMode == EdcMode.Integrated => throw new InvalidOperationException("EDC chưa xác nhận đủ số tiền."),
            CheckoutTender.Card => session.AddSucceededManual(PaymentMethod.Card, session.Remaining, request.Reference, now),
            CheckoutTender.Qr when session.Status == PaymentSessionStatus.Paid => session,
            CheckoutTender.Qr => throw new InvalidOperationException("QR chưa được PayOS xác minh."),
            _ => throw new InvalidOperationException("Phương thức thanh toán không hợp lệ.")
        };

        var order = Order.FromPaymentSession(cart, request.OrderCode, now, session, cart.CustomerSnapshot?.DisplayName ?? "",
            (request.Note ?? "").Trim(), _actor, _shift);
        Authorize();
        if (CommitSnapshot(cart) != snapshot) throw new InvalidOperationException("Cart changed.");
        await store.SavePaidAsync(order, session);
        _paid[request.OrderCode] = order;
        _commits[request.OrderCode] = (request, snapshot, new CheckoutPaid(order.Code, session, true,
            "Đã lưu thanh toán; cần kiểm tra trạng thái bàn/két trước khi tiếp tục."));
        Authorize();
        while (_paid.Count > 16) _paid.Remove(_paid.Keys.First());

        string? warning = null;
        var tableNeedsReconciliation = false;
        if (order.DiningTableSnapshot is not null && Tables is { } tables)
        {
            try
            {
                var table = (await Guard(tables.TablesAsync())).FirstOrDefault(row => row.Id == order.DiningTableSnapshot.TableId)
                    ?? throw new InvalidOperationException("Không tìm thấy bàn đã thanh toán.");
                if (table.UpdatedAt is null || table.CurrentOrderCode != order.Code ||
                    table.Status is not (DiningTableStatus.AwaitingPayment or DiningTableStatus.NeedsCleaning))
                    throw new InvalidOperationException("Bàn đã thay đổi sau thanh toán.");
                if (table.Status != DiningTableStatus.NeedsCleaning)
                    await Guard(tables.SetTableStatusAsync(table.Id, DiningTableStatus.NeedsCleaning, order.Code, table.UpdatedAt));
            }
            catch (Exception)
            {
                tableNeedsReconciliation = true;
                warning = "Đã lưu thanh toán; không cập nhật được trạng thái bàn. Cần kiểm tra bàn thủ công.";
            }
        }

        Authorize();
        if (CashDrawerFeature.Enabled && paymentSettings.AutoOpenCashDrawer && session.Lines.Any(line => line.IsCash)
            && services.GetService(typeof(ICashDrawer)) is ICashDrawer drawer)
        {
            try
            {
                var opened = await Guard(drawer.OpenAsync(order.Code, session.CashierId, session.WorkSessionId, CashDrawerReason.Payment));
                if (!opened.Success) warning = $"{warning} Đã thanh toán nhưng không mở được két: {opened.Message}".Trim();
            }
            catch (Exception)
            {
                warning = $"{warning} Đã thanh toán nhưng không mở được két; cần kiểm tra thủ công.".Trim();
            }
        }

        var result = new CheckoutPaid(order.Code, session, tableNeedsReconciliation, warning);
        _commits[request.OrderCode] = (request, snapshot, result);
        return result;
    }

    private async Task<CheckoutReceiptResult> CompleteInternalAsync(string orderCode, CancellationToken cancellationToken = default)
    {
        Authorize();
        _paid.TryGetValue(orderCode, out var order);
        if (order is null)
            return new(false, "Không tìm thấy đơn vừa lưu trong phiên này; mở Lịch sử giao dịch để in lại.", null, null, true, false);
        if (services.GetService(typeof(IReceiptCompletionService)) is not IReceiptCompletionService completionService)
        {
            var printer = services.GetService(typeof(IReceiptPrinter)) as IReceiptPrinter;
            try
            {
                if (printer is null) throw new InvalidOperationException("Chưa cấu hình máy in.");
                await Guard(printer.PrintAsync(order));
                return new(true, null, "Đã gửi máy in", "HĐĐT chưa yêu cầu", false, true);
            }
            catch (Exception ex)
            {
                return new(false, $"Đã lưu đơn {order.Code} nhưng không in được bill: {ex.Message}", null, null, true, false);
            }
        }

        OrderCompletionResult completion;
        try { completion = await Guard(completionService.CompleteAfterPaymentAsync(order)); }
        catch (Exception)
        {
            return new(false, "Đơn đã lưu nhưng xử lý bill/hóa đơn thất bại; kiểm tra lịch sử, in lại hoặc đối soát hóa đơn. Không thu tiền lần hai.", null, null, true, false);
        }

        return new(true, null, completion.PrintStatus, completion.InvoiceStatus, true,
            completion.PrintJob?.State == PrintJobState.Printed && completion.InvoiceRequest is null);
    }

    private async Task ReserveCouponsAsync(Cart cart, PaymentSession session, string code)
    {
        if (auth.User is null || cart.Adjustments.All(item => item.Source != PriceAdjustmentSource.Coupon)) return;
        var couponService = services.GetService(typeof(CouponService)) as CouponService;
        var couponStore = services.GetService(typeof(ICouponStore)) as ICouponStore;
        if (couponService is null || couponStore is null) throw new InvalidOperationException("Chưa cấu hình dịch vụ coupon.");
        var all = await Guard(couponStore.AllAsync());
        if (!_holds.TryGetValue(code, out var existing)) _holds[code] = existing = (cart.PaymentSnapshotKey(), new List<CouponReservation>());
        var held = existing.Reservations;
        foreach (var adjustment in cart.Adjustments.Where(item => item.Source == PriceAdjustmentSource.Coupon))
        {
            var coupon = all.FirstOrDefault(item => item.Id == adjustment.RuleId && item.Version == adjustment.RuleVersion)
                ?? throw new InvalidOperationException("Coupon đã thay đổi; quay lại đơn hàng để kiểm tra lại.");
            var reservation = await couponService.ReserveAsync(coupon, code, session.Id, cart.CustomerSnapshot,
                _actor!, _shift!.Id,
                $"coupon-reserve:{session.Id}:{adjustment.Id}", DateTimeOffset.Now);
            if (!held.Any(item => item.Id == reservation.Id)) held.Add(reservation);
            Authorize();
            if (services.GetService(typeof(IDiscountAuditStore)) is IDiscountAuditStore audit)
            {
                await Guard(audit.AppendAsync(new($"coupon-reserve:{reservation.Id}", "CouponReserve", cart.PaymentSnapshotKey(), _actor!.Id,
                    _actor.RoleId, _shift!.Id, DateTimeOffset.Now, "Giữ lượt trước thanh toán",
                    code, Source: PriceAdjustmentSource.Coupon, RuleId: coupon.Id, RuleVersion: coupon.Version,
                    AfterAmount: adjustment.Amount, SafeReference: adjustment.CouponCodeMasked ?? "***")));
            }
        }
    }

    private async Task ReleaseHoldsInternalAsync(string? orderCode, CancellationToken cancellationToken = default)
    {
        var keys = orderCode is not null ? new[] { orderCode } : _holds.Keys.ToArray();
        var held = keys.Where(_holds.ContainsKey).SelectMany(key => _holds[key].Reservations.Select(item => (_holds[key].SnapshotKey, Reservation: item))).ToList();
        if (held.Count == 0) return;
        Authorize();
        if (services.GetService(typeof(ICouponStore)) is not ICouponStore couponStore) return;
        foreach (var (snapshotKey, reservation) in held)
        {
            var released = await Guard(couponStore.ReleaseAsync(reservation.Id, DateTimeOffset.Now));
            if (services.GetService(typeof(IDiscountAuditStore)) is IDiscountAuditStore audit)
            {
                await Guard(audit.AppendAsync(new($"coupon-release:{reservation.Id}", "CouponRelease", snapshotKey, auth.User?.Id ?? "",
                    auth.User?.RoleId ?? "", auth.WorkSession?.Id ?? reservation.WorkSessionId, DateTimeOffset.Now, "Rời thanh toán trước khi hoàn tất",
                    reservation.OrderCode, Source: PriceAdjustmentSource.Coupon, RuleId: reservation.CouponId, RuleVersion: reservation.CouponVersion,
                    SafeReference: released.NormalizedCode.Length <= 4 ? "****" : $"{released.NormalizedCode[..2]}***{released.NormalizedCode[^2..]}")));
            }

            _holds[reservation.OrderCode].Reservations.RemoveAll(item => item.Id == reservation.Id);
            if (_holds[reservation.OrderCode].Reservations.Count == 0) _holds.Remove(reservation.OrderCode);
        }
    }

    private async Task ReleaseInternalAsync(Cart cart, string? orderCode, CancellationToken cancellationToken = default)
    {
        Authorize();
        await ReleaseHoldsInternalAsync(orderCode, cancellationToken);
        if (cart.OpenBillId is not null && services.GetService(typeof(IOpenBillStore)) is IOpenBillStore bills)
        {
            var bill = await Guard(bills.FindAsync(cart.OpenBillId));
            if (bill?.State == OpenBillState.PaymentInProgress)
                cart.LoadBill(await Guard(bills.ReleasePaymentAsync(new(bill.Id, bill.Revision), _actor!.Id, _shift!.Id)));
        }
    }
}
