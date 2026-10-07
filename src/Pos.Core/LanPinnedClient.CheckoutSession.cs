using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Pos.Core;

/// <summary>
/// Pinned-HTTPS client side of the two-step shared-checkout protocol: <c>/api/v1/payments/session/prepare</c> and
/// <c>/api/v1/payments/session/settle</c> (each with <c>/receipt</c>). Contract mirrors the existing payment methods:
/// commands carry no actor, shift, total or settings; 401 clears only the bearer; 403/501/503, transport faults,
/// malformed, oversized or mismatching replies are Unknown (<c>null</c>), never a rejection and never permission to
/// mint a new command ID. Responses are size-bounded and checked against the ORIGINAL command before being trusted.
/// </summary>
public sealed partial class LanPinnedClient
{
    /// <summary>Preparation/settlement projections are small; anything larger is not a protocol reply.</summary>
    private const int MaxCheckoutSessionResponseBytes = 16 * 1024;
    private const decimal MaxCheckoutAmount = 1_000_000_000m;

    public Task<LanCheckoutPreparationResult?> PrepareCheckoutAsync(LanPrepareCheckoutCommand command,
        CancellationToken cancellationToken = default) => SendPreparationAsync(command, receiptOnly: false, cancellationToken);

    public Task<LanCheckoutPreparationResult?> FindCheckoutPreparationReceiptAsync(LanPrepareCheckoutCommand command,
        CancellationToken cancellationToken = default) => SendPreparationAsync(command, receiptOnly: true, cancellationToken);

    public Task<LanCashPaymentResult?> SettlePreparedCheckoutAsync(LanSettlePreparedCheckoutCommand command,
        CancellationToken cancellationToken = default) => SendSettlementAsync(command, receiptOnly: false, cancellationToken);

    public Task<LanCashPaymentResult?> FindPreparedCheckoutSettlementAsync(LanSettlePreparedCheckoutCommand command,
        CancellationToken cancellationToken = default) => SendSettlementAsync(command, receiptOnly: true, cancellationToken);

    public Task<LanSessionQrResult?> SettleSessionQrAsync(LanSettleSessionQrCommand command,
        CancellationToken cancellationToken = default) => SendSessionQrSettlementAsync(command, receiptOnly: false, cancellationToken);

    public Task<LanSessionQrResult?> FindSessionQrSettlementAsync(LanSettleSessionQrCommand command,
        CancellationToken cancellationToken = default) => SendSessionQrSettlementAsync(command, receiptOnly: true, cancellationToken);
    public Task<LanSessionQrResult?> CreateSessionQrAsync(LanCreateSessionQrCommand command,
        CancellationToken cancellationToken = default) => SendSessionQrAsync(command, receiptOnly: false, cancellationToken);

    public Task<LanSessionQrResult?> FindSessionQrAsync(LanCreateSessionQrCommand command,
        CancellationToken cancellationToken = default) => SendSessionQrAsync(command, receiptOnly: true, cancellationToken);
    public Task<LanApplyDepositResult?> ApplyPreparedDepositAsync(LanApplyDepositCommand command,
        CancellationToken cancellationToken = default) => SendDepositAsync(command, receiptOnly: false, cancellationToken);

    public Task<LanApplyDepositResult?> FindPreparedDepositAsync(LanApplyDepositCommand command,
        CancellationToken cancellationToken = default) => SendDepositAsync(command, receiptOnly: true, cancellationToken);

