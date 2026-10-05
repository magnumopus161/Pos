using System.Text.Json;

namespace Pos.Core;

/// <summary>
/// Durably autosaves every active-cart mutation before it returns. Drafts are scoped to the
/// authenticated user and open work session and expire after 24 hours.
/// </summary>
public sealed class CartRecoveryCoordinator : IDisposable
{
    private static readonly TimeSpan DraftLifetime = TimeSpan.FromHours(24);
    private readonly Cart _cart;
    private readonly AuthSession _auth;
    private readonly ICartRecoveryStore _store;
    private string? _recoveredSessionId;
    private bool _suppress;

    public CartRecoveryCoordinator(Cart cart, AuthSession auth, ICartRecoveryStore store)
    {
        _cart = cart;
        _auth = auth;
        _store = store;
        _cart.Changed += CartChanged;
    }

    public bool HasRecoveredDraft { get; private set; }
    public string RecoveryMessage => "Đã khôi phục giỏ hàng và ca làm việc sau khi ứng dụng bị gián đoạn.";
    public event Action? Changed;

    public async Task RecoverAsync(CancellationToken cancellationToken = default)
    {
        var user = _auth.User;
        var shift = _auth.WorkSession;
        if (user is null || shift?.Status != WorkSessionStatus.Open || _recoveredSessionId == shift.Id) return;
        // The draft read belongs to this actor and shift. Logout or a different login while the store is
        // being read must not repopulate the cart, nor mark the new shift as already recovered.
        var generation = _auth.IdentityGeneration;
        await _store.DeleteExpiredAsync(DateTimeOffset.Now, cancellationToken);
        if (generation != _auth.IdentityGeneration) return;
        var draft = await _store.FindAsync(shift.Id, user.Id, cancellationToken);
        if (generation != _auth.IdentityGeneration) return;
        _recoveredSessionId = shift.Id;
        if (draft is null || draft.ExpiresAt <= DateTimeOffset.Now || !_cart.IsEmpty) return;
        var snapshot = JsonSerializer.Deserialize<CartRecoverySnapshot>(draft.SnapshotJson)
            ?? throw new InvalidOperationException("Draft giỏ hàng không hợp lệ.");
        _suppress = true;
        try { _cart.RestoreRecoverySnapshot(snapshot); }
        finally { _suppress = false; }
        HasRecoveredDraft = true;
        Changed?.Invoke();
    }

    public async Task DiscardRecoveredDraftAsync(CancellationToken cancellationToken = default)
    {
        var shiftId = _auth.WorkSession?.Id;
        _suppress = true;
        try { _cart.Clear(); }
        finally { _suppress = false; }
        if (!string.IsNullOrWhiteSpace(shiftId)) await _store.DeleteAsync(shiftId, cancellationToken);
        HasRecoveredDraft = false;
        Changed?.Invoke();
    }

    public void AcknowledgeRecovery()
    {
        HasRecoveredDraft = false;
        Changed?.Invoke();
    }

    private void CartChanged()
    {
        if (_suppress) return;
        var user = _auth.User;
        var shift = _auth.WorkSession;
        if (user is null || shift?.Status != WorkSessionStatus.Open) return;
        if (_cart.IsEmpty)
        {
            _store.DeleteImmediate(shift.Id);
            return;
        }
        var now = DateTimeOffset.Now;
        var json = JsonSerializer.Serialize(_cart.CaptureRecoverySnapshot());
        _store.SaveImmediate(new CartRecoveryDraft(shift.Id, user.Id, json, now, now.Add(DraftLifetime)));
    }

    public void Dispose() => _cart.Changed -= CartChanged;
}
