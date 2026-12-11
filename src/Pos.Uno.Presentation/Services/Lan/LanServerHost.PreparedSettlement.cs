using Pos.Core;
using WatsonWebserver;
using WatsonWebserver.Core;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.Uno.Services;

internal sealed partial class LanServerHost
{
    private void RegisterPreparedSettlementRoutes(Webserver server)
    {
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/session/settle",
            context => PreparedSettlementAsync(context, receiptOnly: false));
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/session/settle/receipt",
            context => PreparedSettlementAsync(context, receiptOnly: true));
    }

    private async Task PreparedSettlementAsync(HttpContextBase context, bool receiptOnly)
    {
        LanCashPaymentResult? result;
        try
        {
            // Same admission as /payments/checkout (tender route): fresh bearer, SalesCheckout, open shift,
            // Sales + Tables licence and CanStartSale. Identity and shift come exclusively from the bearer session.
            var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
            var actor = authorization.Actor;
            if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
            var command = await BodyAsync<LanSettlePreparedCheckoutCommand>(context);
            if (LanPreparedSettlementValidation.Normalize(command) is null) { await EmptyAsync(context, 400); return; }
            if (_preparedSettlement is null) { await EmptyAsync(context, 501); return; }
#if DEBUG
            // Hold the FIRST settle request — or the FIRST settle receipt lookup — BEFORE any storage action: the
            // Server receives the intent but never replies within an operator-visible period, so the Client observes
            // an unknown outcome. Holding the lookup too is what leaves the outcome genuinely unknown: otherwise the
            // Client recovers it from the receipt. Recovery after restart reuses the SAME immutable intent.
            if (E2eLanPreparedSettlementFault.TryConsume(receiptOnly))
                await Task.Delay(TimeSpan.FromSeconds(150), context.Token);
#endif
            result = receiptOnly
                ? await _preparedSettlement.FindPreparedCheckoutSettlementAsync(command!, actor.UserId, actor.WorkSessionId)
                : await _preparedSettlement.SettlePreparedCheckoutAsync(command!, actor.UserId, actor.WorkSessionId);
        }
        catch (OperationCanceledException) when (context.Token.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // An outage is unresolved: never a rejection or an inferred settlement; no storage/provider detail leaks.
            await EmptyAsync(context, 503);
            return;
        }
        // Receipt lookup: null (missing, changed intent, other actor/shift) is unresolved, never inferred.
        if (result is null) { await EmptyAsync(context, 404); return; }
#if DEBUG
        // Committed, but the reply is withheld: the Client must treat the outcome as unknown, and the durable
        // receipt is what a later reconcile reads.
        if (!receiptOnly && result.Outcome is LanCashPaymentOutcome.Applied or LanCashPaymentOutcome.Replayed
            && E2eLanPreparedSettlementFault.TryConsumeAfterCommit())
        {
            await Task.Delay(TimeSpan.FromSeconds(150), context.Token);
            return;
        }
#endif
        var status = result.Outcome switch
        {
            LanCashPaymentOutcome.Invalid => 400,
            LanCashPaymentOutcome.Missing => 404,
            LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent => 409,
            _ => 200
        };
        // Error responses carry only their typed outcome. The Client rejects projection data on a failure,
        // and the Server must not disclose even partial bill/session state for stale or conflicting intents.
        var response = status == 200 ? result : new LanCashPaymentResult(result.Outcome);
        await JsonAsync(context, status, response);
    }
}
