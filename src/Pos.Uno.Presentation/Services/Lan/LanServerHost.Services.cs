using System.Text.Json;
using Pos.Core;
using WatsonWebserver;
using WatsonWebserver.Core;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.Uno.Services;

internal sealed partial class LanServerHost
{
    private LanRemoteServiceDispatcher? _services;

    /// <summary>
    /// Shared remote service layer: the Client's pages call the same service contracts as the Server UI and
    /// this route executes them on the Server's own service graph for the bearer's actor.
    /// </summary>
    internal LanServerHost WithSharedServices(LanRemoteServiceDispatcher services)
    {
        if (_server is not null) throw new InvalidOperationException("Shared services must be attached before the LAN Server starts.");
        _services = services;
        return this;
    }

    private void RegisterSharedServiceRoutes(Webserver server)
    {
        if (_services is null) return;
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/services", async context =>
        {
            var actor = await _sessions.RequestActorAsync(Bearer(context)).ConfigureAwait(false);
            if (actor is null) { await EmptyAsync(context, 401); return; }
            var call = await ServiceBodyAsync(context).ConfigureAwait(false);
            if (call is null) { await EmptyAsync(context, 400); return; }
            LanServiceDispatchResult result;
            try { result = await _services.DispatchAsync(call, actor, context.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (context.Token.IsCancellationRequested) { return; }
            switch (result.Status)
            {
                case LanServiceDispatchStatus.Ok:
                    context.Response.StatusCode = 200;
                    context.Response.ContentType = "application/json; charset=utf-8";
                    await context.Response.Send(JsonSerializer.Serialize(result.Reply, LanRemoteServiceJson.Options), context.Token);
                    break;
                case LanServiceDispatchStatus.Forbidden: await EmptyAsync(context, 403); break;
                case LanServiceDispatchStatus.NotFound: await EmptyAsync(context, 404); break;
                default: await EmptyAsync(context, 400); break;
            }
        });
    }

    private static async Task<LanServiceCall?> ServiceBodyAsync(HttpContextBase context)
    {
        if (context.Request.ContentLength is > LanPinnedClient.MaxServiceBodyBytes) return null;
        await context.Request.ReadBodyAsync(context.Token).ConfigureAwait(false);
        if (context.Request.DataAsBytes is not { Length: > 0 and <= LanPinnedClient.MaxServiceBodyBytes } bytes) return null;
        try { return JsonSerializer.Deserialize<LanServiceCall>(bytes, LanRemoteServiceJson.Options); }
        catch (JsonException) { return null; }
    }
}
