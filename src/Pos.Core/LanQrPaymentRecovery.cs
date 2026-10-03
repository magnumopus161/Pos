namespace Pos.Core;

public enum LanQrRecoveryOutcome { Recorded, Unknown, Conflict, Missing }
public sealed record LanQrRecoveryResult(LanQrRecoveryOutcome Outcome, PaymentSession? Session = null);

/// <summary>
/// Server-only recovery. Queries the original persisted reference; never creates or
/// cancels a provider request. Host must authorize actor/shift before invocation.
/// Funded session is not order settlement.
/// </summary>
public sealed class LanQrPaymentRecovery(ILanQrPaymentStore receipts, IOrderStore orders, IPaymentProvider provider)
{
    public async Task<LanQrRecoveryResult> RecoverAsync(LanCreateQrPaymentCommand command,
        string actorId, string shiftId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var receipt = await receipts.FindQrPreparationAsync(command, actorId, shiftId);
        if (receipt?.Preparation is not { } preparation) return new(LanQrRecoveryOutcome.Missing);
        if (!string.Equals(provider.Key, "PayOS", StringComparison.OrdinalIgnoreCase))
            return new(LanQrRecoveryOutcome.Unknown);
        var session = await orders.FindPaymentSessionAsync(preparation.Session.OrderCode);
        if (session is null || session.Id != preparation.Session.Id || session.CashierId != actorId
            || session.WorkSessionId != shiftId) return new(LanQrRecoveryOutcome.Missing);
        var attempt = session.Lines.SelectMany(line => line.Attempts)
            .SingleOrDefault(item => item.Id == preparation.AttemptId);
        if (attempt is null) return new(LanQrRecoveryOutcome.Missing);
        var reference = attempt.SafeMetadata.GetValueOrDefault("creationIntent") == "payos-order-code"
            ? preparation.QueryReference : attempt.ProviderReference;
        PaymentProviderResult proof;
        try { proof = await provider.GetStatusAsync(reference, cancellationToken); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return new(LanQrRecoveryOutcome.Unknown); }
        catch (HttpRequestException) { return new(LanQrRecoveryOutcome.Unknown); }
        catch (System.IO.IOException) { return new(LanQrRecoveryOutcome.Unknown); }
        catch (System.Text.Json.JsonException) { return new(LanQrRecoveryOutcome.Unknown); }
        // Provider signature/configuration rejection is not a LAN bearer rejection or
        // proof that the original provider request did not commit.
        catch (UnauthorizedAccessException) { return new(LanQrRecoveryOutcome.Unknown); }
        catch (InvalidOperationException) { return new(LanQrRecoveryOutcome.Unknown); }
        var observed = await receipts.ApplyQrProviderResultAsync(command, session.Version, proof, actorId, shiftId);
        return observed.Outcome switch
        {
            LanQrObservationOutcome.Recorded => new(LanQrRecoveryOutcome.Recorded, observed.Session),
            LanQrObservationOutcome.Conflict => new(LanQrRecoveryOutcome.Conflict, observed.Session),
            LanQrObservationOutcome.Missing => new(LanQrRecoveryOutcome.Missing),
            _ => new(LanQrRecoveryOutcome.Unknown)
        };
    }
}
