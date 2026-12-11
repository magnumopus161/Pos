using Pos.Core;
using WatsonWebserver;
using WatsonWebserver.Core;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.Uno.Services;

internal sealed partial class LanServerHost
{
    private void RegisterPreparedDepositRoutes(Webserver server)
    {
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/session/deposit",
            context => PreparedDepositAsync(context, receiptOnly: false));
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/session/deposit/receipt",
            context => PreparedDepositAsync(context, receiptOnly: true));
    }

    private async Task PreparedDepositAsync(HttpContextBase context, bool receiptOnly)
    {
        LanApplyDepositResult? result;
        try
        {
            // A deposit needs the checkout boundary AND the reservation-deposit permission; both are checked against
            // the bearer's current session, never against anything the Client sent.
            var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true,
                alsoRequires: PosPermission.ReservationsDeposits);
            var actor = authorization.Actor;
            if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
            var command = await BodyAsync<LanApplyDepositCommand>(context);
            if (LanPreparedDepositValidation.Normalize(command) is null) { await EmptyAsync(context, 400); return; }
            if (_preparedDeposit is null) { await EmptyAsync(context, 501); return; }
            result = receiptOnly
                ? await _preparedDeposit.FindPreparedDepositAsync(command!, actor.UserId, actor.WorkSessionId)
                : await _preparedDeposit.ApplyPreparedDepositAsync(command!, actor.UserId, actor.WorkSessionId);
        }
        catch (OperationCanceledException) when (context.Token.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            // An outage is unresolved: never a rejection and never an inferred application.
            await EmptyAsync(context, 503);
            return;
        }
        // Receipt lookup: null (missing, changed intent, other actor/shift) is unresolved, never inferred.
        if (result is null) { await EmptyAsync(context, 404); return; }
        var status = result.Outcome switch
        {
            LanCashPaymentOutcome.Invalid => 400,
            LanCashPaymentOutcome.Missing => 404,
            LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent => 409,
            _ => 200
        };
        // Error responses carry only their typed outcome: no bill identity, revision or session payload leaks.
        var response = status == 200 ? result : new LanApplyDepositResult(result.Outcome, null, null, 0m);
        await JsonAsync(context, status, response);
    }
}
