using Pos.Core;
using WatsonWebserver;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.App;

internal sealed partial class LanServerHost
{
    internal LanPairingServer Pairing { get; } = new();
    private LanDiscoveryResponder? _discovery;
    private readonly Guid _discoveryId = Guid.NewGuid();

    internal LanPairingIssuance IssuePairing()
    {
        if (_server is null || CertificateSha256 is null)
            throw new InvalidOperationException("Máy chủ chưa sẵn sàng.");
        return Pairing.Issue(Origin.AbsoluteUri, CertificateSha256);
    }

    private void StartDiscovery()
    {
        var result = LanDiscoveryResponder.TryStart(LanDiscoveryRole.Server, _address, Origin,
            "Beans & Bills POS", _discoveryId, LanNetworkPolicy.IsPrivateOrLoopback);
        _discovery = result.Responder;
    }

    private void StopPairingDiscovery()
    {
        var discovery = Interlocked.Exchange(ref _discovery, null);
        if (discovery is not null) discovery.DisposeAsync().AsTask().GetAwaiter().GetResult();
        // No pairing issuance survives a stopped listener or certificate rotation.
        Pairing.Cancel();
    }

    private void RegisterPairingRoutes(Webserver server)
    {
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.GET, "/api/v1/pairing/hint", async context =>
        {
            var hint = Pairing.GetHint();
            if (hint is null) { await EmptyAsync(context, 404); return; }
            await JsonAsync(context, 200, hint);
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/pairing/begin", async context =>
        {
            var request = await BodyAsync<LanPairingBeginRequest>(context);
            var result = request is null ? null : Pairing.Begin(request);
            if (result is null) { await EmptyAsync(context, 409); return; }
            await JsonAsync(context, 200, result);
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/pairing/prove", async context =>
        {
            var request = await BodyAsync<LanPairingEvidenceRequest>(context);
            var result = request is null ? null : Pairing.VerifyEvidenceMessage(request);
            if (result is null) { await EmptyAsync(context, 409); return; }
            await JsonAsync(context, 200, result);
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/pairing/qr", async context =>
        {
            var request = await BodyAsync<LanPairingQrCommand>(context);
            var result = request is null ? null : Pairing.ConsumeQr(request);
            if (result is null) { await EmptyAsync(context, 409); return; }
            await JsonAsync(context, 200, result);
        });
    }
}
