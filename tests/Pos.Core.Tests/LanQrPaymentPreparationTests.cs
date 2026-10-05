using System.Globalization;
using Pos.Core;
using Pos.Data;

namespace Pos.Core.Tests;

public sealed class LanQrPaymentPreparationTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.Parse("2026-10-01T10:00:00Z");
    private static PaymentSession Session() => PaymentSession.Create("LAN-ORDER", 20000m,
        "actor", "Cashier", "shift", Now, "server-snapshot");
    private static LanCreateQrPaymentCommand Command() => new(Guid.NewGuid(), "bill", 2);

    [Fact]
    public void Preparation_is_pending_queryable_and_uses_only_authoritative_total()
    {
        var original = Session();
        var prepared = LanPayOsPaymentPreparation.Prepare(Command(), original, "actor", "shift", Now);
        Assert.Empty(original.Lines);
        Assert.Equal(20000m, prepared.Request.Amount);
        Assert.Equal("VND", prepared.Request.Currency);
        Assert.Equal(PayOsPaymentProvider.CreateOrderCode(prepared.Request.IdempotencyKey).ToString(CultureInfo.InvariantCulture), prepared.QueryReference);
        var line = Assert.Single(prepared.Session.Lines);
        Assert.Equal(PaymentMethod.QrTransfer, line.Method);
        Assert.Equal(PaymentLineStatus.Pending, line.Status);
        Assert.Equal(PaymentConfirmationSource.Provider, line.ConfirmationSource);
        Assert.Equal("payos-order-code", Assert.Single(line.Attempts).SafeMetadata["creationIntent"]);
        Assert.Equal(0m, prepared.Session.PaidAmount);
        Assert.NotEqual(PaymentSessionStatus.Paid, prepared.Session.Status);
    }

    [Fact]
    public void Same_persisted_session_and_command_produce_same_provider_key_not_second_link()
    {
        var session = Session();
        var command = Command();
        var first = LanPayOsPaymentPreparation.Prepare(command, session, "actor", "shift", Now);
        var second = LanPayOsPaymentPreparation.Prepare(command, session, "actor", "shift", Now.AddMinutes(1));
        Assert.Equal(first.Request, second.Request);
        Assert.Equal(first.QueryReference, second.QueryReference);
        Assert.Throws<InvalidOperationException>(() => LanPayOsPaymentPreparation.Prepare(command, first.Session, "actor", "shift", Now));
    }

    [Fact]
    public void Invalid_actor_shift_command_or_snapshot_cannot_prepare_provider_request()
    {
        var session = Session();
        var command = Command();
        Assert.Throws<UnauthorizedAccessException>(() => LanPayOsPaymentPreparation.Prepare(command, session, "other", "shift", Now));
        Assert.Throws<UnauthorizedAccessException>(() => LanPayOsPaymentPreparation.Prepare(command, session, "actor", "other", Now));
        Assert.Throws<ArgumentException>(() => LanPayOsPaymentPreparation.Prepare(command with { CommandId = Guid.Empty }, session, "actor", "shift", Now));
        Assert.Throws<ArgumentException>(() => LanPayOsPaymentPreparation.Prepare(command with { ExpectedBillRevision = 0 }, session, "actor", "shift", Now));
        Assert.Throws<InvalidOperationException>(() => LanPayOsPaymentPreparation.Prepare(command, session with { SnapshotKey = "" }, "actor", "shift", Now));
    }

    [Fact]
    public void Pending_QR_cannot_be_confirmed_manually_or_by_unverified_provider_result()
    {
        var prepared = LanPayOsPaymentPreparation.Prepare(Command(), Session(), "actor", "shift", Now);
        Assert.Throws<ArgumentOutOfRangeException>(() => prepared.Session.AddSucceededManual(PaymentMethod.QrTransfer, 20000m, "staff-reference", Now));
        var bound = prepared.Session.BindProviderReference(prepared.AttemptId, "provider-link", Now);
        var unverified = new PaymentProviderResult(PaymentAttemptStatus.Succeeded, "provider-link", "tx", Amount: 20000m);
        Assert.Throws<InvalidOperationException>(() => bound.ApplyProviderResult(prepared.AttemptId, unverified, Now));
        var verified = unverified with { Verification = PaymentVerificationLevel.ProviderApi };
        Assert.Throws<InvalidOperationException>(() => bound.ApplyProviderResult(prepared.AttemptId, verified with { Amount = 1m }, Now));
        Assert.Throws<InvalidOperationException>(() => bound.ApplyProviderResult(prepared.AttemptId, verified with { ProviderReference = "other" }, Now));
        Assert.Throws<InvalidOperationException>(() => bound.ApplyProviderResult(prepared.AttemptId, verified with { Currency = "USD" }, Now));
        Assert.Equal(PaymentSessionStatus.Paid, bound.ApplyProviderResult(prepared.AttemptId, verified, Now).Status);
    }
}
