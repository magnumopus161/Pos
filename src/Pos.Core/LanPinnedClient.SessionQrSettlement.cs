using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pos.Core;

/// <summary>
/// Session-QR settlement transport for the LAN Client: the Client states identity only, and the Server asks the
/// provider itself. A success reply must carry a session that is actually PAID; anything else stays unresolved -
/// never presented as a settled order.
/// </summary>
public sealed partial class LanPinnedClient
{
    private async Task<LanSessionQrResult?> SendSessionQrSettlementAsync(LanSettleSessionQrCommand command,
        bool receiptOnly, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = CurrentToken;
        if (token is null || LanCreateSessionQrValidation.Normalize(command) is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            receiptOnly ? "api/v1/payments/qr/session/settle/receipt" : "api/v1/payments/qr/session/settle")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (receiptOnly ? response.StatusCode != HttpStatusCode.OK
            : response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.NotFound or HttpStatusCode.Conflict
                or HttpStatusCode.ServiceUnavailable)) return null;
        var result = await ReadBoundedJsonOrNullAsync<LanSessionQrResult>(response.Content, cancellationToken)
            .ConfigureAwait(false);
        if (result is null || CurrentToken != token) return null;
        if (response.StatusCode == HttpStatusCode.OK)
        {
            // A settlement is proven by the session the Server returns: it must be PAID, from this very session, and at
            // a version the Server advanced. Anything else is not a settlement.
            if (result.Outcome != LanQrRecoveryOutcome.Recorded || result.Session is null ||
                result.Session.Id != command.SessionId || result.Session.Status != PaymentSessionStatus.Paid ||
                result.Session.Version < command.ExpectedSessionVersion) return null;
            return result;
        }
        var acceptable = response.StatusCode switch
        {
            HttpStatusCode.NotFound => result.Outcome == LanQrRecoveryOutcome.Missing,
            HttpStatusCode.ServiceUnavailable => result.Outcome == LanQrRecoveryOutcome.Unknown,
            _ => result.Outcome is LanQrRecoveryOutcome.Conflict
        };
        return acceptable && result.Session is null && result.Payload is null ? result : null;
    }
}
