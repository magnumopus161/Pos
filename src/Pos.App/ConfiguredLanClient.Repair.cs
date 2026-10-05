namespace Pos.App;

internal sealed partial class ConfiguredLanClient : ILanClientEnrollmentReset
{
    private static readonly string[] PendingIntentKeys =
    [
        CashIntentKey, ReleaseIntentKey, BillEditIntentKey, CheckoutIntentKey, QrIntentKey, DraftIntentKey,
        // Two-step shared checkout: an unresolved prepare may have locked a bill/table, an unresolved settle may be a
        // committed payment. Either strands state bound to the old endpoint/pin if the pairing is discarded.
        CheckoutPrepareIntentKey, CheckoutSettleIntentKey
    ];

    /// <summary>
    /// Forgets the paired server so the device can pair with another one. Every durable command intent is
    /// bound to the old endpoint and pin; discarding the pairing while one is unresolved would strand a
    /// possibly committed payment or bill, so any stored intent (even an unreadable one) blocks the reset.
    /// </summary>
    public async Task<(bool Success, string? Error)> ResetAsync(CancellationToken cancellationToken = default)
    {
        if (_argumentEndpoint is not null)
            return (false, "Kết nối máy chủ được cấu hình bằng tham số khởi động nên không thể đổi trong ứng dụng.");
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            foreach (var key in PendingIntentKeys)
            {
                string? stored;
                try { stored = await BillEditStorage.GetAsync(key).ConfigureAwait(false); }
                catch (Exception) { return (false, "Không đọc được trạng thái giao dịch đã lưu. Liên hệ hỗ trợ trước khi ghép lại."); }
                if (!string.IsNullOrWhiteSpace(stored))
                    return (false, "Còn giao dịch chưa được máy chủ xác nhận. Hãy kết nối lại máy chủ cũ để hoàn tất đối soát trước khi ghép với máy chủ khác.");
            }
            BillEditStorage.Remove(EndpointKey);
            BillEditStorage.Remove(PinKey);
            DisposeInner();
            _loaded = true;
            return (true, null);
        }
        finally { _gate.Release(); }
    }
}
