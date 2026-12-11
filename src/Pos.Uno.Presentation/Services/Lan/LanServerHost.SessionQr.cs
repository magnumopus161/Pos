using Pos.Core;
using WatsonWebserver;
using WatsonWebserver.Core;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.Uno.Services;

internal sealed partial class LanServerHost
{
    private void RegisterSessionQrRoutes(Webserver server)
    {
        if (_sessionQr is null) return;
        RegisterSessionQrStatusRoutes(server);
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/session",
            async context =>
            {
                LanSessionQrResult? result;
                try
                {
                    var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                    var actor = authorization.Actor;
                    if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                    var command = await BodyAsync<LanCreateSessionQrCommand>(context);
                    if (LanCreateSessionQrValidation.Normalize(command) is null) { await EmptyAsync(context, 400); return; }
                    result = await _sessionQr.CreateAsync(command!, actor.UserId, actor.DisplayName, actor.WorkSessionId,
                        context.Token);
                }
                catch (OperationCanceledException) when (context.Token.IsCancellationRequested) { throw; }
                catch (Exception)
                {
                    // An outage is unresolved: never a rejection and never an inferred QR.
                    await EmptyAsync(context, 503);
                    return;
                }
                if (result is null) { await EmptyAsync(context, 503); return; }
                var status = result.Outcome switch
                {
                    LanQrRecoveryOutcome.Missing => 404,
                    LanQrRecoveryOutcome.Conflict => 409,
                    LanQrRecoveryOutcome.Unknown => 503,
                    _ => 200
                };
                // Non-success replies carry the typed outcome only: no session or payload leaks on a refusal.
                var response = status == 200 ? result : new LanSessionQrResult(result.Outcome);
                await JsonAsync(context, status, response);
            });
        // Explicit receipt lookup so a lost reply can be reconciled without asking the provider again.
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/session/receipt",            async context =>
            {
                LanSessionQrResult? result;
                try
                {
                    var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                    var actor = authorization.Actor;
                    if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                    var command = await BodyAsync<LanCreateSessionQrCommand>(context);
                    if (LanCreateSessionQrValidation.Normalize(command) is null) { await EmptyAsync(context, 400); return; }
                    result = await _sessionQr.FindAsync(command!, actor.UserId, actor.WorkSessionId, context.Token);
                }
                catch (OperationCanceledException) when (context.Token.IsCancellationRequested) { throw; }
                catch (Exception) { await EmptyAsync(context, 503); return; }
                if (result is null) { await EmptyAsync(context, 404); return; }
                await JsonAsync(context, 200, result);
            });
        if (_sessionQrSettlement is null) return;
        // Settlement: the Server asks the provider itself and commits only what the provider confirms.
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/session/settle",
            async context =>
            {
                LanSessionQrResult? result;
                try
                {
                    var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                    var actor = authorization.Actor;
                    if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                    var command = await BodyAsync<LanSettleSessionQrCommand>(context);
                    if (LanCreateSessionQrValidation.Normalize(command) is null) { await EmptyAsync(context, 400); return; }
                    result = await _sessionQrSettlement.SettleAsync(command!, actor.UserId, actor.DisplayName,
                        actor.WorkSessionId, context.Token);
                }
                catch (OperationCanceledException) when (context.Token.IsCancellationRequested) { throw; }
                catch (Exception) { await EmptyAsync(context, 503); return; }
                var status = result.Outcome switch
                {
                    LanQrRecoveryOutcome.Missing => 404,
                    LanQrRecoveryOutcome.Conflict => 409,
                    LanQrRecoveryOutcome.Unknown => 503,
                    _ => 200
                };
                await JsonAsync(context, status, status == 200 ? result : new LanSessionQrResult(result.Outcome));
            });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/payments/qr/session/settle/receipt",
            async context =>
            {
                LanSessionQrResult? result;
                try
                {
                    var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                    var actor = authorization.Actor;
                    if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                    var command = await BodyAsync<LanSettleSessionQrCommand>(context);
                    if (LanCreateSessionQrValidation.Normalize(command) is null) { await EmptyAsync(context, 400); return; }
                    result = await _sessionQrSettlement.FindAsync(command!, actor.UserId, actor.WorkSessionId, context.Token);
                }
                catch (OperationCanceledException) when (context.Token.IsCancellationRequested) { throw; }
                catch (Exception) { await EmptyAsync(context, 503); return; }
                if (result is null) { await EmptyAsync(context, 404); return; }
                await JsonAsync(context, 200, result);
            });
    }
}
