using System.Text;
using System.Text.Json;
using Pos.Core;

namespace Pos.Uno.Services;

internal sealed partial class ConfiguredLanClient
{
    // Process-wide because multiple configured wrappers can address the same device storage key.
    private static readonly SemaphoreSlim DraftIntentGate = new(1, 1);
    // Internal so the DEBUG-only test seam in MauiProgram can clear it; a leaked intent for another server is
    // correct fail-closed product behaviour and must NOT be cleared by product code.
    internal const string DraftIntentKey = "pos.lan.client.draft-intent.v1";
    private const int MaxDraftIntentBytes = 65536;
    private static readonly JsonSerializerOptions DraftIntentJson = new(JsonSerializerDefaults.Web);
    private sealed record StoredDraftIntent(int Version, string Endpoint, string CertificateSha256,
        string ActorId, string ShiftId, LanSaveDraftBillCommand Command);

    private static bool ValidDraftIdentity(string? value) => value is { Length: > 0 and <= 128 }
        && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
    private static string DraftCommandJson(LanSaveDraftBillCommand command) => JsonSerializer.Serialize(command, DraftIntentJson);

    public async Task SavePendingDraftBillAsync(LanSaveDraftBillCommand command, string actorId, string shiftId,
        CancellationToken cancellationToken = default)
    {
        // Freeze before the first await: records containing lists do not have structural equality.
        if (!LanDraftBillValidation.IsValid(command) || !ValidDraftIdentity(actorId) || !ValidDraftIdentity(shiftId))
            throw new InvalidOperationException("Invalid LAN draft intent or actor/shift binding.");
        var commandJson = DraftCommandJson(command);
        if (Encoding.UTF8.GetByteCount(commandJson) > MaxDraftIntentBytes)
            throw new InvalidOperationException("LAN draft intent exceeds the request size limit.");
        var frozen = JsonSerializer.Deserialize<LanSaveDraftBillCommand>(commandJson, DraftIntentJson)!;
        if (!LanDraftBillValidation.IsValid(frozen)) throw new InvalidOperationException("Invalid LAN draft intent.");
        await DraftIntentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadDraftIntentCoreAsync(actorId, shiftId, cancellationToken).ConfigureAwait(false);
            if (loaded.Status is not LanDraftBillIntentLoadStatus.None and not LanDraftBillIntentLoadStatus.Restored)
                throw new InvalidOperationException("LAN draft recovery is blocked; do not overwrite the existing intent.");
            if (loaded.Command is { } existing)
            {
                if (!string.Equals(DraftCommandJson(existing), commandJson, StringComparison.Ordinal))
                    throw new InvalidOperationException("Another exact draft intent is pending; reconcile it first.");
                return; // Exact repeat does not rewrite storage or replace its binding.
            }
            var (Endpoint, Pin) = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("LAN client is not configured.");
            var payload = JsonSerializer.Serialize(new StoredDraftIntent(1, Endpoint, Pin, actorId, shiftId, frozen), DraftIntentJson);
            if (Encoding.UTF8.GetByteCount(payload) > MaxDraftIntentBytes)
                throw new InvalidOperationException("LAN draft recovery payload exceeds its size limit.");
            cancellationToken.ThrowIfCancellationRequested();
            await BillEditStorage.SetAsync(DraftIntentKey, payload).ConfigureAwait(false);
        }
        finally { DraftIntentGate.Release(); }
    }

    public async Task<LanDraftBillIntentLoadResult> LoadPendingDraftBillAsync(string actorId, string shiftId,
        CancellationToken cancellationToken = default)
    {
        await DraftIntentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try { return await LoadDraftIntentCoreAsync(actorId, shiftId, cancellationToken).ConfigureAwait(false); }
        finally { DraftIntentGate.Release(); }
    }

    private async Task<LanDraftBillIntentLoadResult> LoadDraftIntentCoreAsync(string actorId, string shiftId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!ValidDraftIdentity(actorId) || !ValidDraftIdentity(shiftId))
            return LanDraftBillIntentLoadResult.ActorMismatch("Thiếu tài khoản/ca hợp lệ. Giữ nguyên yêu cầu và đăng nhập lại đúng ca.");
        string? json;
        try { json = await BillEditStorage.GetAsync(DraftIntentKey).ConfigureAwait(false); }
        catch (Exception) { return LanDraftBillIntentLoadResult.Invalid("Không đọc được yêu cầu lưu đơn. Dừng tạo đơn mới và liên hệ hỗ trợ."); }
        cancellationToken.ThrowIfCancellationRequested();
        if (json is null) return LanDraftBillIntentLoadResult.None();
        if (string.IsNullOrWhiteSpace(json) || Encoding.UTF8.GetByteCount(json) > MaxDraftIntentBytes)
            return LanDraftBillIntentLoadResult.Invalid("Yêu cầu lưu đơn quá lớn hoặc hỏng. Không xóa/tạo lại tự động.");
        StoredDraftIntent? payload;
        try { payload = JsonSerializer.Deserialize<StoredDraftIntent>(json, DraftIntentJson); }
        catch (JsonException) { return LanDraftBillIntentLoadResult.Invalid("Yêu cầu lưu đơn không hợp lệ. Liên hệ hỗ trợ đối soát."); }
        if (payload is null || payload.Version != 1 || !LanDraftBillValidation.IsValid(payload.Command)
            || !ValidDraftIdentity(payload.ActorId) || !ValidDraftIdentity(payload.ShiftId)
            || string.IsNullOrWhiteSpace(payload.Endpoint) || payload.CertificateSha256 is not { Length: 64 }
            || payload.CertificateSha256.Any(character => !Uri.IsHexDigit(character)))
            return LanDraftBillIntentLoadResult.Invalid("Phiên bản/nội dung yêu cầu lưu đơn không hợp lệ. Giữ nguyên để đối soát.");
        var binding = await CurrentBindingAsync(cancellationToken).ConfigureAwait(false);
        if (binding is null || !string.Equals(binding.Value.Endpoint, payload.Endpoint, StringComparison.Ordinal)
            || !string.Equals(binding.Value.Pin, payload.CertificateSha256, StringComparison.OrdinalIgnoreCase))
            return LanDraftBillIntentLoadResult.ServerMismatch("Yêu cầu thuộc máy chủ/chứng chỉ khác. Kết nối lại đúng máy chủ trước khi đối soát.");
        if (!string.Equals(actorId, payload.ActorId, StringComparison.Ordinal) || !string.Equals(shiftId, payload.ShiftId, StringComparison.Ordinal))
            return LanDraftBillIntentLoadResult.ActorMismatch("Yêu cầu thuộc tài khoản/ca khác. Không tạo lại hoặc xóa; đăng nhập lại đúng tài khoản/ca.");
        return LanDraftBillIntentLoadResult.Restored(payload.Command);
    }

    public async Task ClearPendingDraftBillAsync(Guid commandId, string actorId, string shiftId,
        CancellationToken cancellationToken = default)
    {
        await DraftIntentGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadDraftIntentCoreAsync(actorId, shiftId, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (commandId != Guid.Empty && loaded.Status == LanDraftBillIntentLoadStatus.Restored
                && loaded.Command?.CommandId == commandId)
                BillEditStorage.Remove(DraftIntentKey);
        }
        finally { DraftIntentGate.Release(); }
    }
}
