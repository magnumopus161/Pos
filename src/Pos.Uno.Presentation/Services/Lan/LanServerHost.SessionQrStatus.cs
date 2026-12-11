using Pos.Core;
using WatsonWebserver;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.Uno.Services;

internal sealed partial class LanServerHost
{
    private void RegisterSessionQrStatusRoutes(Webserver server)
    {
        foreach (var receiptOnly in new[] { false, true })
            server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST,
                receiptOnly ? "/api/v1/payments/qr/session/status/receipt" : "/api/v1/payments/qr/session/status",
                async context =>
                {
                    LanSessionQrResult? result;
                    try
                    {
                        var authorization = await AuthorizeBusinessAsync(context, PosPermission.SalesCheckout, requireTables: true);
                        var actor = authorization.Actor;
                        if (actor?.WorkSessionId is null) { await EmptyAsync(context, authorization.StatusCode); return; }
                        var command = await BodyAsync<LanSessionQrStatusCommand>(context);
                        if (LanCreateSessionQrValidation.Normalize(command) is null) { await EmptyAsync(context, 400); return; }
                        result = receiptOnly
                            ? await _sessionQr!.FindStatusAsync(command!, actor.UserId, actor.WorkSessionId, context.Token)
                            : await _sessionQr!.RefreshAsync(command!, actor.UserId, actor.WorkSessionId, context.Token);
                    }
                    catch (OperationCanceledException) when (context.Token.IsCancellationRequested) { throw; }
                    catch (Exception) { await EmptyAsync(context, 503); return; }
                    if (result is null) { await EmptyAsync(context, receiptOnly ? 404 : 503); return; }
                    var status = result.Outcome switch
                    {
                        LanQrRecoveryOutcome.Recorded => 200,
                        LanQrRecoveryOutcome.Missing => 404,
                        LanQrRecoveryOutcome.Conflict => 409,
                        _ => 503
                    };
                    await JsonAsync(context, status, status == 200 ? result : new LanSessionQrResult(result.Outcome));
                });
    }
}
