using Pos.Core;

namespace Pos.Uno.Services;

// Not registered as a capability until UI/API and competing-intent recovery are verified.
internal sealed partial class ConfiguredLanClient : ILanQrPaymentIntentStore
{
    public async Task<LanQrRecoveryResponse?> RecoverQrPaymentAsync(LanCreateQrPaymentCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanQrRecoveryResponse?>(null, x => x.RecoverQrPaymentAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanQrSettlementResponse?> SettleQrPaymentAsync(LanCreateQrPaymentCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanQrSettlementResponse?>(null, x => x.SettleQrPaymentAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    public async Task<LanQrSettlementResponse?> FindCommittedQrSettlementAsync(LanCreateQrPaymentCommand command,
        CancellationToken cancellationToken = default) =>
        await Delegate<LanQrSettlementResponse?>(null, x => x.FindCommittedQrSettlementAsync(command, cancellationToken), cancellationToken).ConfigureAwait(false);

    // Internal so the DEBUG-only test seam in MauiProgram can clear it; product code must not discard an intent
    // that belongs to another server (fail-closed recovery).
    internal const string QrIntentKey = "pos.lan.client.qr-intent.v1";
    private readonly SemaphoreSlim _qrIntentGate = new(1, 1);

    public async Task SavePendingQrIntentAsync(LanCreateQrPaymentCommand command, CancellationToken cancellationToken = default)
    {
        await _qrIntentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var existing = await LoadPendingQrIntentAsync(cancellationToken).ConfigureAwait(false);
            if (existing.Status is LanQrPaymentIntentLoadStatus.Invalid or LanQrPaymentIntentLoadStatus.ServerMismatch)
                throw new InvalidOperationException("LAN QR recovery is support-blocked; existing storage must not be overwritten.");
            if (existing.Command is { } pending && pending != command)
                throw new InvalidOperationException("Reconcile pending LAN QR intent before replacing it.");
            var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("LAN client is not configured.");
            await BillEditStorage.SetAsync(QrIntentKey,
                LanQrPaymentIntentCodec.Encode(command, binding.Endpoint, binding.Pin)).ConfigureAwait(false);
        }
        finally { _qrIntentGate.Release(); }
    }

    public async Task<LanQrPaymentIntentLoadResult> LoadPendingQrIntentAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string? json;
        try { json = await BillEditStorage.GetAsync(QrIntentKey).ConfigureAwait(false); }
        catch (Exception) { return new(LanQrPaymentIntentLoadStatus.Invalid); }
        if (json is null) return new(LanQrPaymentIntentLoadStatus.None);
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false);
        return LanQrPaymentIntentCodec.Decode(json, binding?.Endpoint ?? "", binding?.Pin ?? "");
    }

    public async Task ClearPendingQrIntentAsync(Guid commandId, CancellationToken cancellationToken = default)
    {
        await _qrIntentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadPendingQrIntentAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.Status == LanQrPaymentIntentLoadStatus.Restored && loaded.Command?.CommandId == commandId)
                BillEditStorage.Remove(QrIntentKey);
        }
        finally { _qrIntentGate.Release(); }
    }
}
