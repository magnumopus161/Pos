using System.Text.Json;
using Pos.Core;

namespace Pos.Uno.Services;

/// <summary>
/// LAN Client implementation of the shared <see cref="ICheckoutGateway"/>. It runs NO local pricing, session creation,
/// provider, coupon or business-database logic: every money-relevant fact comes from the paired Server through the
/// prepare/settle protocol (<c>/api/v1/payments/session/prepare|settle</c>) and the existing release-payment command.
/// <list type="bullet">
/// <item>Open: requires a SAVED tracked bill (<c>OpenBillId/OpenBillRevision</c>); persists the immutable prepare command
/// BEFORE the POST; an Unknown reply is resolved by exact receipt lookup of the ORIGINAL command, never a new UUID.
/// The safe projection becomes a display-only <see cref="PaymentSession"/> (no lines, never mutated or persisted).</item>
/// <item>Commit: Cash or independent-EDC Card only, settling the stored session (id + version) through a durable
/// settle intent, same discipline as prepare.</item>
/// <item>Deposit, QR, integrated EDC, provider polling and Split: incomplete Server protocol, not a product decision;
/// they throw <see cref="CheckoutOperationException"/> instead of faking success.</item>
/// <item>Complete: the Server has no print/invoice command yet, so this honestly reports <c>Succeeded=false</c>.</item>
/// </list>
/// The prepare intent is deliberately retained after a successful preparation until the session is settled or released,
/// so a restart can resume the SAME prepared session by exact receipt lookup instead of colliding with its own bill lock.
/// Not routed: AppRouteView / the Client '/' route are unchanged.
/// </summary>
internal sealed class LanCheckoutGateway(
    ILanBusinessClient client,
    ILanCheckoutPreparationIntentStore prepareIntents,
    ILanPreparedSettlementIntentStore settleIntents,
    ILanReleasePaymentIntentStore releaseIntents,
    IPosSession auth,
    ILanPreparedDepositIntentStore? depositIntents = null,
    ILanSessionQrIntentStore? qrIntents = null,
    ILanSessionQrSettlementIntentStore? qrSettlementIntents = null) : ICheckoutGateway
{
    internal const string UnsupportedPrefix = "Chưa hỗ trợ trên giao thức máy chủ (not supported by Server protocol yet): ";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _operationGate = new(1, 1);
    private readonly Dictionary<string, Prepared> _prepared = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LanSessionQrStatusCommand> _providerChecks = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (CheckoutConfirmRequest Request, CheckoutPaid Result)> _committed = new(StringComparer.Ordinal);
    private string? _actorId;
    private string? _actorName;
    private string? _shiftId;

    /// <summary>Server-issued facts about one prepared session. Display/command-building input only; never persisted here.</summary>
    private sealed record Prepared(string BillId, string OrderCode, int BillRevision, string? TableId, string? TableRevision,
        string SessionId, int SessionVersion, decimal Total, decimal Remaining, LanCheckoutCapabilities Capabilities,
        string SnapshotKey, DateTimeOffset ObservedAt);

    // ---- identity guards ----------------------------------------------------------------------------------------

    private (UserAccount User, WorkSession Shift) Current()
    {
        if (!auth.IsAuthenticated || !auth.HasOpenShift || auth.User is not { } user || auth.WorkSession is not { } shift ||
            !auth.HasPermission(PosPermission.SalesCheckout))
            throw new InvalidOperationException("Checkout requires authentication, an open shift and checkout permission.");
        return (user, shift);
    }

    /// <summary>Compares by id: the Client session rebuilds its user/shift objects on every server refresh.</summary>
    private void Authorize()
    {
        var (user, shift) = Current();
        if (_actorId is null || _shiftId is null || !string.Equals(_actorId, user.Id, StringComparison.Ordinal) ||
            !string.Equals(_shiftId, shift.Id, StringComparison.Ordinal))
            throw new InvalidOperationException("Actor or shift changed; reopen checkout.");
    }

    private async Task BeginAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await auth.RefreshAsync().ConfigureAwait(false);
        var (user, shift) = Current();
        if (_actorId is null)
        {
            _actorId = user.Id; _actorName = user.DisplayName; _shiftId = shift.Id;
            return;
        }
        Authorize();
    }

    private async Task<T> Serialized<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await action().ConfigureAwait(false); }
        finally { _operationGate.Release(); }
    }

    private async Task Serialized(Func<Task> action, CancellationToken cancellationToken)
    {
        await _operationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { await action().ConfigureAwait(false); }
        finally { _operationGate.Release(); }
    }

    public Task<CheckoutOpenResult> OpenAsync(Cart cart, CancellationToken cancellationToken = default) =>
        Serialized(() => OpenInternalAsync(cart, cancellationToken), cancellationToken);

    public Task<CheckoutPaid> CommitAsync(Cart cart, CheckoutConfirmRequest request, CancellationToken cancellationToken = default) =>
        Serialized(() => CommitInternalAsync(cart, request, cancellationToken), cancellationToken);

    public Task ReleaseAsync(Cart cart, string? orderCode, CancellationToken cancellationToken = default) =>
        Serialized(() => ReleaseInternalAsync(cart, orderCode, cancellationToken), cancellationToken);

    /// <summary>
    /// The Client takes no coupon reservations (the prepare protocol rejects carts with adjustments), so there is nothing to
    /// release here, and Local semantics are "without touching the bill". A prepared session is released by
    /// <see cref="ReleaseAsync"/>. Deliberately NOT a release command: the page also calls this when initialization failed,
    /// possibly while a prepare is still Unknown, and a state-changing release must never run blindly there.
    /// </summary>
    public Task ReleaseHoldsAsync(string? orderCode, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <summary>
    /// True while this actor and shift hold a settlement whose reply was never observed. The intent survives a
    /// restart, so a cashier coming back later is told to reconcile instead of being allowed to charge again.
    /// </summary>
    public Task<bool> HasUnknownPaymentAsync(CancellationToken cancellationToken = default) =>
        Serialized(async () =>
        {
            await BeginAsync(cancellationToken).ConfigureAwait(false);
            var settle = await settleIntents.LoadPendingPreparedSettlementAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
            Authorize();
            RequireUsable(settle);
            return settle.Command is not null;
        }, cancellationToken);

    /// <summary>
    /// Asks the Server what happened to the pending settlement. Only an exact-intent Replayed receipt counts, and
    /// the durable intent is cleared afterwards; anything else returns null so an unknown outcome is never shown
    /// as paid. Money is never taken here.
    /// </summary>
    public Task<CheckoutPaid?> ReconcileUnknownPaymentAsync(CancellationToken cancellationToken = default) =>
        Serialized(async () =>
        {
            await BeginAsync(cancellationToken).ConfigureAwait(false);
            var settle = await settleIntents.LoadPendingPreparedSettlementAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
            Authorize();
            RequireUsable(settle);
            if (settle.Command is not { } pendingSettle) return null;
            var committed = await Try(() => client.FindPreparedCheckoutSettlementAsync(pendingSettle, cancellationToken), cancellationToken).ConfigureAwait(false);
            Authorize();
            if (committed is not { Outcome: LanCashPaymentOutcome.Replayed } || !SettlementMatches(committed, pendingSettle)) return null;
            await ClearBestEffortAsync(pendingSettle.CommandId, pendingSettle.BillId, clearSettle: true).ConfigureAwait(false);
            _prepared.Remove(committed.OrderCode!);
            var session = new PaymentSession(committed.PaymentSessionId!, committed.OrderCode!, committed.Total!.Value,
                PaymentSessionStatus.Paid, [], DateTimeOffset.UtcNow, committed.PaidAt ?? DateTimeOffset.UtcNow,
                _actorId!, _actorName ?? "", _shiftId!, pendingSettle.ExpectedSessionVersion + 1);
            return new CheckoutPaid(session.OrderCode, session, false,
                $"Đơn {committed.OrderCode} đã được máy chủ xác nhận thanh toán thành công (khôi phục sau gián đoạn). Không thu tiền lại; kiểm tra Lịch sử giao dịch.");
        }, cancellationToken);

    /// <summary>
    /// Applies the booking's deposit to the prepared session through the Server, which owns the available balance,
    /// the CAS and the ledger effect. The Client sends intent only and never an amount.
    ///
    /// A lost reply is not a failure and not a success: the durable intent stays and pressing the action again
    /// resends the SAME command id, so the Server answers from its exact receipt instead of applying twice. That
    /// resend is the reconciliation for a deposit, which is why it does not use the payment reconcile surface.
    /// </summary>
    public Task<CheckoutSessionUpdate> ApplyDepositAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default) =>
        Serialized(() => ApplyDepositInternalAsync(cart, orderCode, cancellationToken), cancellationToken);

    private async Task<CheckoutSessionUpdate> ApplyDepositInternalAsync(Cart cart, string orderCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cart);
        await BeginAsync(cancellationToken).ConfigureAwait(false);
        if (depositIntents is null) throw Unsupported("áp dụng tiền cọc booking", orderCode);
        var state = _prepared.GetValueOrDefault(orderCode)
            ?? throw new InvalidOperationException("Phiên thanh toán chưa được mở trên thiết bị này hoặc không khớp mã đơn. Mở lại thanh toán.");
        if (cart.OpenBillId != state.BillId || cart.OpenBillRevision != state.BillRevision || cart.Total != state.Total ||
            cart.PaymentSnapshotKey() != state.SnapshotKey)
            throw new InvalidOperationException("Cart changed; reopen checkout.");
        if (cart.Reservation is not { } reservation || string.IsNullOrWhiteSpace(reservation.Id))
            throw new InvalidOperationException("Đơn không có booking để áp dụng tiền cọc.");

        var pending = await depositIntents.LoadPendingPreparedDepositAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        Authorize();
        RequireUsable(pending);
        LanApplyDepositCommand command;
        if (pending.Command is { } original)
        {
            // The same intent may be resent; a different bill, session or booking cannot.
            if (original.BillId != state.BillId || original.SessionId != state.SessionId ||
                original.ReservationId != reservation.Id)
                throw new CheckoutOperationException(
                    "Đang có yêu cầu tiền cọc chưa rõ kết quả cho booking hoặc phiên khác. Gửi lại đúng yêu cầu cũ để máy chủ đối soát; không tạo yêu cầu mới.");
            command = original;
        }
        else
        {
            command = new LanApplyDepositCommand(Guid.NewGuid(), state.BillId, state.BillRevision, state.SessionId,
                state.SessionVersion, reservation.Id);
            await depositIntents.SavePendingPreparedDepositAsync(command, _actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        }

        var result = await Try(() => client.ApplyPreparedDepositAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
        Authorize();
        if (result is { Outcome: LanCashPaymentOutcome.Applied or LanCashPaymentOutcome.Replayed })
        {
            if (!TryParseDepositSession(result, command, out var session))
                throw new CheckoutOperationException(
                    "Máy chủ trả về kết quả tiền cọc không khớp yêu cầu. Không áp dụng gì; liên hệ hỗ trợ để đối soát.")
                { OutcomeUnknown = true };
            await ClearBestEffortAsync(Guid.Empty, state.BillId, clearSettle: false, command.CommandId).ConfigureAwait(false);
            // Later steps (settle) must build on the session version the Server actually stored.
            _prepared[orderCode] = state with { SessionVersion = session.Version };
            var applied = result.Outcome == LanCashPaymentOutcome.Replayed
                ? $"Tiền cọc {Money.Format(result.AppliedAmount)} đã được máy chủ ghi nhận trước đó (khôi phục sau gián đoạn)."
                : $"Đã áp dụng {Money.Format(result.AppliedAmount)} tiền cọc. Khoản liability chỉ được khấu trừ khi đơn thanh toán thành công.";
            return new CheckoutSessionUpdate(session, applied);
        }
        if (result is not null)
        {
            // A definite refusal changes nothing, so the intent is cleared and the reason reported as-is.
            await ClearBestEffortAsync(Guid.Empty, state.BillId, clearSettle: false, command.CommandId).ConfigureAwait(false);
            throw new CheckoutOperationException(result.Outcome switch
            {
                LanCashPaymentOutcome.Invalid => result.Message ?? "Máy chủ từ chối áp dụng tiền cọc cho booking này.",
                LanCashPaymentOutcome.Missing => "Phiên thanh toán hoặc đơn đã thay đổi trên máy chủ. Mở lại thanh toán.",
                _ => "Yêu cầu tiền cọc đã thay đổi trên máy chủ. Mở lại thanh toán và thử lại."
            });
        }
        throw new CheckoutOperationException(
            "Chưa rõ máy chủ đã áp dụng tiền cọc hay chưa (mất kết nối/phản hồi). KHÔNG thu tiền lại. Gửi lại đúng yêu cầu để máy chủ đối soát.",
            DisplaySession(state, PaymentSessionStatus.AwaitingPayment, state.SessionVersion)) { OutcomeUnknown = true };
    }

    /// <summary>Accepts only the session the Server stored for this exact intent, deposit line included.</summary>
    private static bool TryParseDepositSession(LanApplyDepositResult result, LanApplyDepositCommand command,
        out PaymentSession session)
    {
        session = null!;
        if (result.SessionJson is null || result.AppliedAmount <= 0m) return false;
        PaymentSession? parsed;
        try { parsed = JsonSerializer.Deserialize<PaymentSession>(result.SessionJson, Json); }
        catch (JsonException) { return false; }
        if (parsed is null || parsed.Id != command.SessionId || parsed.OrderCode != result.OrderCode) return false;
        if (!parsed.Lines.Any(line => line.Method == PaymentMethod.DepositCredit &&
            line.Reference == command.ReservationId && line.Amount == result.AppliedAmount)) return false;
        session = parsed;
        return true;
    }

    /// <summary>
    /// Asks the Server for a provider QR on the prepared session. The Client sends the SPLIT INTENT - the cash part the
    /// customer pays - derived from the remaining the Server last reported; the Server derives the QR amount itself.
    ///
    /// A lost reply keeps the durable intent: pressing the action again resends the SAME command id, so the Server
    /// answers from its exact receipt instead of issuing a second QR. That resend IS the reconciliation for a QR.
    /// </summary>
    public Task<CheckoutSessionUpdate> CreateQrAsync(Cart cart, string orderCode, decimal amount, CancellationToken cancellationToken = default) =>
        Serialized(() => CreateProviderInternalAsync(cart, orderCode, LanSessionProviderKind.Qr, cancellationToken, amount), cancellationToken);

    private async Task<CheckoutSessionUpdate> CreateProviderInternalAsync(Cart cart, string orderCode,
        LanSessionProviderKind kind, CancellationToken cancellationToken, decimal? requestedAmount = null)
    {
        ArgumentNullException.ThrowIfNull(cart);
        await BeginAsync(cancellationToken).ConfigureAwait(false);
        if (qrIntents is null) throw Unsupported("tạo QR PayOS", orderCode);
        var state = RequirePrepared(cart, orderCode);
        // A terminal takes the whole remaining; a QR transfer takes what the cashier asked for (split sends less).
        var amount = kind == LanSessionProviderKind.Edc ? state.Remaining : requestedAmount ?? 0m;
        if (amount <= 0m || amount > state.Remaining)
            throw new InvalidOperationException("Số tiền QR phải lớn hơn 0 và không vượt phần còn lại của phiên.");
        // The Server derives qr = remaining - cash, so the Client sends the cash part it is NOT charging by transfer.
        var cashPart = state.Remaining - amount;

        var pending = await qrIntents.LoadPendingSessionQrAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        Authorize();
        RequireUsable(pending);
        LanCreateSessionQrCommand command;
        if (pending.Command is { } original)
        {
            if (original.BillId != state.BillId || original.SessionId != state.SessionId)
                throw new CheckoutOperationException(
                    "Đang có yêu cầu QR chưa rõ kết quả cho phiên khác. Gửi lại đúng yêu cầu cũ để máy chủ đối soát; không tạo yêu cầu mới.");
            command = original;
        }
        else
        {
            command = new(Guid.NewGuid(), state.BillId, state.BillRevision, state.SessionId, state.SessionVersion, cashPart, kind);
            await qrIntents.SavePendingSessionQrAsync(command, _actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        }

        var result = await Try(() => client.CreateSessionQrAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
        Authorize();
        if (result is { Outcome: LanQrRecoveryOutcome.Recorded } && result.Session is not null)
        {
            // Keep the bound creation intent until settlement: it is the restart/lost-status-reply recovery anchor.
            _prepared[orderCode] = state with { SessionVersion = result.Session.Version, Remaining = result.Session.Remaining };
            // The page renders TransientQrPayload, not the status line: putting the payload in Status would hide the QR.
            return new CheckoutSessionUpdate(result.Session, null, result.Payload);
        }
        if (result is { Outcome: LanQrRecoveryOutcome.Conflict or LanQrRecoveryOutcome.Missing })
        {
            await ClearBestEffortAsync(Guid.Empty, state.BillId, clearSettle: false, qrCommandId: command.CommandId).ConfigureAwait(false);
            throw new CheckoutOperationException(result.Outcome == LanQrRecoveryOutcome.Missing
                ? "Phiên thanh toán hoặc đơn đã thay đổi trên máy chủ. Mở lại thanh toán."
                : "Máy chủ từ chối tạo QR cho phiên này (QR hoặc chia tiền có thể đang tắt, hoặc phiên đã đổi). Mở lại thanh toán.");
        }
        throw new CheckoutOperationException(
            "Chưa rõ máy chủ đã tạo QR hay chưa (mất kết nối/phản hồi). Gửi lại đúng yêu cầu để máy chủ đối soát.",
            DisplaySession(state, PaymentSessionStatus.AwaitingPayment, state.SessionVersion)) { OutcomeUnknown = true };
    }

    /// <summary>
    /// Reconciles the pending QR against the Server's exact receipt: a recorded QR is returned with its payload, and
    /// anything unresolved stays unknown rather than being reported as a QR the customer could scan.
    /// </summary>
    public Task<CheckoutSessionUpdate> CheckProviderAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default) =>
        Serialized(() => CheckProviderInternalAsync(cart, orderCode, cancellationToken), cancellationToken);

    private async Task<CheckoutSessionUpdate> CheckProviderInternalAsync(Cart cart, string orderCode,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cart);
        await BeginAsync(cancellationToken).ConfigureAwait(false);
        if (qrIntents is null) throw Unsupported("kiểm tra giao dịch nhà cung cấp (QR/EDC)", orderCode);
        var state = RequirePrepared(cart, orderCode);
        var pending = await qrIntents.LoadPendingSessionQrAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        Authorize();
        RequireUsable(pending);
        if (pending.Command is not { } command)
            throw new CheckoutOperationException("Không có yêu cầu QR nào đang chờ để kiểm tra trên thiết bị này.");
        if (command.BillId != state.BillId || command.SessionId != state.SessionId)
            throw new CheckoutOperationException("Yêu cầu nhà cung cấp đang chờ thuộc phiên khác. Không thu lại tiền.");
        // Receipt is recovery only, NEVER a live provider query. On restart it supplies the current SERVER version,
        // so a lost observation reply cannot strand the client on an obsolete CAS or trigger another create/charge.
        var recovered = await Try(() => client.FindSessionQrAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
        Authorize();
        if (recovered is { Outcome: LanQrRecoveryOutcome.Recorded, Session: { } observed })
        {
            state = state with { SessionVersion = observed.Version, Remaining = observed.Remaining };
            _prepared[orderCode] = state;
            if (!_providerChecks.TryGetValue(orderCode, out var statusCommand))
                _providerChecks[orderCode] = statusCommand = new(Guid.NewGuid(), state.BillId, state.BillRevision,
                    state.SessionId, state.SessionVersion, command.Kind);
            var result = await Try(() => client.FindSessionQrStatusAsync(statusCommand, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
            result ??= await Try(() => client.RefreshSessionQrAsync(statusCommand, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
            Authorize();
            if (result is { Outcome: LanQrRecoveryOutcome.Recorded, Session: { } refreshed })
            {
                _providerChecks.Remove(orderCode);
                _prepared[orderCode] = state with { SessionVersion = refreshed.Version, Remaining = refreshed.Remaining };
                return new CheckoutSessionUpdate(refreshed, null, result.Payload ?? recovered.Payload);
            }
            if (result is { Outcome: LanQrRecoveryOutcome.Conflict }) _providerChecks.Remove(orderCode);
            // The creation receipt already proves this QR exists. Status is a best-effort upgrade, not a prerequisite
            // for showing a recoverable payload. Pending remains pending; no claim of payment or order commit.
            return new CheckoutSessionUpdate(observed, null, recovered.Payload);
        }
        throw new CheckoutOperationException(
            "Máy chủ chưa xác nhận được QR của phiên này. KHÔNG thu tiền mặt cho phần QR. Thử lại sau hoặc mở lại thanh toán.",
            DisplaySession(state, PaymentSessionStatus.AwaitingPayment, state.SessionVersion)) { OutcomeUnknown = true };
    }

    /// <summary>
    /// Sends the whole remaining to the Server's integrated terminal. Intent only: the terminal is the authority on
    /// whether the card was charged, and the Server records exactly what the terminal answered.
    /// </summary>
    public Task<CheckoutSessionUpdate> CreateEdcAsync(Cart cart, string orderCode, CancellationToken cancellationToken = default) =>
        Serialized(() => CreateProviderInternalAsync(cart, orderCode, LanSessionProviderKind.Edc, cancellationToken), cancellationToken);
    /// <summary>The prepared facts for this bill, or a refusal that never invents session state.</summary>
    private Prepared RequirePrepared(Cart cart, string orderCode)
    {
        var state = _prepared.GetValueOrDefault(orderCode)
            ?? throw new InvalidOperationException("Phiên thanh toán chưa được mở trên thiết bị này hoặc không khớp mã đơn. Mở lại thanh toán.");
        if (cart.OpenBillId != state.BillId || cart.OpenBillRevision != state.BillRevision ||
            cart.PaymentSnapshotKey() != state.SnapshotKey)
            throw new InvalidOperationException("Cart changed; reopen checkout.");
        return state;
    }

    /// <summary>No Server print/invoice command exists. Never fabricates a printed/invoiced state.</summary>
    public Task<CheckoutReceiptResult> CompleteAsync(string orderCode, CancellationToken cancellationToken = default) =>
        Serialized(() =>
        {
            Authorize();
            return Task.FromResult(new CheckoutReceiptResult(false,
                $"Đơn {orderCode} đã được máy chủ ghi nhận thanh toán, nhưng máy chủ chưa có lệnh in bill/hóa đơn cho máy khách (giao thức chưa hỗ trợ). " +
                "Chưa in và chưa xuất hóa đơn; mở Lịch sử giao dịch trên máy chủ để in lại. Không thu tiền lần hai.",
                null, null, true, false));
        }, cancellationToken);

    private CheckoutOperationException Unsupported(string operation, string? orderCode) =>
        new(UnsupportedPrefix + operation + ".",
            orderCode is not null && _prepared.TryGetValue(orderCode, out var state) ? DisplaySession(state, PaymentSessionStatus.AwaitingPayment, state.SessionVersion) : null);

    // ---- open ---------------------------------------------------------------------------------------------------

    private async Task<CheckoutOpenResult> OpenInternalAsync(Cart cart, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cart);
        RequireSavedBill(cart);
        await BeginAsync(cancellationToken).ConfigureAwait(false);
        var billId = cart.OpenBillId!;
        var revision = cart.OpenBillRevision;
        var key = cart.PaymentSnapshotKey();

        // One unresolved Client intent at a time, in dependency order: release, then settlement, then preparation.
        var release = await releaseIntents.LoadPendingReleasePaymentIntentAsync(cancellationToken).ConfigureAwait(false);
        Authorize();
        if (release.Status is LanReleasePaymentIntentLoadStatus.Invalid or LanReleasePaymentIntentLoadStatus.ServerMismatch)
            throw new CheckoutOperationException(release.RecoveryMessage ?? "Yêu cầu hủy phiên thanh toán đã lưu đang bị chặn; liên hệ hỗ trợ.");
        if (release.Command is not null)
            throw new CheckoutOperationException("Đang có yêu cầu hủy phiên thanh toán chưa rõ kết quả. Hoàn tất đối soát (quay lại bán hàng) trước khi mở thanh toán.");

        var settle = await settleIntents.LoadPendingPreparedSettlementAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        Authorize();
        RequireUsable(settle);
        if (settle.Command is { } pendingSettle)
        {
            if (pendingSettle.BillId != billId)
                throw new CheckoutOperationException("Đang có thanh toán chưa rõ kết quả cho một đơn khác. Mở lại đơn đó để đối soát; không thu tiền lại.");
            var committed = await Try(() => client.FindPreparedCheckoutSettlementAsync(pendingSettle, cancellationToken), cancellationToken).ConfigureAwait(false);
            Authorize();
            if (committed is { Outcome: LanCashPaymentOutcome.Replayed } && SettlementMatches(committed, pendingSettle))
            {
                await ClearBestEffortAsync(pendingSettle.CommandId, billId, clearSettle: true).ConfigureAwait(false);
                _prepared.Remove(committed.OrderCode!);
                throw new CheckoutOperationException(
                    $"Đơn {committed.OrderCode} đã được máy chủ xác nhận thanh toán thành công (khôi phục sau gián đoạn). Không thu tiền lại; kiểm tra Lịch sử giao dịch.",
                    new PaymentSession(committed.PaymentSessionId!, committed.OrderCode!, committed.Total!.Value, PaymentSessionStatus.Paid, [],
                        DateTimeOffset.UtcNow, committed.PaidAt ?? DateTimeOffset.UtcNow, _actorId!, _actorName ?? "", _shiftId!,
                        pendingSettle.ExpectedSessionVersion + 1));
            }
        }

        var prepare = await prepareIntents.LoadPendingCheckoutPreparationAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        Authorize();
        RequireUsable(prepare);
        if (settle.Command is not null && prepare.Command is null)
            throw new CheckoutOperationException("Có thanh toán chưa rõ kết quả nhưng thiếu dữ liệu phiên đã chuẩn bị. Không thu tiền lại; liên hệ hỗ trợ để đối soát.");

        LanPrepareCheckoutCommand command;
        var resumed = false;
        if (prepare.Command is { } pendingPrepare)
        {
            if (pendingPrepare.BillId != billId)
                throw new CheckoutOperationException($"Đang có phiên thanh toán chưa hoàn tất cho đơn khác (bill {pendingPrepare.BillId}). Mở lại đơn đó để hoàn tất hoặc quay lại bán hàng để hủy phiên.");
            if (pendingPrepare.ExpectedTableId != cart.DiningTable?.TableId)
                throw new CheckoutOperationException("Bàn của giỏ hàng khác yêu cầu chuẩn bị thanh toán đã lưu. Không tạo yêu cầu mới; liên hệ hỗ trợ để đối soát.");
            command = pendingPrepare;
            resumed = true;
        }
        else
        {
            if (cart.IsPaymentLocked)
                throw new InvalidOperationException("Bill đang khóa thanh toán (có thể do máy khác hoặc phiên cũ). Quay lại bán hàng và hủy phiên thanh toán trước khi thử lại.");
            var snapshot = await client.SalesBillSnapshotAsync(billId, cancellationToken).ConfigureAwait(false);
            Authorize();
            if (snapshot is null)
                throw new InvalidOperationException("Không tải được bill từ máy chủ, hoặc bill chứa nội dung chưa được hỗ trợ khi thanh toán từ máy khách.");
            if (snapshot.BillId != billId || snapshot.State != OpenBillState.Open || snapshot.Revision != revision)
                throw new InvalidOperationException("Bill đã thay đổi trên máy chủ. Tải lại bill trước khi thanh toán.");
            if (snapshot.RestoreBill().RestoreCart().PaymentSnapshotKey() != key)
                throw new InvalidOperationException("Giỏ hàng khác bill đã lưu trên máy chủ. Lưu/tải lại bill; máy khách không tự tính giá.");
            var (tableId, tableRevision) = await ResolveTableAsync(cart, cancellationToken).ConfigureAwait(false);
            RequireCartUnchanged(cart, billId, revision, key);
            command = new LanPrepareCheckoutCommand(Guid.NewGuid(), billId, revision, tableId, tableRevision);
            if (!LanCheckoutPreparationValidation.IsValid(command))
                throw new InvalidOperationException("Dữ liệu bill/bàn không hợp lệ để chuẩn bị thanh toán.");
        }

        var result = await PrepareCoreAsync(command, resumed, cancellationToken).ConfigureAwait(false);
        var prepared = ToPrepared(result, key);
        if (settle.Command is { } unresolved && (unresolved.SessionId != prepared.SessionId ||
            unresolved.ExpectedSessionVersion != prepared.SessionVersion || unresolved.ExpectedBillRevision != prepared.BillRevision))
            throw new CheckoutOperationException("Yêu cầu thanh toán chưa rõ kết quả không khớp phiên đã chuẩn bị. Không thu tiền lại; liên hệ hỗ trợ để đối soát.");
        // Hydrate the authoritative locked bill; the cart only gains revision/lock tracking, never new prices.
        var locked = await client.SalesBillSnapshotAsync(billId, cancellationToken).ConfigureAwait(false);
        Authorize();
        if (locked is null)
            throw new CheckoutOperationException("Phiên thanh toán đã được chuẩn bị nhưng chưa tải lại được bill từ máy chủ. Thử mở lại; không tạo phiên mới.", DisplaySession(prepared, PaymentSessionStatus.AwaitingPayment, prepared.SessionVersion));
        if (locked.BillId != billId || locked.State != OpenBillState.PaymentInProgress || locked.Revision != prepared.BillRevision)
        {
            if (locked.State == OpenBillState.Open && locked.Revision > prepared.BillRevision)
            {
                // The prepared session was released elsewhere: the immutable receipt is stale. Forget it.
                await ClearBestEffortAsync(command.CommandId, billId, clearSettle: false).ConfigureAwait(false);
                throw new InvalidOperationException("Phiên thanh toán đã chuẩn bị đã bị hủy hoặc thay đổi trên máy chủ. Mở lại thanh toán.");
            }
            throw new CheckoutOperationException("Bill trên máy chủ không khớp phiên thanh toán đã chuẩn bị. Giữ nguyên và đối soát; không thu tiền.", DisplaySession(prepared, PaymentSessionStatus.AwaitingPayment, prepared.SessionVersion));
        }
        if (locked.Total != prepared.Total || cart.Total != prepared.Total || locked.RestoreBill().RestoreCart().PaymentSnapshotKey() != key)
            throw new CheckoutOperationException("Tổng hoặc nội dung bill trên máy chủ khác giỏ hàng. Không thu tiền; quay lại bán hàng và tải lại bill.", DisplaySession(prepared, PaymentSessionStatus.AwaitingPayment, prepared.SessionVersion));
        RequireCartUnchanged(cart, billId, revision, key);
        cart.TrackBill(locked.RestoreBill());
        _prepared[prepared.OrderCode] = prepared;

        var caps = prepared.Capabilities;
        // Allowlisted display flags only. No provider endpoints, accounts or secret references ever reach the Client.
        var settings = new PaymentSettings(CashEnabled: caps.CashEnabled, QrEnabled: caps.QrEnabled, CardEnabled: caps.CardEnabled,
            SplitCashQrEnabled: caps.SplitCashQrEnabled, CardMode: caps.CardMode);
        // Configured is not implemented: the Server reports which operations IT can perform, and the shared page hides a
        // payment mode whose operation the Server did not claim. Reporting false here is what used to hide the dynamic QR,
        // the integrated terminal and the cash+QR split on every LAN client even when the Server could serve them.
        var qrAvailable = caps.QrEnabled && caps.CanCreateQr;
        var integratedEdc = caps.CardEnabled && caps.CardMode == EdcMode.Integrated && caps.CanAdvanceCard;
        string? message = null;
        if (settle.Command is { } waiting)
            message = $"Đang có yêu cầu thanh toán chưa rõ kết quả ({Describe(waiting.Tender)}). Không thu tiền lại; xác nhận lại ĐÚNG yêu cầu này để máy chủ đối soát.";
        else if (resumed)
            message = "Đã khôi phục phiên thanh toán đã chuẩn bị của ca hiện tại.";
        return new CheckoutOpenResult(prepared.OrderCode,
            DisplaySession(prepared, PaymentSessionStatus.AwaitingPayment, prepared.SessionVersion),
            new CheckoutCapabilities(settings, QrAvailable: qrAvailable, IntegratedEdcAvailable: integratedEdc,
                SplitFeatureEnabled: qrAvailable && caps.SplitCashQrEnabled),
            resumed, message);
    }

    private static void RequireSavedBill(Cart cart)
    {
        if (cart.IsEmpty || string.IsNullOrWhiteSpace(cart.OpenBillId) || cart.OpenBillRevision < 1)
            throw new InvalidOperationException(
                "Thanh toán trên máy khách cần bill đã được lưu trên máy chủ. Lưu bill trước; máy khách không tự tính giá hay tạo bill.");
    }

    private static void RequireCartUnchanged(Cart cart, string billId, int revision, string key)
    {
        if (cart.OpenBillId != billId || cart.OpenBillRevision != revision || cart.PaymentSnapshotKey() != key)
            throw new InvalidOperationException("Giỏ hàng đã thay đổi trong khi mở thanh toán. Mở lại thanh toán.");
    }

    private async Task<(string? TableId, string? Revision)> ResolveTableAsync(Cart cart, CancellationToken cancellationToken)
    {
        if (cart.DiningTable is not { } table) return (null, null);
        var tables = await client.TablesAsync(cancellationToken).ConfigureAwait(false);
        Authorize();
        var row = tables?.Tables.FirstOrDefault(item => item.Id == table.TableId);
        if (row?.Revision is not { Length: > 0 } revision)
            throw new InvalidOperationException("Không đọc được phiên bản bàn từ máy chủ. Tải lại bàn trước khi thanh toán.");
        return (table.TableId, revision);
    }

    private static void RequireUsable<TCommand>(LanCheckoutSessionIntentLoadResult<TCommand> loaded) where TCommand : class
    {
        if (loaded.IsSupportBlocked)
            throw new CheckoutOperationException(loaded.RecoveryMessage ?? "Yêu cầu thanh toán đã lưu đang bị chặn; liên hệ hỗ trợ.");
    }

    private Prepared ToPrepared(LanCheckoutPreparationResult result, string snapshotKey)
    {
        if (result.Outcome is not (LanCheckoutPreparationOutcome.Applied or LanCheckoutPreparationOutcome.Replayed) ||
            result.BillId is null || result.OrderCode is null || result.BillRevision is not { } billRevision ||
            result.Session is not { } session || result.Capabilities is not { } capabilities)
            throw new CheckoutOperationException("Máy chủ trả về phiên thanh toán không đầy đủ. Không thu tiền; đối soát.");
        return new(result.BillId, result.OrderCode, billRevision, result.TableId, result.TableRevision, session.Id, session.Version,
            session.Total, session.Remaining, capabilities, snapshotKey, DateTimeOffset.UtcNow);
    }

    /// <summary>
    /// Display-only read model of the Server's session: no lines, observation time as timestamps, never mutated or
    /// persisted by the Client. Money state of record is only ever the Server's.
    /// </summary>
    private PaymentSession DisplaySession(Prepared state, PaymentSessionStatus status, int version) =>
        new(state.SessionId, state.OrderCode, state.Total, status, [], state.ObservedAt, state.ObservedAt,
            _actorId ?? "", _actorName ?? "", _shiftId ?? "", version, state.SnapshotKey);

    private async Task<LanCheckoutPreparationResult> PrepareCoreAsync(LanPrepareCheckoutCommand command, bool alreadyPending,
        CancellationToken cancellationToken)
    {
        if (alreadyPending)
        {
            // The original command may already have committed: look it up first.
            var found = await Try(() => client.FindCheckoutPreparationReceiptAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
            Authorize();
            if (found is { Outcome: LanCheckoutPreparationOutcome.Replayed }) return found;
        }
        else
        {
            // Durable BEFORE the POST: a crash or lost reply can then only ever resend this exact command ID.
            await prepareIntents.SavePendingCheckoutPreparationAsync(command, _actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
            Authorize();
        }
        var posted = await Try(() => client.PrepareCheckoutAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
        Authorize();
        if (posted is { Outcome: LanCheckoutPreparationOutcome.Applied or LanCheckoutPreparationOutcome.Replayed }) return posted;
        if (posted is not null)
        {
            // Definitive server answer that nothing was prepared: the intent has served its purpose.
            await prepareIntents.ClearPendingCheckoutPreparationAsync(command.CommandId, _actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
            throw posted.Outcome switch
            {
                LanCheckoutPreparationOutcome.Missing => new InvalidOperationException("Không tìm thấy bill trên máy chủ. Tải lại danh sách bill."),
                LanCheckoutPreparationOutcome.Conflict => new InvalidOperationException("Bill hoặc bàn đã thay đổi, đã bị khóa hoặc đã thanh toán trên máy chủ. Tải lại bill trước khi thanh toán."),
                LanCheckoutPreparationOutcome.ChangedIntent => new InvalidOperationException("Yêu cầu chuẩn bị thanh toán xung đột với một yêu cầu khác cùng mã. Liên hệ hỗ trợ."),
                _ => new InvalidOperationException("Máy chủ từ chối chuẩn bị thanh toán (bill có chính sách chưa hỗ trợ, thiếu giá hoặc cấu hình thanh toán không hợp lệ). Chưa lưu gì.")
            };
        }
        // Unknown: only the exact original receipt can prove the outcome. Keep the intent either way.
        var receipt = await Try(() => client.FindCheckoutPreparationReceiptAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
        Authorize();
        if (receipt is { Outcome: LanCheckoutPreparationOutcome.Replayed }) return receipt;
        throw new CheckoutOperationException(
            "Chưa rõ máy chủ đã chuẩn bị phiên thanh toán hay chưa (mất kết nối/phản hồi). Giữ nguyên yêu cầu và thử mở lại thanh toán; không tạo yêu cầu mới.");
    }

    // ---- commit -------------------------------------------------------------------------------------------------

    private async Task<CheckoutPaid> CommitInternalAsync(Cart cart, CheckoutConfirmRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cart);
        ArgumentNullException.ThrowIfNull(request);
        await BeginAsync(cancellationToken).ConfigureAwait(false);
        if (_committed.TryGetValue(request.OrderCode, out var done))
        {
            if (done.Request != request) throw new InvalidOperationException("Changed replay refused.");
            return done.Result; // exact in-instance replay; the Server receipt is the durable authority
        }
        // Provider settlements share one path: the Server confirms the funding with ITS provider and commits the order
        // from the session. That covers a QR transfer, a cash+QR split, and a card charged on an integrated terminal -
        // for the last one the Server settles from the terminal's own confirmation, never from the Client's word.
        var providerKind = request.Tender switch
        {
            CheckoutTender.Qr or CheckoutTender.Split => LanSessionProviderKind.Qr,
            CheckoutTender.Card when _prepared.GetValueOrDefault(request.OrderCode)?.Capabilities.CardMode == EdcMode.Integrated
                => LanSessionProviderKind.Edc,
            _ => (LanSessionProviderKind?)null
        };
        if (providerKind is { } kind)
        {
            if (qrSettlementIntents is null)
                throw Unsupported(kind == LanSessionProviderKind.Edc ? "thanh toán EDC tích hợp"
                    : request.Tender == CheckoutTender.Split ? "thanh toán kết hợp tiền mặt + QR" : "thanh toán QR PayOS",
                    request.OrderCode);
            var qrState = RequirePrepared(cart, request.OrderCode);
            var qrPending = await qrSettlementIntents.LoadPendingSessionQrSettlementAsync(_actorId!, _shiftId!, cancellationToken)
                .ConfigureAwait(false);
            Authorize();
            RequireUsable(qrPending);
            LanSettleSessionQrCommand qrCommand;
            if (qrPending.Command is { } originalQr)
            {
                if (originalQr.BillId != qrState.BillId || originalQr.SessionId != qrState.SessionId ||
                    originalQr.Kind != kind)
                    throw new CheckoutOperationException(
                        "Đang có yêu cầu quyết toán chưa rõ kết quả cho phiên hoặc phương thức khác. Gửi lại đúng yêu cầu cũ để máy chủ đối soát.");
                qrCommand = originalQr;
            }
            else
            {
                // Only a split carries a cash part; the Server checks it against the funded provider line on its own session.
                qrCommand = new(Guid.NewGuid(), qrState.BillId, qrState.BillRevision, qrState.SessionId, qrState.SessionVersion,
                    request.Tender == CheckoutTender.Split ? request.CashAllocation : 0m,
                    request.Tender == CheckoutTender.Split ? request.SplitTendered : 0m, kind);
                await qrSettlementIntents.SavePendingSessionQrSettlementAsync(qrCommand, _actorId!, _shiftId!, cancellationToken)
                    .ConfigureAwait(false);
            }
            // A command this device cannot even encode must never be reported as an unknown network outcome: the
            // request was never sent, so offering "reconcile the payment" invites the cashier to chase a payment that
            // does not exist. The pinned client would return null for it, which is indistinguishable from a lost reply.
            if (LanCreateSessionQrValidation.Normalize(qrCommand) is null)
                throw new CheckoutOperationException(
                    "Yêu cầu quyết toán chưa hợp lệ trên máy này (phiên " + qrState.SessionId + ", phiên bản "
                    + qrState.SessionVersion + ", bill rev " + qrState.BillRevision + "). Chưa gửi lên máy chủ và chưa thu tiền; mở lại thanh toán.");
            var settled = await Try(() => client.SettleSessionQrAsync(qrCommand, cancellationToken), cancellationToken)
                .ConfigureAwait(false);
            Authorize();
            if (settled is { Outcome: LanQrRecoveryOutcome.Recorded, Session: { } paidSession })
            {
                await ClearBestEffortAsync(Guid.Empty, qrState.BillId, clearSettle: false,
                    qrSettlementCommandId: qrCommand.CommandId).ConfigureAwait(false);
                if (qrIntents is not null)
                {
                    var created = await qrIntents.LoadPendingSessionQrAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
                    if (created.Command is { } completed && completed.SessionId == paidSession.Id)
                        await ClearBestEffortAsync(Guid.Empty, qrState.BillId, clearSettle: false,
                            qrCommandId: completed.CommandId).ConfigureAwait(false);
                }
                _providerChecks.Remove(request.OrderCode);
                var qrPaid = new CheckoutPaid(paidSession.OrderCode, paidSession, false, null);
                _committed[request.OrderCode] = (request, qrPaid);
                _prepared.Remove(request.OrderCode);
                Authorize();
                return qrPaid;
            }
            if (settled is { Outcome: LanQrRecoveryOutcome.Conflict or LanQrRecoveryOutcome.Missing })
            {
                await ClearBestEffortAsync(Guid.Empty, qrState.BillId, clearSettle: false,
                    qrSettlementCommandId: qrCommand.CommandId).ConfigureAwait(false);
                throw new CheckoutOperationException(settled.Outcome == LanQrRecoveryOutcome.Missing
                    ? "Phiên thanh toán hoặc đơn đã thay đổi trên máy chủ. Mở lại thanh toán."
                    : "Máy chủ từ chối quyết toán QR cho phiên này (QR có thể chưa được khách trả hoặc phiên đã đổi). Kiểm tra thanh toán trước khi thử lại.");
            }
            throw new CheckoutOperationException(
                "Chưa rõ máy chủ đã ghi nhận thanh toán QR hay chưa (mất kết nối/phản hồi). KHÔNG thu tiền lại. Kiểm tra kết quả thanh toán.",
                DisplaySession(qrState, PaymentSessionStatus.AwaitingPayment, qrState.SessionVersion)) { OutcomeUnknown = true };
        }
        var state = _prepared.GetValueOrDefault(request.OrderCode)
            ?? throw new InvalidOperationException("Phiên thanh toán chưa được mở trên thiết bị này hoặc không khớp mã đơn. Mở lại thanh toán.");
        if (cart.OpenBillId != state.BillId || cart.OpenBillRevision != state.BillRevision || cart.Total != state.Total ||
            cart.PaymentSnapshotKey() != state.SnapshotKey)
            throw new InvalidOperationException("Cart changed; reopen checkout.");

        var tender = BuildTender(state, request);
        var command = LanPreparedSettlementValidation.Normalize(new LanSettlePreparedCheckoutCommand(Guid.NewGuid(), state.BillId,
            state.BillRevision, state.SessionId, state.SessionVersion, tender, null, request.Note, request.Tender == CheckoutTender.Card
                && request.ConfirmIndependentEdc))
            ?? throw new InvalidOperationException("Số tiền, mã tham chiếu hoặc ghi chú thanh toán không hợp lệ (VND nguyên, tiền khách đưa đủ phần tiền mặt, mã EDC ≤128 ký tự).");

        var pending = await settleIntents.LoadPendingPreparedSettlementAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        Authorize();
        RequireUsable(pending);
        var alreadyPending = false;
        if (pending.Command is { } original)
        {
            // Reuse the ORIGINAL command ID, and only for the exact same intent. A different tender cannot be sent
            // while the earlier one may have committed.
            if (!SameIntent(original, command))
                throw new CheckoutOperationException(
                    $"Đang có yêu cầu thanh toán chưa rõ kết quả ({Describe(original.Tender)}). Xác nhận lại đúng yêu cầu đó để đối soát; không đổi phương thức/số tiền lúc này.",
                    DisplaySession(state, PaymentSessionStatus.AwaitingPayment, state.SessionVersion));
            command = original;
            alreadyPending = true;
        }

        var result = await SettleCoreAsync(command, alreadyPending, state, cancellationToken).ConfigureAwait(false);

        // Committed. Record BEFORE any identity re-check so a changed actor cannot make the paid result disappear.
        var total = result.Total ?? state.Total;
        var session = new PaymentSession(state.SessionId, result.OrderCode ?? state.OrderCode, total, PaymentSessionStatus.Paid, [],
            state.ObservedAt, result.PaidAt ?? DateTimeOffset.UtcNow, _actorId!, _actorName ?? "", _shiftId!, state.SessionVersion + 1, state.SnapshotKey);
        var tableMismatch = !string.Equals(state.TableId, result.TableId, StringComparison.Ordinal);
        var warnings = new List<string>();
        if (tableMismatch)
            warnings.Add("Đã lưu thanh toán; máy chủ không xác nhận cập nhật trạng thái bàn đúng bàn của đơn. Cần kiểm tra bàn thủ công.");
        if (total != state.Total)
            warnings.Add("Tổng máy chủ ghi nhận khác tổng đã chuẩn bị; đối soát với Lịch sử giao dịch.");
        var paid = new CheckoutPaid(session.OrderCode, session, tableMismatch, warnings.Count == 0 ? null : string.Join(" ", warnings));
        _committed[request.OrderCode] = (request, paid);
        _prepared.Remove(request.OrderCode);
        await ClearBestEffortAsync(command.CommandId, state.BillId, clearSettle: true).ConfigureAwait(false);
        Authorize();
        return paid;
    }

    private static LanCheckoutTender BuildTender(Prepared state, CheckoutConfirmRequest request)
    {
        var caps = state.Capabilities;
        switch (request.Tender)
        {
            case CheckoutTender.Cash:
                if (!caps.CashEnabled) throw new InvalidOperationException("Payment method disabled.");
                // Same allocation the local gateway applies: the whole stored remaining total in cash.
                return new LanCheckoutTender(state.Total, request.Tendered, 0m, null);
            case CheckoutTender.Card:
                if (!caps.CardEnabled) throw new InvalidOperationException("Payment method disabled.");
                if (caps.CardMode != EdcMode.Independent)
                    throw new CheckoutOperationException(UnsupportedPrefix + "EDC tích hợp (chỉ hỗ trợ EDC độc lập có xác nhận thủ công).");
                if (!request.ConfirmIndependentEdc || string.IsNullOrWhiteSpace(request.Reference))
                    throw new InvalidOperationException("Confirm independent EDC success and supply its reference.");
                return new LanCheckoutTender(0m, 0m, state.Total, request.Reference.Trim());
            default:
                throw new InvalidOperationException("Phương thức thanh toán không hợp lệ.");
        }
    }

    private static bool SameIntent(LanSettlePreparedCheckoutCommand left, LanSettlePreparedCheckoutCommand right) =>
        left with { CommandId = Guid.Empty } == right with { CommandId = Guid.Empty };

    private static string Describe(LanCheckoutTender tender) => tender.CardAmount > 0m
        ? tender.CashAmount > 0m ? "tiền mặt + thẻ EDC" : "thẻ EDC"
        : "tiền mặt";

    private async Task<LanCashPaymentResult> SettleCoreAsync(LanSettlePreparedCheckoutCommand command, bool alreadyPending,
        Prepared state, CancellationToken cancellationToken)
    {
        var session = DisplaySession(state, PaymentSessionStatus.AwaitingPayment, state.SessionVersion);
        if (alreadyPending)
        {
            var found = await Try(() => client.FindPreparedCheckoutSettlementAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
            Authorize();
            if (found is { Outcome: LanCashPaymentOutcome.Replayed } && SettlementMatches(found, command)) return found;
        }
        else
        {
            // A payment intent: durable BEFORE the POST, bound to server + actor + shift.
            await settleIntents.SavePendingPreparedSettlementAsync(command, _actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
            Authorize();
        }
        var posted = await Try(() => client.SettlePreparedCheckoutAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
        // No Authorize() here: a committed payment must be recorded by the caller before an identity change can throw.
        if (posted is { Outcome: LanCashPaymentOutcome.Applied or LanCashPaymentOutcome.Replayed } && SettlementMatches(posted, command))
            return posted;
        if (posted is not null && posted.Outcome is not (LanCashPaymentOutcome.Applied or LanCashPaymentOutcome.Replayed))
        {
            Authorize();
            // Definitive: nothing was settled by this command. Conflict/Missing also mean the prepared session is gone.
            await settleIntents.ClearPendingPreparedSettlementAsync(command.CommandId, _actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
            if (posted.Outcome is LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.Missing or LanCashPaymentOutcome.ChangedIntent)
            {
                await ClearBestEffortAsync(Guid.Empty, state.BillId, clearSettle: false).ConfigureAwait(false);
                _prepared.Remove(state.OrderCode);
            }
            throw posted.Outcome switch
            {
                LanCashPaymentOutcome.Invalid => new CheckoutOperationException(
                    "Máy chủ từ chối thanh toán (số tiền không khớp tổng, phương thức bị tắt hoặc thiếu xác nhận EDC). Chưa thu tiền; kiểm tra rồi thử lại.", session),
                LanCashPaymentOutcome.ChangedIntent => new CheckoutOperationException(
                    "Yêu cầu thanh toán xung đột với một yêu cầu khác cùng mã. Không thu tiền lại; liên hệ hỗ trợ.", session),
                _ => new CheckoutOperationException(
                    "Phiên thanh toán đã thay đổi hoặc đã được xử lý trên máy chủ (có thể máy khác đã thu tiền). Không thu tiền lại; mở lại thanh toán và kiểm tra Lịch sử giao dịch.", session)
            };
        }
        // Unknown (null, or an unusable reply): the exact original receipt is the only proof. Keep the intent.
        Authorize();
        var receipt = await Try(() => client.FindPreparedCheckoutSettlementAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
        if (receipt is { Outcome: LanCashPaymentOutcome.Replayed } && SettlementMatches(receipt, command)) return receipt;
        Authorize();
        throw new CheckoutOperationException(
            "Chưa rõ máy chủ đã ghi nhận thanh toán hay chưa (mất kết nối/phản hồi). KHÔNG thu tiền lại. Bấm Kiểm tra kết quả thanh toán để máy chủ đối soát.",
            session) { OutcomeUnknown = true };
    }

    private static bool SettlementMatches(LanCashPaymentResult result, LanSettlePreparedCheckoutCommand command) =>
        result.BillId == command.BillId && result.PaymentSessionId == command.SessionId &&
        !string.IsNullOrWhiteSpace(result.OrderCode) && result.Total is > 0m && result.BillRevision > command.ExpectedBillRevision;

    // ---- release ------------------------------------------------------------------------------------------------

    private async Task ReleaseInternalAsync(Cart cart, string? orderCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cart);
        await BeginAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(cart.OpenBillId)) return;
        if (orderCode is not null && _committed.ContainsKey(orderCode)) return; // paid: nothing to release
        var billId = cart.OpenBillId!;

        // A settlement that may have committed must be reconciled; releasing could unlock a bill that was paid.
        var settle = await settleIntents.LoadPendingPreparedSettlementAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        Authorize();
        RequireUsable(settle);
        if (settle.Command is { } waiting && waiting.BillId == billId)
            throw new CheckoutOperationException("Có thanh toán chưa rõ kết quả. Không hủy phiên để tránh mở khóa bill có thể đã thu tiền; mở lại thanh toán để đối soát.");
        var prepare = await prepareIntents.LoadPendingCheckoutPreparationAsync(_actorId!, _shiftId!, cancellationToken).ConfigureAwait(false);
        Authorize();
        RequireUsable(prepare);
        var pendingRelease = await releaseIntents.LoadPendingReleasePaymentIntentAsync(cancellationToken).ConfigureAwait(false);
        Authorize();
        if (pendingRelease.Status is LanReleasePaymentIntentLoadStatus.Invalid or LanReleasePaymentIntentLoadStatus.ServerMismatch)
            throw new CheckoutOperationException(pendingRelease.RecoveryMessage ?? "Yêu cầu hủy phiên thanh toán đã lưu đang bị chặn; liên hệ hỗ trợ.");

        LanReleasePaymentCommand command;
        var alreadyPending = false;
        if (pendingRelease.Command is { } original)
        {
            if (original.BillId != billId)
                throw new CheckoutOperationException("Đang có yêu cầu hủy phiên chưa rõ kết quả cho đơn khác. Mở lại đơn đó để đối soát.");
            command = original;
            alreadyPending = true;
        }
        else
        {
            var state = (orderCode is not null ? _prepared.GetValueOrDefault(orderCode) : null)
                ?? _prepared.Values.FirstOrDefault(item => item.BillId == billId);
            int revision;
            string? tableId, tableRevision;
            if (state is not null)
                (revision, tableId, tableRevision) = (state.BillRevision, state.TableId, state.TableRevision);
            else if (prepare.Command is { } stored && stored.BillId == billId)
            {
                // Restart: recover the SAME preparation by exact receipt; if it cannot be proven, do not guess.
                var receipt = await Try(() => client.FindCheckoutPreparationReceiptAsync(stored, cancellationToken), cancellationToken).ConfigureAwait(false);
                Authorize();
                if (receipt is not { Outcome: LanCheckoutPreparationOutcome.Replayed, BillRevision: { } receiptRevision })
                    throw new CheckoutOperationException("Chưa rõ phiên thanh toán đã chuẩn bị. Giữ nguyên yêu cầu và thử lại; không hủy mù.");
                (revision, tableId, tableRevision) = (receiptRevision, receipt.TableId, receipt.TableRevision);
            }
            else if (!cart.IsPaymentLocked) return; // nothing prepared or locked by this device
            else
            {
                revision = cart.OpenBillRevision;
                (tableId, tableRevision) = await ResolveTableAsync(cart, cancellationToken).ConfigureAwait(false);
            }
            command = new LanReleasePaymentCommand(Guid.NewGuid(), billId, revision, tableId, tableRevision);
            await releaseIntents.SavePendingReleasePaymentIntentAsync(command, cancellationToken).ConfigureAwait(false);
            Authorize();
        }

        var released = await ResolveReleaseAsync(command, alreadyPending, cancellationToken).ConfigureAwait(false);
        await TryAsync(() => releaseIntents.ClearPendingReleasePaymentIntentAsync(command.CommandId, cancellationToken)).ConfigureAwait(false);
        await ClearBestEffortAsync(Guid.Empty, billId, clearSettle: false).ConfigureAwait(false);
        foreach (var key in _prepared.Where(item => item.Value.BillId == billId).Select(item => item.Key).ToArray())
            _prepared.Remove(key);
        await RefreshReleasedCartAsync(cart, billId, released, cancellationToken).ConfigureAwait(false);
        Authorize();
    }

    private async Task<LanReleasePaymentResult> ResolveReleaseAsync(LanReleasePaymentCommand command, bool alreadyPending,
        CancellationToken cancellationToken)
    {
        if (alreadyPending)
        {
            var found = await Try(() => client.FindCommittedReleasePaymentAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
            Authorize();
            if (found is { Outcome: LanReleasePaymentOutcome.Replayed }) return found;
        }
        var posted = await Try(() => client.ReleasePaymentAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
        Authorize();
        if (posted is { Outcome: LanReleasePaymentOutcome.Applied or LanReleasePaymentOutcome.Replayed }) return posted;
        if (posted is { Outcome: LanReleasePaymentOutcome.Conflict or LanReleasePaymentOutcome.ChangedIntent })
        {
            await releaseIntents.ClearPendingReleasePaymentIntentAsync(command.CommandId, cancellationToken).ConfigureAwait(false);
            throw new CheckoutOperationException("Bill hoặc bàn đã thay đổi trên máy chủ. Tải lại bill trước khi tiếp tục.");
        }
        var receipt = await Try(() => client.FindCommittedReleasePaymentAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
        Authorize();
        if (receipt is { Outcome: LanReleasePaymentOutcome.Replayed }) return receipt;
        throw new CheckoutOperationException("Kết quả hủy phiên chưa rõ. Kiểm tra kết quả hủy phiên trước khi sửa đơn hoặc thu tiền; không tạo yêu cầu mới.");
    }

    private async Task RefreshReleasedCartAsync(Cart cart, string billId, LanReleasePaymentResult released, CancellationToken cancellationToken)
    {
        if (cart.OpenBillId != billId) return;
        try
        {
            var snapshot = await client.SalesBillSnapshotAsync(billId, cancellationToken).ConfigureAwait(false);
            if (snapshot is { State: OpenBillState.Open } && snapshot.BillId == billId && cart.OpenBillId == billId)
            {
                cart.TrackBill(snapshot.RestoreBill());
                return;
            }
            if (released.BillRevision is { } revision and > 0 && cart.OpenBillId == billId && !string.IsNullOrWhiteSpace(cart.OrderCode))
                cart.TrackBill(OpenBill.Capture(billId, cart, revision) with { State = OpenBillState.Open });
        }
        catch (Exception error) when (error is InvalidOperationException or HttpRequestException or IOException) { /* release committed; tracking refreshes on reload */ }
    }

    // ---- helpers ------------------------------------------------------------------------------------------------

    /// <summary>Transport-level faults are Unknown (null), exactly like the pinned client; only real cancellation propagates.</summary>
    private static async Task<T?> Try<T>(Func<Task<T?>> action, CancellationToken cancellationToken) where T : class
    {
        try { return await action().ConfigureAwait(false); }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return null; }
    }

    private static async Task TryAsync(Func<Task> action)
    {
        try { await action().ConfigureAwait(false); }
        catch (Exception) { /* A residual intent is resolved by its exact receipt on the next open; never mask a committed outcome. */ }
    }

    /// <summary>Clears the prepare intent (and optionally the settle or deposit intent) after a terminal outcome. Best effort by design.</summary>
    private async Task ClearBestEffortAsync(Guid settleCommandId, string billId, bool clearSettle, Guid depositCommandId = default,
        Guid qrCommandId = default, Guid qrSettlementCommandId = default)
    {
        // The ids captured at open, not whoever is current now: an intent is cleared by the identity that created it.
        if (_actorId is not { } actor || _shiftId is not { } shift) return;
        if (clearSettle && settleCommandId != Guid.Empty)
            await TryAsync(() => settleIntents.ClearPendingPreparedSettlementAsync(settleCommandId, actor, shift)).ConfigureAwait(false);
        if (depositIntents is not null && depositCommandId != Guid.Empty)
            await TryAsync(() => depositIntents.ClearPendingPreparedDepositAsync(depositCommandId, actor, shift)).ConfigureAwait(false);
        if (qrIntents is not null && qrCommandId != Guid.Empty)
            await TryAsync(() => qrIntents.ClearPendingSessionQrAsync(qrCommandId, actor, shift)).ConfigureAwait(false);
        if (qrSettlementIntents is not null && qrSettlementCommandId != Guid.Empty)
            await TryAsync(() => qrSettlementIntents.ClearPendingSessionQrSettlementAsync(qrSettlementCommandId, actor, shift))
                .ConfigureAwait(false);
        await TryAsync(async () =>
        {
            var loaded = await prepareIntents.LoadPendingCheckoutPreparationAsync(actor, shift).ConfigureAwait(false);
            if (loaded.Command is { } stored && stored.BillId == billId)
                await prepareIntents.ClearPendingCheckoutPreparationAsync(stored.CommandId, actor, shift).ConfigureAwait(false);
        }).ConfigureAwait(false);
    }
}
