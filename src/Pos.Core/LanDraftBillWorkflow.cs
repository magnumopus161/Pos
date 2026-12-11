using System.Text.Json;

namespace Pos.Core;

public enum LanDraftBillWorkflowState { Committed, Unknown, Rejected, Blocked, PolicyChanged }
public sealed record LanDraftBillWorkflowResult(LanDraftBillWorkflowState State,
    LanDraftBillResult? Receipt = null, string? Message = null);

/// <summary>
/// Bounded draft foundation, not shared-page parity. Persist before POST, recover without POST,
/// and retain the exact intent until the consumer has hydrated the committed bill and acknowledges it.
/// Server authorization and pricing remain authoritative; this coordinator owns no business database.
/// </summary>
public sealed class LanDraftBillWorkflow(ILanBusinessClient client, ILanDraftBillIntentStore intents,
    IPosSession session) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private long _generation;
    private Proof? _proof;
    private bool _subscribed;
    private sealed record Identity(string Actor, string Shift, long Generation);
    private sealed record Proof(Identity Identity, string IntentJson, Guid Id, LanDraftBillResult Receipt);
    private void Changed() => Interlocked.Increment(ref _generation);
    private void Subscribe()
    {
        if (_subscribed) return;
        session.Changed += Changed;
        _subscribed = true;
    }
    private static string Json(LanSaveDraftBillCommand command) => JsonSerializer.Serialize(command);
    private static LanDraftBillWorkflowResult Blocked(string message) => new(LanDraftBillWorkflowState.Blocked, Message: message);
    private static LanDraftBillWorkflowResult Unknown() => new(LanDraftBillWorkflowState.Unknown,
        Message: "Chưa rõ kết quả lưu bill. Giữ nguyên yêu cầu ban đầu và kiểm tra biên nhận; không tạo mã yêu cầu mới.");

    public async Task<LanDraftBillWorkflowResult> SaveAsync(LanSaveDraftBillCommand command,
        CancellationToken cancellationToken = default)
    {
        // Freeze all caller-owned lists before the first await.
        if (!LanDraftBillValidation.IsValid(command)) return new(LanDraftBillWorkflowState.Rejected, Message: "Yêu cầu lưu đơn không hợp lệ.");
        var json = Json(command);
        var frozen = JsonSerializer.Deserialize<LanSaveDraftBillCommand>(json)!;
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Subscribe();
            var identity = await IdentityAsync().ConfigureAwait(false);
            if (identity is null) return Blocked("Cần đăng nhập, quyền bán hàng và ca đang mở.");
            var loaded = await intents.LoadPendingDraftBillAsync(identity.Actor, identity.Shift, cancellationToken).ConfigureAwait(false);
            if (!Current(identity)) return Blocked("Tài khoản/ca đã thay đổi. Giữ nguyên yêu cầu để đối soát.");
            if (loaded.Status != LanDraftBillIntentLoadStatus.None &&
                (loaded.Status != LanDraftBillIntentLoadStatus.Restored || loaded.Command is null || Json(loaded.Command) != json))
                return Blocked(loaded.RecoveryMessage ?? "Yêu cầu khác đang chờ đối soát; không ghi đè.");
            await intents.SavePendingDraftBillAsync(frozen, identity.Actor, identity.Shift, cancellationToken).ConfigureAwait(false);
            if (!await ExactAsync(identity, json, cancellationToken).ConfigureAwait(false)) return Blocked("Trạng thái yêu cầu hoặc tài khoản/ca đã thay đổi.");
            // Even an explicit retry must lookup the original intent before reposting its SAME id.
            var receipt = await client.FindDraftBillReceiptAsync(frozen, cancellationToken).ConfigureAwait(false);
            if (!await ExactAsync(identity, json, cancellationToken).ConfigureAwait(false)) return Blocked("Trạng thái yêu cầu hoặc tài khoản/ca đã thay đổi.");
            if (receipt is not null) return Observe(receipt, identity, json, frozen.CommandId);
            var result = await client.SaveDraftBillAsync(frozen, cancellationToken).ConfigureAwait(false);
            if (!await ExactAsync(identity, json, cancellationToken).ConfigureAwait(false)) return Blocked("Tài khoản/ca hoặc yêu cầu đã thay đổi; giữ nguyên để đối soát.");
            if (result is { Outcome: LanDraftBillOutcome.VatPolicyChanged })
            {
                // The Server persisted nothing for this command id, so the intent is definitively refused: discard it so the
                // operator can review the refreshed totals and submit a NEW intent. The old id is never resent.
                await intents.ClearPendingDraftBillAsync(frozen.CommandId, identity.Actor, identity.Shift, cancellationToken).ConfigureAwait(false);
                _proof = null;
                return new(LanDraftBillWorkflowState.PolicyChanged, result,
                    "Chính sách VAT trên máy chủ vừa thay đổi. Tổng tiền đã được tính lại; kiểm tra rồi lưu bill lại.");
            }
            return Observe(result, identity, json, frozen.CommandId);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return Unknown(); } // Neither a storage nor a network exception clears pending intent.
        finally { _gate.Release(); }
    }

    public async Task<LanDraftBillWorkflowResult> RecoverAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            Subscribe();
            var identity = await IdentityAsync().ConfigureAwait(false);
            if (identity is null) return Blocked("Cần đăng nhập đúng tài khoản/ca để kiểm tra yêu cầu.");
            var loaded = await intents.LoadPendingDraftBillAsync(identity.Actor, identity.Shift, cancellationToken).ConfigureAwait(false);
            if (loaded.Status != LanDraftBillIntentLoadStatus.Restored || !LanDraftBillValidation.IsValid(loaded.Command))
                return Blocked(loaded.RecoveryMessage ?? "Không có yêu cầu hợp lệ để phục hồi.");
            var json = Json(loaded.Command!);
            var frozen = JsonSerializer.Deserialize<LanSaveDraftBillCommand>(json)!;
            if (!Current(identity)) return Blocked("Tài khoản/ca đã thay đổi.");
            var receipt = await client.FindDraftBillReceiptAsync(frozen, cancellationToken).ConfigureAwait(false);
            if (!await ExactAsync(identity, json, cancellationToken).ConfigureAwait(false)) return Blocked("Tài khoản/ca hoặc yêu cầu đã thay đổi.");
            return Observe(receipt, identity, json, frozen.CommandId); // Never POST from recovery.
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return Unknown(); }
        finally { _gate.Release(); }
    }

    /// <summary>Call only AFTER successfully hydrating the committed bill. False retains the intent.</summary>
    public async Task<bool> AcknowledgeCommittedAsync(Guid commandId, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var proof = _proof;
            if (proof is null || commandId != proof.Id || !Current(proof.Identity)) return false;
            if (!await ExactAsync(proof.Identity, proof.IntentJson, cancellationToken).ConfigureAwait(false)) return false;
            await intents.ClearPendingDraftBillAsync(commandId, proof.Identity.Actor, proof.Identity.Shift, cancellationToken).ConfigureAwait(false);
            if (!Current(proof.Identity)) return false;
            var loaded = await intents.LoadPendingDraftBillAsync(proof.Identity.Actor, proof.Identity.Shift, cancellationToken).ConfigureAwait(false);
            if (loaded.Status != LanDraftBillIntentLoadStatus.None) return false;
            _proof = null;
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception) { return false; }
        finally { _gate.Release(); }
    }

    private LanDraftBillWorkflowResult Observe(LanDraftBillResult? receipt, Identity identity, string json, Guid id)
    {
        _proof = null;
        if (receipt is { Outcome: LanDraftBillOutcome.Applied or LanDraftBillOutcome.Replayed,
                Revision: 1, Total: >= 0, VatRate: >= 0 and <= 1 } &&
            !string.IsNullOrWhiteSpace(receipt.BillId) && !string.IsNullOrWhiteSpace(receipt.OrderCode))
        {
            _proof = new(identity, json, id, receipt);
            return new(LanDraftBillWorkflowState.Committed, receipt);
        }
        return receipt?.Outcome is LanDraftBillOutcome.Invalid or LanDraftBillOutcome.Conflict
            ? new(LanDraftBillWorkflowState.Rejected, Message: "Máy chủ từ chối yêu cầu. Giữ nguyên yêu cầu để đối soát.") : Unknown();
    }
    private async Task<Identity?> IdentityAsync()
    {
        await session.RefreshAsync().ConfigureAwait(false);
        return session.IsAuthenticated && session.HasOpenShift && session.HasPermission(PosPermission.SalesAccess) &&
            session.User is { } user && session.WorkSession is { Status: WorkSessionStatus.Open } shift
            ? new(user.Id, shift.Id, Interlocked.Read(ref _generation)) : null;
    }
    private bool Current(Identity identity) => identity.Generation == Interlocked.Read(ref _generation) &&
        session.IsAuthenticated && session.HasOpenShift && session.HasPermission(PosPermission.SalesAccess) &&
        session.User?.Id == identity.Actor && session.WorkSession?.Id == identity.Shift;
    private async Task<bool> ExactAsync(Identity identity, string json, CancellationToken cancellationToken)
    {
        if (!Current(identity)) return false;
        var loaded = await intents.LoadPendingDraftBillAsync(identity.Actor, identity.Shift, cancellationToken).ConfigureAwait(false);
        return Current(identity) && loaded.Status == LanDraftBillIntentLoadStatus.Restored &&
            loaded.Command is not null && Json(loaded.Command) == json;
    }
    public void Dispose()
    {
        if (_subscribed) session.Changed -= Changed;
        // Do not dispose the gate while an operation may be awaiting transport; no authority is cleared.
    }
}