    private async Task<LanCheckoutPreparationResult?> SendPreparationAsync(LanPrepareCheckoutCommand command,
        bool receiptOnly, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = CurrentToken;
        if (token is null || !LanCheckoutPreparationValidation.IsValid(command)) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            receiptOnly ? "api/v1/payments/session/prepare/receipt" : "api/v1/payments/session/prepare")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token); // 401 only; 403 keeps the bearer and the caller's durable intent.
        if (receiptOnly ? response.StatusCode != HttpStatusCode.OK
            : response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.BadRequest or HttpStatusCode.NotFound
                or HttpStatusCode.Conflict)) return null; // 401/403/501/503/other: unresolved.
        var result = await ReadBoundedJsonOrNullAsync<LanCheckoutPreparationResult>(response.Content, cancellationToken).ConfigureAwait(false);
        // An old actor's late reply is not current evidence.
        if (result is null || CurrentToken != token) return null;
        if (response.StatusCode == HttpStatusCode.OK)
            return IsValidPreparation(result, command, receiptOnly) ? result : null;
        var acceptable = response.StatusCode switch
        {
            HttpStatusCode.BadRequest => result.Outcome == LanCheckoutPreparationOutcome.Invalid,
            HttpStatusCode.NotFound => result.Outcome == LanCheckoutPreparationOutcome.Missing,
            _ => result.Outcome is LanCheckoutPreparationOutcome.Conflict or LanCheckoutPreparationOutcome.ChangedIntent
        };
        return acceptable && result.BillId is null && result.OrderCode is null && result.BillRevision is null &&
            result.TableId is null && result.TableRevision is null && result.Session is null && result.Capabilities is null
            ? result : null;
    }

    private async Task<LanCashPaymentResult?> SendSettlementAsync(LanSettlePreparedCheckoutCommand command,
        bool receiptOnly, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var token = CurrentToken;
        if (token is null || LanPreparedSettlementValidation.Normalize(command) is null) return null;
        using var request = new HttpRequestMessage(HttpMethod.Post,
            receiptOnly ? "api/v1/payments/session/settle/receipt" : "api/v1/payments/session/settle")
        { Content = JsonContent.Create(command) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await SendOrNullAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response is null) return null;
        ClearTokenOnUnauthorized(response, token);
        if (receiptOnly ? response.StatusCode != HttpStatusCode.OK
            : response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.BadRequest or HttpStatusCode.NotFound
                or HttpStatusCode.Conflict)) return null;
        var result = await ReadBoundedJsonOrNullAsync<LanCashPaymentResult>(response.Content, cancellationToken).ConfigureAwait(false);
        if (result is null || CurrentToken != token) return null;
        if (response.StatusCode == HttpStatusCode.OK)
            return IsValidSettlement(result, command, receiptOnly) ? result : null;
        var acceptable = response.StatusCode switch
        {
            HttpStatusCode.BadRequest => result.Outcome == LanCashPaymentOutcome.Invalid,
            HttpStatusCode.NotFound => result.Outcome == LanCashPaymentOutcome.Missing,
            _ => result.Outcome is LanCashPaymentOutcome.Conflict or LanCashPaymentOutcome.ChangedIntent
        };
        return acceptable && result.OrderCode is null && result.PaymentSessionId is null && result.BillId is null &&
            result.BillRevision is null && result.TableId is null && result.TableRevision is null && result.Total is null &&
            result.Tendered is null && result.Change is null && result.PaidAt is null ? result : null;
    }

    private static bool IsValidPreparation(LanCheckoutPreparationResult result, LanPrepareCheckoutCommand command, bool receiptOnly) =>
        (receiptOnly ? result.Outcome == LanCheckoutPreparationOutcome.Replayed
            : result.Outcome is LanCheckoutPreparationOutcome.Applied or LanCheckoutPreparationOutcome.Replayed) &&
        result.BillId == command.BillId && result.BillRevision == command.ExpectedBillRevision + 1 &&
        IsToken(result.OrderCode, 128) && result.TableId == command.ExpectedTableId &&
        (result.TableId is null ? result.TableRevision is null : IsToken(result.TableRevision, 128)) &&
        result.Session is { Version: >= 1 and < int.MaxValue, Status: PaymentSessionStatus.AwaitingPayment } session &&
        Guid.TryParseExact(session.Id, "N", out var sessionId) && sessionId != Guid.Empty &&
        session.Total is > 0m and <= MaxCheckoutAmount && decimal.Truncate(session.Total) == session.Total &&
        session.Paid == 0m && session.Remaining == session.Total &&
        result.Capabilities is { } capabilities && Enum.IsDefined(capabilities.CardMode);

    private static bool IsValidSettlement(LanCashPaymentResult result, LanSettlePreparedCheckoutCommand command, bool receiptOnly) =>
        (receiptOnly ? result.Outcome == LanCashPaymentOutcome.Replayed
            : result.Outcome is LanCashPaymentOutcome.Applied or LanCashPaymentOutcome.Replayed) &&
        result.BillId == command.BillId && result.BillRevision > command.ExpectedBillRevision &&
        result.PaymentSessionId == command.SessionId && IsToken(result.OrderCode, 128) &&
        result.Total is > 0m and <= MaxCheckoutAmount && decimal.Truncate(result.Total.Value) == result.Total &&
        (result.Tendered is null || result.Tendered is >= 0m and <= MaxCheckoutAmount) &&
        (result.Change is null || result.Change is >= 0m and <= MaxCheckoutAmount) &&
        result.PaidAt is not null &&
        (result.TableId is null ? result.TableRevision is null : IsToken(result.TableId, 128) && IsToken(result.TableRevision, 128));

    private static bool IsToken(string? value, int maximum) => !string.IsNullOrWhiteSpace(value) &&
        value.Length <= maximum && !value.Any(char.IsControl);

    /// <summary>Headers first, then a hard byte ceiling: an oversized/endless body is a transport fault, never data.</summary>
    private static async Task<T?> ReadBoundedJsonOrNullAsync<T>(HttpContent content, CancellationToken cancellationToken)
    {
        try
        {
            if (content.Headers.ContentLength > MaxCheckoutSessionResponseBytes) return default;
            await content.LoadIntoBufferAsync(MaxCheckoutSessionResponseBytes, cancellationToken).ConfigureAwait(false);
            return await content.ReadFromJsonAsync<T>(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error) when (IsTransportOrBodyError(error, cancellationToken)) { return default; }
    }
}
