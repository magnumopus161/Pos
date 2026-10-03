using System.Globalization;
using Pos.Core;

namespace Pos.Data;

/// <summary>Server-only, side-effect-free preparation; not mounted as a command endpoint.</summary>
public static class LanPayOsPaymentPreparation
{
    public static LanQrPaymentPreparation Prepare(LanCreateQrPaymentCommand command,
        PaymentSession authoritativeSession, string actorId, string shiftId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(authoritativeSession);
        if (command.CommandId == Guid.Empty || string.IsNullOrWhiteSpace(command.BillId)
            || command.BillId.Length > 128 || command.BillId.Any(char.IsControl)
            || command.ExpectedBillRevision < 1)
            throw new ArgumentException("Yêu cầu tạo QR không hợp lệ.", nameof(command));
        if (string.IsNullOrWhiteSpace(actorId) || string.IsNullOrWhiteSpace(shiftId)
            || authoritativeSession.CashierId != actorId || authoritativeSession.WorkSessionId != shiftId)
            throw new UnauthorizedAccessException("Phiên QR không thuộc người dùng và ca hiện tại.");
        if (authoritativeSession.Status != PaymentSessionStatus.AwaitingPayment
            || authoritativeSession.Lines.Count != 0 || string.IsNullOrWhiteSpace(authoritativeSession.SnapshotKey))
            throw new InvalidOperationException("QR cần phiên máy chủ chưa có giao dịch và snapshot xác định.");
        PaymentRules.RequireVnd(authoritativeSession.Total, nameof(authoritativeSession.Total), positive: true);
        // No culture-sensitive amount or untrusted bill text in provider idempotency key.
        var key = $"lan-qr.v1:{authoritativeSession.Id}:{command.CommandId:N}";
        var reference = PayOsPaymentProvider.CreateOrderCode(key).ToString(CultureInfo.InvariantCulture);
        var prepared = authoritativeSession.AddPendingProvider(PaymentMethod.QrTransfer,
            authoritativeSession.Total, "PayOS", reference, key, now,
            safeMetadata: new Dictionary<string, string> { ["creationIntent"] = "payos-order-code" });
        var attempt = prepared.Lines.Single().Attempts.Single();
        return new(command, prepared,
            new PaymentProviderRequest(authoritativeSession.OrderCode, authoritativeSession.Total, "VND", key),
            attempt.Id, reference);
    }
}
