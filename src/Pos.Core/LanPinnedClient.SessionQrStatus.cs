using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Pos.Core;

public sealed partial class LanPinnedClient
{
    public Task<LanSessionQrResult?> RefreshSessionQrAsync(LanSessionQrStatusCommand command,
        CancellationToken cancellationToken = default) => SendSessionQrStatusAsync(command, false, cancellationToken);
    public Task<LanSessionQrResult?> FindSessionQrStatusAsync(LanSessionQrStatusCommand command,
        CancellationToken cancellationToken = default) => SendSessionQrStatusAsync(command, true, cancellationToken);

    private async Task<LanSessionQrResult?> SendSessionQrStatusAsync(LanSessionQrStatusCommand command,
        bool receiptOnly, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = CurrentToken;
        if (token is null || LanCreateSessionQrValidation.Normalize(command) is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            receiptOnly ? "api/v1/payments/qr/session/status/receipt" : "api/v1/payments/qr/session/status")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (receiptOnly ? response.StatusCode != HttpStatusCode.OK : response.StatusCode is not
            (HttpStatusCode.OK or HttpStatusCode.Conflict or HttpStatusCode.NotFound or HttpStatusCode.ServiceUnavailable)) return null;
        var result = await ReadBoundedJsonOrNullAsync<LanSessionQrResult>(response.Content, cancellationToken).ConfigureAwait(false);
        if (result is null || CurrentToken != token) return null;
        if (response.StatusCode == HttpStatusCode.OK)
        {
            var method = command.Kind == LanSessionProviderKind.Edc ? PaymentMethod.Card : PaymentMethod.QrTransfer;
            return result.Outcome == LanQrRecoveryOutcome.Recorded && result.Session is { } session &&
                session.Id == command.SessionId && session.Version >= command.ExpectedSessionVersion &&
                session.Lines.Any(line => line.Method == method && line.Attempts.Count > 0) ? result : null;
        }
        var expected = response.StatusCode switch
        {
            HttpStatusCode.NotFound => LanQrRecoveryOutcome.Missing,
            HttpStatusCode.Conflict => LanQrRecoveryOutcome.Conflict,
            _ => LanQrRecoveryOutcome.Unknown
        };
        return result.Outcome == expected && result.Session is null && result.Payload is null ? result : null;
    }
}
