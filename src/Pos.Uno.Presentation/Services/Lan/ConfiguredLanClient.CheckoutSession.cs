using System.Text;
using System.Text.Json;
using Pos.Core;

namespace Pos.Uno.Services;

/// <summary>
/// Durable intents for the two-step shared checkout (prepare, then settle). Same discipline as the other intent files:
/// the immutable command is persisted BEFORE the POST, bound to endpoint + certificate pin AND actor + shift, and any
/// unreadable / foreign / invalid payload is support-blocked instead of overwritten. The payload never holds a bearer,
/// session, total or success state.
/// </summary>
internal sealed partial class ConfiguredLanClient : ILanCheckoutPreparationIntentStore, ILanPreparedSettlementIntentStore,
    ILanPreparedDepositIntentStore, ILanSessionQrIntentStore, ILanSessionQrSettlementIntentStore
{
    internal const string CheckoutPrepareIntentKey = "pos.lan.client.checkout-prepare-intent.v1";
    internal const string CheckoutSettleIntentKey = "pos.lan.client.checkout-settle-intent.v1";
    internal const string CheckoutDepositIntentKey = "pos.lan.client.checkout-deposit-intent.v1";
    internal const string CheckoutSessionQrIntentKey = "pos.lan.client.checkout-session-qr-intent.v1";
    internal const string CheckoutSessionQrSettlementIntentKey = "pos.lan.client.checkout-session-qr-settlement-intent.v1";
    private const int CheckoutSessionIntentPayloadVersion = 1;
    private const int MaxCheckoutPrepareIntentBytes = 4096;
    private const int MaxCheckoutDepositIntentBytes = 8192;
    private const int MaxCheckoutSessionQrIntentBytes = 8192;
    private const int MaxCheckoutSessionQrSettlementIntentBytes = 8192;
    // Bill id + session id + tender + EDC reference + customer + note, all JSON-escaped, stay well below this.
    private const int MaxCheckoutSettleIntentBytes = 16384;
    private static readonly JsonSerializerOptions CheckoutSessionIntentJson = new(JsonSerializerDefaults.Web);
    // Process-wide per key: several wrappers can address the same device storage key.
    private static readonly SemaphoreSlim CheckoutPrepareIntentGate = new(1, 1);
    private static readonly SemaphoreSlim CheckoutSettleIntentGate = new(1, 1);
    private static readonly SemaphoreSlim CheckoutDepositIntentGate = new(1, 1);
    private static readonly SemaphoreSlim CheckoutSessionQrIntentGate = new(1, 1);
    private static readonly SemaphoreSlim CheckoutSessionQrSettlementIntentGate = new(1, 1);

    private sealed record StoredCheckoutSessionIntent<TCommand>(int Version, string Endpoint, string CertificateSha256,
        string ActorId, string ShiftId, TCommand Command, DateTimeOffset SavedAt);

    // ---- transport wrappers -------------------------------------------------------------------------------------

    public async Task<LanCheckoutPreparationResult?> PrepareCheckoutAsync(LanPrepareCheckoutCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanCheckoutPreparationResult?>(null, x => x.PrepareCheckoutAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanCheckoutPreparationResult?> FindCheckoutPreparationReceiptAsync(LanPrepareCheckoutCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanCheckoutPreparationResult?>(null, x => x.FindCheckoutPreparationReceiptAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanSessionQrResult?> CreateSessionQrAsync(LanCreateSessionQrCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanSessionQrResult?>(null, x => x.CreateSessionQrAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanSessionQrResult?> FindSessionQrAsync(LanCreateSessionQrCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanSessionQrResult?>(null, x => x.FindSessionQrAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    // Without these two delegations the LAN Client silently fell through to the ILanBusinessClient DEFAULT methods,
    // which answer null without sending anything. The shared checkout then reported a payment outcome "unknown" for a
    // request that was never made, and the order was never committed. Every sibling above/below is delegated; these
    // two were missed. Keep them here, next to the QR create/receipt pair they belong to.
    public async Task<LanSessionQrResult?> SettleSessionQrAsync(LanSettleSessionQrCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanSessionQrResult?>(null, x => x.SettleSessionQrAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanSessionQrResult?> FindSessionQrSettlementAsync(LanSettleSessionQrCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanSessionQrResult?>(null, x => x.FindSessionQrSettlementAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanApplyDepositResult?> ApplyPreparedDepositAsync(LanApplyDepositCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanApplyDepositResult?>(null, x => x.ApplyPreparedDepositAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanApplyDepositResult?> FindPreparedDepositAsync(LanApplyDepositCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanApplyDepositResult?>(null, x => x.FindPreparedDepositAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanCashPaymentResult?> SettlePreparedCheckoutAsync(LanSettlePreparedCheckoutCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanCashPaymentResult?>(null, x => x.SettlePreparedCheckoutAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanCashPaymentResult?> FindPreparedCheckoutSettlementAsync(LanSettlePreparedCheckoutCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanCashPaymentResult?>(null, x => x.FindPreparedCheckoutSettlementAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    // ---- preparation intent -------------------------------------------------------------------------------------

    private static bool IsValidPrepareIntent(LanPrepareCheckoutCommand? command) =>
        LanCheckoutPreparationValidation.IsValid(command);

    private static bool SamePrepareIntent(LanPrepareCheckoutCommand left, LanPrepareCheckoutCommand right) =>
        left == right;

    public Task SavePendingCheckoutPreparationAsync(LanPrepareCheckoutCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        SaveCheckoutSessionIntentAsync(CheckoutPrepareIntentKey, CheckoutPrepareIntentGate, MaxCheckoutPrepareIntentBytes,
            command, actorId, shiftId, IsValidPrepareIntent, SamePrepareIntent, "preparation", cancellationToken);

    public Task<LanCheckoutSessionIntentLoadResult<LanPrepareCheckoutCommand>> LoadPendingCheckoutPreparationAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default) =>
        LoadCheckoutSessionIntentLockedAsync<LanPrepareCheckoutCommand>(CheckoutPrepareIntentKey, CheckoutPrepareIntentGate, MaxCheckoutPrepareIntentBytes,
            actorId, shiftId, IsValidPrepareIntent, "chuẩn bị thanh toán", cancellationToken);

    public Task ClearPendingCheckoutPreparationAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        ClearCheckoutSessionIntentAsync<LanPrepareCheckoutCommand>(CheckoutPrepareIntentKey, CheckoutPrepareIntentGate,
            MaxCheckoutPrepareIntentBytes, commandId, actorId, shiftId, IsValidPrepareIntent, x => x.CommandId,
            "chuẩn bị thanh toán", cancellationToken);

    // ---- settlement intent --------------------------------------------------------------------------------------

    // Persist only the canonical command, so an exact repeat compares equal and nothing is silently normalized later.
    private static bool IsValidSettleIntent(LanSettlePreparedCheckoutCommand? command) =>
        command is not null && LanPreparedSettlementValidation.Normalize(command) == command;

    private static bool SameSettleIntent(LanSettlePreparedCheckoutCommand left, LanSettlePreparedCheckoutCommand right) =>
        left == right;

    public Task SavePendingPreparedSettlementAsync(LanSettlePreparedCheckoutCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        SaveCheckoutSessionIntentAsync(CheckoutSettleIntentKey, CheckoutSettleIntentGate, MaxCheckoutSettleIntentBytes,
            command, actorId, shiftId, IsValidSettleIntent, SameSettleIntent, "settlement", cancellationToken);

    public Task<LanCheckoutSessionIntentLoadResult<LanSettlePreparedCheckoutCommand>> LoadPendingPreparedSettlementAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default) =>
        LoadCheckoutSessionIntentLockedAsync<LanSettlePreparedCheckoutCommand>(CheckoutSettleIntentKey, CheckoutSettleIntentGate, MaxCheckoutSettleIntentBytes,
            actorId, shiftId, IsValidSettleIntent, "thanh toán", cancellationToken);

    public Task ClearPendingPreparedSettlementAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        ClearCheckoutSessionIntentAsync<LanSettlePreparedCheckoutCommand>(CheckoutSettleIntentKey, CheckoutSettleIntentGate,
            MaxCheckoutSettleIntentBytes, commandId, actorId, shiftId, IsValidSettleIntent, x => x.CommandId,
            "thanh toán", cancellationToken);
    public Task SavePendingPreparedDepositAsync(LanApplyDepositCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        SaveCheckoutSessionIntentAsync(CheckoutDepositIntentKey, CheckoutDepositIntentGate, MaxCheckoutDepositIntentBytes,
            command, actorId, shiftId, IsValidDepositIntent, SameDepositIntent, "tiền cọc", cancellationToken);

    public Task<LanCheckoutSessionIntentLoadResult<LanApplyDepositCommand>> LoadPendingPreparedDepositAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default) =>
        LoadCheckoutSessionIntentLockedAsync<LanApplyDepositCommand>(CheckoutDepositIntentKey, CheckoutDepositIntentGate,
            MaxCheckoutDepositIntentBytes, actorId, shiftId, IsValidDepositIntent, "tiền cọc", cancellationToken);

    public Task ClearPendingPreparedDepositAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        ClearCheckoutSessionIntentAsync<LanApplyDepositCommand>(CheckoutDepositIntentKey, CheckoutDepositIntentGate,
            MaxCheckoutDepositIntentBytes, commandId, actorId, shiftId, IsValidDepositIntent, x => x.CommandId,
            "tiền cọc", cancellationToken);

    public Task SavePendingSessionQrSettlementAsync(LanSettleSessionQrCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        SaveCheckoutSessionIntentAsync(CheckoutSessionQrSettlementIntentKey, CheckoutSessionQrSettlementIntentGate,
            MaxCheckoutSessionQrSettlementIntentBytes, command, actorId, shiftId, IsValidSessionQrSettlementIntent,
            SameSessionQrSettlementIntent, "quyết toán QR", cancellationToken);

    public Task<LanCheckoutSessionIntentLoadResult<LanSettleSessionQrCommand>> LoadPendingSessionQrSettlementAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default) =>
        LoadCheckoutSessionIntentLockedAsync<LanSettleSessionQrCommand>(CheckoutSessionQrSettlementIntentKey,
            CheckoutSessionQrSettlementIntentGate, MaxCheckoutSessionQrSettlementIntentBytes, actorId, shiftId,
            IsValidSessionQrSettlementIntent, "quyết toán QR", cancellationToken);

    public Task ClearPendingSessionQrSettlementAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        ClearCheckoutSessionIntentAsync<LanSettleSessionQrCommand>(CheckoutSessionQrSettlementIntentKey,
            CheckoutSessionQrSettlementIntentGate, MaxCheckoutSessionQrSettlementIntentBytes, commandId, actorId, shiftId,
            IsValidSessionQrSettlementIntent, x => x.CommandId, "quyết toán QR", cancellationToken);

    private static bool IsValidSessionQrSettlementIntent(LanSettleSessionQrCommand command) =>
        LanCreateSessionQrValidation.Normalize(command) is not null;

    private static bool SameSessionQrSettlementIntent(LanSettleSessionQrCommand left, LanSettleSessionQrCommand right) =>
        left == right;
    public Task SavePendingSessionQrAsync(LanCreateSessionQrCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        SaveCheckoutSessionIntentAsync(CheckoutSessionQrIntentKey, CheckoutSessionQrIntentGate, MaxCheckoutSessionQrIntentBytes,
            command, actorId, shiftId, IsValidSessionQrIntent, SameSessionQrIntent, "QR", cancellationToken);

    public Task<LanCheckoutSessionIntentLoadResult<LanCreateSessionQrCommand>> LoadPendingSessionQrAsync(
        string actorId, string shiftId, CancellationToken cancellationToken = default) =>
        LoadCheckoutSessionIntentLockedAsync<LanCreateSessionQrCommand>(CheckoutSessionQrIntentKey, CheckoutSessionQrIntentGate,
            MaxCheckoutSessionQrIntentBytes, actorId, shiftId, IsValidSessionQrIntent, "QR", cancellationToken);

    public Task ClearPendingSessionQrAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default) =>
        ClearCheckoutSessionIntentAsync<LanCreateSessionQrCommand>(CheckoutSessionQrIntentKey, CheckoutSessionQrIntentGate,
            MaxCheckoutSessionQrIntentBytes, commandId, actorId, shiftId, IsValidSessionQrIntent, x => x.CommandId,
            "QR", cancellationToken);

    private static bool IsValidSessionQrIntent(LanCreateSessionQrCommand command) =>
        LanCreateSessionQrValidation.Normalize(command) is not null;

    private static bool SameSessionQrIntent(LanCreateSessionQrCommand left, LanCreateSessionQrCommand right) =>
        left == right;
    private static bool IsValidDepositIntent(LanApplyDepositCommand command) =>
        LanPreparedDepositValidation.Normalize(command) is not null;

    private static bool SameDepositIntent(LanApplyDepositCommand left, LanApplyDepositCommand right) => left == right;

    // ---- shared implementation ----------------------------------------------------------------------------------

    private static bool ValidSessionIntentIdentity(string? value) => value is { Length: > 0 and <= 128 } &&
        !string.IsNullOrWhiteSpace(value) && value == value.Trim() && !value.Any(char.IsControl);

    private async Task SaveCheckoutSessionIntentAsync<TCommand>(string key, SemaphoreSlim gate, int maxBytes,
        TCommand command, string actorId, string shiftId, Func<TCommand?, bool> isValid,
        Func<TCommand, TCommand, bool> same, string label, CancellationToken cancellationToken) where TCommand : class
    {
        // Validate and freeze before the first await.
        if (!isValid(command) || !ValidSessionIntentIdentity(actorId) || !ValidSessionIntentIdentity(shiftId))
            throw new InvalidOperationException($"Invalid LAN checkout {label} intent or actor/shift binding.");
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var existing = await LoadCheckoutSessionIntentCoreAsync(key, maxBytes, actorId, shiftId, isValid, label, cancellationToken).ConfigureAwait(false);
            if (existing.IsSupportBlocked)
                throw new InvalidOperationException($"LAN checkout {label} recovery is support-blocked; existing secure storage must not be overwritten.");
            if (existing.Command is { } pending)
            {
                if (!same(pending, command))
                    throw new InvalidOperationException($"A different LAN checkout {label} intent is already pending; reconcile it before saving a new intent.");
                return; // Exact repeat neither rewrites storage nor replaces the original binding.
            }
            var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false) ??
                throw new InvalidOperationException("LAN client is not configured.");
            var json = JsonSerializer.Serialize(new StoredCheckoutSessionIntent<TCommand>(CheckoutSessionIntentPayloadVersion,
                binding.Endpoint, binding.Pin, actorId, shiftId, command, DateTimeOffset.UtcNow), CheckoutSessionIntentJson);
            if (Encoding.UTF8.GetByteCount(json) > maxBytes)
                throw new InvalidOperationException($"LAN checkout {label} intent payload is too large.");
            cancellationToken.ThrowIfCancellationRequested();
            // Awaited before the caller sends the POST. Immutable command + binding only; no bearer/session/total.
            await BillEditStorage.SetAsync(key, json).ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }

    private async Task<LanCheckoutSessionIntentLoadResult<TCommand>> LoadCheckoutSessionIntentLockedAsync<TCommand>(
        string key, SemaphoreSlim gate, int maxBytes, string actorId, string shiftId, Func<TCommand?, bool> isValid,
        string label, CancellationToken cancellationToken) where TCommand : class
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await LoadCheckoutSessionIntentCoreAsync(key, maxBytes, actorId, shiftId, isValid, label, cancellationToken).ConfigureAwait(false); }
        finally { gate.Release(); }
    }

    private async Task<LanCheckoutSessionIntentLoadResult<TCommand>> LoadCheckoutSessionIntentCoreAsync<TCommand>(
        string key, int maxBytes, string? actorId, string? shiftId, Func<TCommand?, bool> isValid, string label,
        CancellationToken cancellationToken) where TCommand : class
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!ValidSessionIntentIdentity(actorId) || !ValidSessionIntentIdentity(shiftId))
            return LanCheckoutSessionIntentLoadResult<TCommand>.ActorMismatch(
                $"Thiếu tài khoản/ca hợp lệ để đối soát yêu cầu {label} đã lưu. Giữ nguyên yêu cầu và đăng nhập lại đúng ca.");
        string? json;
        try { json = await BillEditStorage.GetAsync(key).ConfigureAwait(false); }
        catch (Exception) { return LanCheckoutSessionIntentLoadResult<TCommand>.Invalid($"Không đọc được yêu cầu {label} đã lưu. Dừng thao tác và liên hệ hỗ trợ."); }
        cancellationToken.ThrowIfCancellationRequested();
        if (json is null) return LanCheckoutSessionIntentLoadResult<TCommand>.None();
        if (string.IsNullOrWhiteSpace(json) || Encoding.UTF8.GetByteCount(json) > maxBytes)
            return LanCheckoutSessionIntentLoadResult<TCommand>.Invalid($"Yêu cầu {label} đã lưu quá lớn hoặc hỏng. Dừng thao tác và liên hệ hỗ trợ để đối soát; không xóa tự động.");
        StoredCheckoutSessionIntent<TCommand>? payload;
        try { payload = JsonSerializer.Deserialize<StoredCheckoutSessionIntent<TCommand>>(json, CheckoutSessionIntentJson); }
        catch (JsonException) { return LanCheckoutSessionIntentLoadResult<TCommand>.Invalid($"Yêu cầu {label} đã lưu không hợp lệ. Dừng thao tác và liên hệ hỗ trợ để đối soát."); }
        if (payload is null || payload.Version != CheckoutSessionIntentPayloadVersion || !isValid(payload.Command) ||
            !ValidSessionIntentIdentity(payload.ActorId) || !ValidSessionIntentIdentity(payload.ShiftId) ||
            string.IsNullOrWhiteSpace(payload.Endpoint) || payload.CertificateSha256 is not { Length: 64 } ||
            payload.CertificateSha256.Any(character => !Uri.IsHexDigit(character)))
            return LanCheckoutSessionIntentLoadResult<TCommand>.Invalid($"Phiên bản/nội dung yêu cầu {label} đã lưu không hợp lệ. Giữ nguyên để đối soát.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false);
        if (binding is null || !string.Equals(binding.Value.Endpoint, payload.Endpoint, StringComparison.Ordinal) ||
            !string.Equals(binding.Value.Pin, payload.CertificateSha256, StringComparison.OrdinalIgnoreCase))
            return LanCheckoutSessionIntentLoadResult<TCommand>.ServerMismatch($"Yêu cầu {label} đã lưu thuộc máy chủ/ghim chứng chỉ khác. Kết nối lại đúng máy chủ hoặc nhờ hỗ trợ đối soát trước khi xóa.");
        if (!string.Equals(actorId, payload.ActorId, StringComparison.Ordinal) ||
            !string.Equals(shiftId, payload.ShiftId, StringComparison.Ordinal))
            return LanCheckoutSessionIntentLoadResult<TCommand>.ActorMismatch($"Yêu cầu {label} đã lưu thuộc tài khoản/ca khác. Không tạo lại hoặc xóa; đăng nhập lại đúng tài khoản/ca.");
        return LanCheckoutSessionIntentLoadResult<TCommand>.Restored(payload.Command);
    }

    private async Task ClearCheckoutSessionIntentAsync<TCommand>(string key, SemaphoreSlim gate, int maxBytes, Guid commandId,
        string actorId, string shiftId, Func<TCommand?, bool> isValid, Func<TCommand, Guid> idOf, string label,
        CancellationToken cancellationToken) where TCommand : class
    {
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadCheckoutSessionIntentCoreAsync(key, maxBytes, actorId, shiftId, isValid, label, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            // Only the exact, readable, same-server, same-actor/shift intent may be removed.
            if (commandId != Guid.Empty && loaded.Status == LanCheckoutSessionIntentLoadStatus.Restored &&
                loaded.Command is { } command && idOf(command) == commandId)
                BillEditStorage.Remove(key);
        }
        finally { gate.Release(); }
    }
}
