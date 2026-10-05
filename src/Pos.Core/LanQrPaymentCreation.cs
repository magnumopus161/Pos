namespace Pos.Core;

/// <summary>
/// Server-only provider orchestration. Only a newly committed preparation may request
/// a QR. Replayed intents query the original reference; they never issue another request.
/// Host must authorize actor, shift and entitlement before every invocation.
/// </summary>
public sealed class LanQrPaymentCreation(ILanQrPaymentStore store, IOrderStore orders, IPaymentProvider provider)
{
    public async Task<LanQrRecoveryResult> CreateAsync(LanCreateQrPaymentCommand command,
        string actorId, string actorName, string shiftId, CancellationToken cancellationToken = default)
    {
        // Reject incompatible adapters before creating a durable payment lock.
        if (!string.Equals(provider.Key, "PayOS", StringComparison.OrdinalIgnoreCase))
            return new(LanQrRecoveryOutcome.Unknown);
        cancellationToken.ThrowIfCancellationRequested();
        var result = await store.PrepareQrAsync(command, actorId, actorName, shiftId);
        if (result.Outcome == LanQrPreparationOutcome.Replayed)
            return await new LanQrPaymentRecovery(store, orders, provider)
                .RecoverAsync(command, actorId, shiftId, cancellationToken);
        if (result.Outcome != LanQrPreparationOutcome.Prepared || result.Preparation is not { } preparation)
            return new(result.Outcome == LanQrPreparationOutcome.Missing
                ? LanQrRecoveryOutcome.Missing : LanQrRecoveryOutcome.Conflict);
        PaymentProviderResult observation;
        try
        {
            observation = await provider.CreateAsync(preparation.Request, cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        { return new(LanQrRecoveryOutcome.Unknown); }
        catch (HttpRequestException) { return new(LanQrRecoveryOutcome.Unknown); }
        catch (System.IO.IOException) { return new(LanQrRecoveryOutcome.Unknown); }
        catch (System.Text.Json.JsonException) { return new(LanQrRecoveryOutcome.Unknown); }
        // Preserve persisted preparation after provider signature/configuration faults;
        // retry must query the same reference, never issue another QR request.
        catch (UnauthorizedAccessException) { return new(LanQrRecoveryOutcome.Unknown); }
        catch (InvalidOperationException) { return new(LanQrRecoveryOutcome.Unknown); }
        var recorded = await store.ApplyQrProviderResultAsync(command, preparation.Session.Version,
            observation, actorId, shiftId);
        return recorded.Outcome switch
        {
            LanQrObservationOutcome.Recorded => new(LanQrRecoveryOutcome.Recorded, recorded.Session),
            LanQrObservationOutcome.Conflict => new(LanQrRecoveryOutcome.Conflict, recorded.Session),
            LanQrObservationOutcome.Missing => new(LanQrRecoveryOutcome.Missing),
            _ => new(LanQrRecoveryOutcome.Unknown)
        };
    }
}
