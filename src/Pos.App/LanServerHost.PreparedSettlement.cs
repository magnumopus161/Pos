using Pos.Core;
using WatsonWebserver;
using WatsonWebserver.Core;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.App;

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
        await JsonAsync(context, result.Outcome switch
        {
            LanCashPaymentOutcome.Invalid => 400,
            LanCashPaymentOutcome.Missing => 404,
            LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent => 409,
            _ => 200
        }, result);
    }
}
