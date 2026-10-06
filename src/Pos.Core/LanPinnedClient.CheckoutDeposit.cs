using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Pos.Core;

/// <summary>
/// Booking-deposit transport for the LAN Client. Same contract shape as the prepared-settlement pair: a success
/// reply must carry the applied amount and the updated session, a failure reply must be outcome-only, and a
/// receipt lookup may never invent a result.
/// </summary>
public sealed partial class LanPinnedClient
{
    private async Task<LanApplyDepositResult?> SendDepositAsync(LanApplyDepositCommand command, bool receiptOnly,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = CurrentToken;
        if (token is null || LanPreparedDepositValidation.Normalize(command) is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            receiptOnly ? "api/v1/payments/session/deposit/receipt" : "api/v1/payments/session/deposit")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
            .ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (receiptOnly ? response.StatusCode != HttpStatusCode.OK
            : response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.BadRequest or HttpStatusCode.NotFound
                or HttpStatusCode.Conflict)) return null;
        var result = await ReadBoundedJsonOrNullAsync<LanApplyDepositResult>(response.Content, cancellationToken)
            .ConfigureAwait(false);
        if (result is null || CurrentToken != token) return null;
        if (response.StatusCode == HttpStatusCode.OK)
            return IsValidDeposit(result, command, receiptOnly) ? result : null;
        var acceptable = response.StatusCode switch
        {
            HttpStatusCode.BadRequest => result.Outcome == LanCashPaymentOutcome.Invalid,
            HttpStatusCode.NotFound => result.Outcome == LanCashPaymentOutcome.Missing,
            _ => result.Outcome is LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent
        };
        return acceptable && result.OrderCode is null && result.SessionJson is null && result.AppliedAmount == 0m &&
            result.Message is null ? result : null;
    }

    private static bool IsValidDeposit(LanApplyDepositResult result, LanApplyDepositCommand command, bool receiptOnly)
    {
        if (result.Outcome is not (LanCashPaymentOutcome.Applied or LanCashPaymentOutcome.Replayed)) return false;
        if (string.IsNullOrWhiteSpace(result.OrderCode) || result.AppliedAmount <= 0m ||
            string.IsNullOrWhiteSpace(result.SessionJson)) return false;
        try
        {
            var session = JsonSerializer.Deserialize<PaymentSession>(result.SessionJson,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
            // The Client only accepts the session it asked about, with the deposit line it expects. Replayed may be
            // read back after a restart, so a missing line would mean the receipt no longer describes reality.
            return session is not null && session.OrderCode == result.OrderCode &&
                session.Lines.Any(line => line.Method == PaymentMethod.DepositCredit &&
                    line.Reference == command.ReservationId && line.Amount == result.AppliedAmount);
        }
        catch (JsonException) { return false; }
    }
}
