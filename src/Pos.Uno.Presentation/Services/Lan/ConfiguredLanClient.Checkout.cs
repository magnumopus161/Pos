using System.Text.Json;
using Pos.Core;

namespace Pos.Uno.Services;

internal sealed partial class ConfiguredLanClient
{
    private readonly SemaphoreSlim _checkoutIntentGate = new(1, 1);
    private const string CheckoutIntentKey = "pos.lan.client.checkout-intent.v1";
    private const int CheckoutIntentPayloadVersion = 1;
    private const int MaxCheckoutIntentPayloadLength = 4096;
    private static readonly JsonSerializerOptions CheckoutIntentJson = new(JsonSerializerDefaults.Web);
    private sealed record StoredCheckoutIntent(int Version, string Endpoint, string CertificateSha256,
        LanCheckoutPaymentCommand Command, DateTimeOffset SavedAt);

    private static bool IsValidCheckoutCommand(LanCheckoutPaymentCommand? command) =>
        command is { CommandId: var id, ExpectedBillRevision: > 0, ConfirmedIndependentEdc: true, Tender: { } tender }
        && id != Guid.Empty && !string.IsNullOrWhiteSpace(command.BillId) && command.BillId.Length <= 128
        && (command.CustomerName?.Length ?? 0) <= 128 && (command.Note?.Length ?? 0) <= 500
        && tender.CashAmount >= 0 && tender.CashTendered >= tender.CashAmount && tender.CardAmount > 0
        && (tender.CashAmount != 0 || tender.CashTendered == 0)
        && decimal.Truncate(tender.CashAmount) == tender.CashAmount
        && decimal.Truncate(tender.CashTendered) == tender.CashTendered
        && decimal.Truncate(tender.CardAmount) == tender.CardAmount
        && tender.CashAmount <= 1_000_000_000m && tender.CashTendered <= 1_000_000_000m && tender.CardAmount <= 1_000_000_000m
        && !string.IsNullOrWhiteSpace(tender.CardReference) && tender.CardReference.Length <= 128
        && !tender.CardReference.Any(char.IsControl);

    public async Task<LanCashPaymentResult?> PayCheckoutAsync(LanCheckoutPaymentCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanCashPaymentResult?>(null, x => x.PayCheckoutAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);
    public async Task<LanCashPaymentResult?> FindCommittedCheckoutPaymentAsync(LanCheckoutPaymentCommand command, CancellationToken cancellationToken = default) =>
        await Delegate<LanCashPaymentResult?>(null, x => x.FindCommittedCheckoutPaymentAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task SavePendingCheckoutIntentAsync(LanCheckoutPaymentCommand command, CancellationToken cancellationToken = default)
    {
        await _checkoutIntentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { await SavePendingCheckoutIntentAsyncCore(command, cancellationToken).ConfigureAwait(false); }
        finally { _checkoutIntentGate.Release(); }
    }

    private async Task SavePendingCheckoutIntentAsyncCore(LanCheckoutPaymentCommand command, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsValidCheckoutCommand(command))
            throw new InvalidOperationException("Invalid LAN checkout intent.");
        var existing = await LoadPendingCheckoutIntentAsync(cancellationToken).ConfigureAwait(false);
        if (existing.Status is LanCheckoutPaymentIntentLoadStatus.Invalid or LanCheckoutPaymentIntentLoadStatus.ServerMismatch)
            throw new InvalidOperationException("LAN checkout recovery is support-blocked; existing secure storage must not be overwritten.");
        if (existing.Command is { } pending && pending != command)
            throw new InvalidOperationException("A different LAN checkout intent is already pending; reconcile it before saving a new intent.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false) ??
            throw new InvalidOperationException("LAN client is not configured.");
        var payload = new StoredCheckoutIntent(CheckoutIntentPayloadVersion, binding.Endpoint, binding.Pin, command,
            DateTimeOffset.UtcNow);
        var json = JsonSerializer.Serialize(payload, CheckoutIntentJson);
        if (json.Length > MaxCheckoutIntentPayloadLength)
            throw new InvalidOperationException("LAN checkout intent payload is too large.");
        // SecureStorage SetAsync is awaited before the POST caller sends the command. The payload
        // contains only the immutable command and server binding, never bearer/session state.
        await BillEditStorage.SetAsync(CheckoutIntentKey, json).ConfigureAwait(false);
    }

    public async Task<LanCheckoutPaymentIntentLoadResult> LoadPendingCheckoutIntentAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? json;
        try { json = await BillEditStorage.GetAsync(CheckoutIntentKey).ConfigureAwait(false); }
        catch (Exception) { return LanCheckoutPaymentIntentLoadResult.Invalid("Không đọc được trạng thái thanh toán LAN đã lưu. Dừng thu tiền và liên hệ hỗ trợ."); }
        if (string.IsNullOrWhiteSpace(json)) return LanCheckoutPaymentIntentLoadResult.None();
        if (json.Length > MaxCheckoutIntentPayloadLength)
            return LanCheckoutPaymentIntentLoadResult.Invalid("Trạng thái thanh toán LAN đã lưu quá lớn hoặc hỏng. Dừng thu tiền và liên hệ hỗ trợ để xóa an toàn.");
        StoredCheckoutIntent? payload;
        try { payload = JsonSerializer.Deserialize<StoredCheckoutIntent>(json, CheckoutIntentJson); }
        catch (JsonException) { return LanCheckoutPaymentIntentLoadResult.Invalid("Trạng thái thanh toán LAN đã lưu không hợp lệ. Dừng thu tiền và liên hệ hỗ trợ để xóa an toàn."); }
        if (payload?.Version != CheckoutIntentPayloadVersion || !IsValidCheckoutCommand(payload.Command) ||
            string.IsNullOrWhiteSpace(payload.Endpoint) || string.IsNullOrWhiteSpace(payload.CertificateSha256))
            return LanCheckoutPaymentIntentLoadResult.Invalid("Phiên bản/trạng thái thanh toán LAN đã lưu không hợp lệ. Dừng thu tiền và liên hệ hỗ trợ để xóa an toàn.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false);
        if (binding is null || !string.Equals(payload.Endpoint, binding.Value.Endpoint, StringComparison.Ordinal) ||
            !string.Equals(payload.CertificateSha256, binding.Value.Pin, StringComparison.OrdinalIgnoreCase))
            return LanCheckoutPaymentIntentLoadResult.ServerMismatch("Yêu cầu thanh toán LAN đã lưu thuộc máy chủ/ghim chứng chỉ khác. Kết nối lại đúng máy chủ hoặc nhờ hỗ trợ đối soát trước khi xóa.");
        return LanCheckoutPaymentIntentLoadResult.Restored(payload.Command);
    }

    public async Task ClearPendingCheckoutIntentAsync(Guid commandId, CancellationToken cancellationToken = default)
    {
        await _checkoutIntentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { await ClearPendingCheckoutIntentAsyncCore(commandId, cancellationToken).ConfigureAwait(false); }
        finally { _checkoutIntentGate.Release(); }
    }

    private async Task ClearPendingCheckoutIntentAsyncCore(Guid commandId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var loaded = await LoadPendingCheckoutIntentAsync(cancellationToken).ConfigureAwait(false);
        if (loaded.Status == LanCheckoutPaymentIntentLoadStatus.None ||
            (loaded.Command is not null && loaded.Command.CommandId == commandId))
            BillEditStorage.Remove(CheckoutIntentKey);
    }

}
