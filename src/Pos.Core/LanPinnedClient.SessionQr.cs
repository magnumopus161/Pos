using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pos.Core;

/// <summary>
/// Session-QR transport for the LAN Client. Same contract shape as the deposit and settlement pairs: a success reply
/// must carry the session with a pending QR attempt and the payload the page displays, a failure reply must be
/// outcome-only, and a receipt lookup may never invent a result.
/// </summary>
public sealed partial class LanPinnedClient
{
    private async Task<LanSessionQrResult?> SendSessionQrAsync(LanCreateSessionQrCommand command, bool receiptOnly,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = CurrentToken;
        if (token is null || LanCreateSessionQrValidation.Normalize(command) is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            receiptOnly ? "api/v1/payments/qr/session/receipt" : "api/v1/payments/qr/session")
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
            return IsValidSessionQr(result, command) ? result : null;
        // Unresolved (503), missing (404) and conflict (409) are typed refusals with nothing else attached.
        var acceptable = response.StatusCode switch
        {
            HttpStatusCode.NotFound => result.Outcome == LanQrRecoveryOutcome.Missing,
            // A 503 means the Server could not resolve the request: it is neither success nor failure.
            HttpStatusCode.ServiceUnavailable => result.Outcome == LanQrRecoveryOutcome.Unknown,
            _ => result.Outcome is LanQrRecoveryOutcome.Conflict
        };
        return acceptable && result.Session is null && result.Payload is null ? result : null;
    }

    private static bool IsValidSessionQr(LanSessionQrResult result, LanCreateSessionQrCommand command)
    {
        if (result.Outcome is not (LanQrRecoveryOutcome.Recorded or LanQrRecoveryOutcome.Conflict)) return false;
        if (result.Session is null || result.Session.Id != command.SessionId ||
            result.Session.Version <= command.ExpectedSessionVersion) return false;
        // A recorded QR must actually carry the pending transfer attempt it claims; a conflict need not.
        if (result.Outcome == LanQrRecoveryOutcome.Recorded)
        {
            if (command.Kind == LanSessionProviderKind.Qr && string.IsNullOrWhiteSpace(result.Payload)) return false;
            var method = command.Kind == LanSessionProviderKind.Edc ? PaymentMethod.Card : PaymentMethod.QrTransfer;
            var line = result.Session.Lines.FirstOrDefault(item => item.Method == method);
            if (line is null || line.Attempts.Count == 0) return false;
        }
        try
        {
            // The session must survive a round trip as the same value the Server sent.
            var json = JsonSerializer.Serialize(result.Session, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            var round = JsonSerializer.Deserialize<PaymentSession>(json,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            return round is not null && round.Id == result.Session.Id && round.Version == result.Session.Version;
        }
        catch (JsonException) { return false; }
    }
}
