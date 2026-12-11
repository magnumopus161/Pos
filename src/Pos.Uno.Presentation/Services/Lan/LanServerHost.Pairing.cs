using Pos.Core;
using WatsonWebserver;
using WatsonHttpMethod = WatsonWebserver.Core.HttpMethod;

namespace Pos.Uno.Services;

internal sealed partial class LanServerHost
{
    internal LanPairingServer Pairing { get; } = new();
    private LanDiscoveryResponder? _discovery;
    private readonly Guid _discoveryId = Guid.NewGuid();

    // ---- one-tap enrolment: a joining device raises a prompt on the server instead of the operator typing a code ----
    // There is deliberately no API that issues a code or QR for an operator to read out: the one-time secret is
    // generated inside ApproveJoin and handed only to the requesting device. See Pairing.ApproveJoin.

    /// <summary>Shop-level switch for accepting new devices. On by default.</summary>
    internal bool PairingEnabled
    {
        get => Pairing.PairingEnabled;
        set => Pairing.PairingEnabled = value;
    }

    /// <summary>The device currently asking to enrol, for the operator's prompt. Display-only.</summary>
    internal LanJoinRequestView? PendingJoin() => Pairing.PendingJoin();

    internal bool ApproveJoin(Guid requestId) => Pairing.ApproveJoin(requestId);

    internal bool DenyJoin(Guid requestId) => Pairing.DenyJoin(requestId);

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
        // Only the one-tap exchange is reachable. There is no route that hands out a code, a QR payload or the
        // endpoint+pin hint: those existed for the manual flow the product rejected, and keeping an unauthenticated
        // GET that reveals the server identity is exactly the exposure that flow needed.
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
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/pairing/request", async context =>
        {
            var request = await BodyAsync<LanJoinRequestCommand>(context);
            var ticket = request is null ? null : Pairing.RequestJoin(request.DeviceName);
            if (ticket is null) { await EmptyAsync(context, 404); return; }
            await JsonAsync(context, 200, new LanJoinTicketReply(ticket.RequestId, ticket.DeviceName));
        });
        server.Routes.PreAuthentication.Static.Add(WatsonHttpMethod.POST, "/api/v1/pairing/request/status", async context =>
        {
            var request = await BodyAsync<LanJoinStatusCommand>(context);
            var view = request is null ? null : Pairing.PendingJoin();
            if (request is null || view is null || view.RequestId != request.RequestId)
            {
                await JsonAsync(context, 200, new LanJoinStatusReply(LanJoinStatusReply.Unknown, null, null));
                return;
            }
            if (view.State == LanJoinState.Pending)
            {
                await JsonAsync(context, 200, new LanJoinStatusReply(LanJoinStatusReply.Pending, null, null));
                return;
            }
            if (view.State == LanJoinState.Denied)
            {
                await JsonAsync(context, 200, new LanJoinStatusReply(LanJoinStatusReply.Denied, null, null));
                return;
            }
            var approval = Pairing.TakeApproval(request.RequestId);
            var hint = Pairing.GetHint();
            if (approval is null || hint is null)
            {
                // Approved but already collected, or the generation aged out before collection.
                await JsonAsync(context, 200, new LanJoinStatusReply(LanJoinStatusReply.Unknown, null, null));
                return;
            }
            await JsonAsync(context, 200, new LanJoinStatusReply(LanJoinStatusReply.Approved, hint, approval.Otp6));
        });
    }
}
