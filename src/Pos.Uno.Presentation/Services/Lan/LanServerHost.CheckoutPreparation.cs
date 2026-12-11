using Pos.Core;
using WatsonWebserver;
using WatsonWebserver.Core;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.Uno.Services;

internal sealed partial class LanServerHost
{
    private void RegisterCheckoutPreparationRoutes(Webserver server)
    {
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/session/prepare",
            context => CheckoutPreparationAsync(context, receiptOnly: false));
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/session/prepare/receipt",
            context => CheckoutPreparationAsync(context, receiptOnly: true));
    }

    private async Task CheckoutPreparationAsync(HttpContextBase context, bool receiptOnly)
    {
        LanCheckoutPreparationResult? result;
        try
        {
            // Conservative Tables admission matches tender routes, even for takeaway.
            // Identity and shift come exclusively from the fresh bearer session.
            var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
            var actor = authorization.Actor;
            if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
            var command = await BodyAsync<LanPrepareCheckoutCommand>(context);
            if (!LanCheckoutPreparationValidation.IsValid(command)) { await EmptyAsync(context, 400); return; }
            if (_checkoutPreparation is null) { await EmptyAsync(context, 501); return; }
            result = receiptOnly
                ? await _checkoutPreparation.FindCheckoutPreparationReceiptAsync(command!, actor.UserId, actor.WorkSessionId)
                : await _checkoutPreparation.PrepareCheckoutAsync(command!, actor.UserId, actor.DisplayName, actor.WorkSessionId);
        }
        catch (OperationCanceledException) when (context.Token.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // An outage is unresolved, never a rejection or an inferred successful preparation.
            // Do not disclose storage/provider details or substitute any UI-session store.
            await EmptyAsync(context, 503);
            return;
        }
        if (result is null) { await EmptyAsync(context, 404); return; }
        var status = result.Outcome switch
        {
            LanCheckoutPreparationOutcome.Invalid => 400,
            LanCheckoutPreparationOutcome.Missing => 404,
            LanCheckoutPreparationOutcome.Conflict or LanCheckoutPreparationOutcome.ChangedIntent => 409,
            _ => 200
        };
        // Non-success projections are outcome-only: do not disclose bill/table revisions for a stale intent.
        var response = status == 200 ? result : new LanCheckoutPreparationResult(result.Outcome);
        if (status == 200 && response.Capabilities is { } frozen)
        {
            // The receipt keeps the CONFIGURATION only (it is an immutable projection nobody may restamp), but the Client
            // needs to know which operations the Server can actually perform before it offers a payment mode: the Server
            // answers that live, from its own settings and the adapters it mounted. Without this the shared page hides the
            // dynamic QR, the integrated terminal and the cash+QR split even on a Server that can serve them.
            response = response with
            {
                Capabilities = frozen with
                {
                    CanCreateQr = frozen.QrEnabled && (_sessionQr?.CanCreateQr ?? false),
                    CanAdvanceCash = frozen.CashEnabled,
                    CanAdvanceCard = frozen.CardEnabled
                        && (frozen.CardMode == EdcMode.Independent || (_sessionQr?.CanAdvanceEdc ?? false)),
                    CanComplete = true
                }
            };
        }
        await JsonAsync(context, status, response);
    }
}
