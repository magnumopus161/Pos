using System.Text;

namespace Pos.Portal.Web;

/// <summary>
/// Machine-facing endpoints. Everything the browser does goes through the rendered pages instead; these two
/// only exist because a payment provider cannot post a Blazor form and a licence is a file download.
/// </summary>
public static class PortalEndpoints
{
    public static void MapPortalEndpoints(this WebApplication app)
    {
        app.MapPost("/api/payments/payos/webhook", HandlePayOsWebhookAsync);
        app.MapGet("/license/{reference}", DownloadLicenseAsync);
    }

    /// <summary>
    /// PayOS notification endpoint. Anonymous by design: the signature is the authentication, and the
    /// handler only ever moves an order forward once, matching the amount against the published price.
    /// Always answers 2xx for handled notifications so the provider stops retrying.
    /// </summary>
    static async Task<IResult> HandlePayOsWebhookAsync(
        HttpContext context,
        PortalCheckoutService checkout,
        ILogger<PortalCheckoutService> logger,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(checkout.Gateway.Name, PortalOptions.PayOsProvider, StringComparison.OrdinalIgnoreCase))
            return Results.NotFound(new { success = false, error = "payment provider disabled" });

        string body;
        using (var reader = new StreamReader(context.Request.Body, Encoding.UTF8))
            body = await reader.ReadToEndAsync(cancellationToken);

        PortalPaymentOutcome outcome;
        string? reference;
        try
        {
            (outcome, reference) = await checkout.HandleNotificationAsync(body, cancellationToken);
        }
        catch (InvalidDataException exception)
        {
            logger.LogWarning("Rejected payment notification: {Reason}", exception.Message);
            return Results.Json(new { success = false, error = exception.Message }, statusCode: StatusCodes.Status401Unauthorized);
        }

        switch (outcome)
        {
            case PortalPaymentOutcome.UnknownOrder:
                logger.LogWarning("Payment notification for unknown order code.");
                return Results.NotFound(new { success = false, error = "unknown order" });
            case PortalPaymentOutcome.AmountMismatch:
                logger.LogError("Payment amount mismatch on order {Reference}; flagged for the operator.", reference);
                break;
            case PortalPaymentOutcome.LicenseIssued:
                logger.LogInformation("Payment confirmed and licence issued for order {Reference}.", reference);
                break;
            case PortalPaymentOutcome.AlreadyPaid:
                logger.LogInformation("Duplicate payment notification ignored for order {Reference}.", reference);
                break;
            default:
                logger.LogWarning("Payment notification not successful for order {Reference}.", reference);
                break;
        }

        return Results.Ok(new { success = true });
    }

    /// <summary>
    /// Serves the signed .bblicense file. The order reference alone is never enough: the download token
    /// issued with the order is required, and the order must be paid.
    /// </summary>
    static async Task<IResult> DownloadLicenseAsync(
        string reference,
        string? token,
        PortalCheckoutService checkout)
    {
        var (license, error) = await checkout.GetLicenseAsync(reference, token);
        if (license is null)
        {
            var status = error is null or "Link tải license không hợp lệ." or "Không tìm thấy đơn hàng."
                ? StatusCodes.Status404NotFound
                : StatusCodes.Status409Conflict;
            return Results.Json(new { success = false, error }, statusCode: status);
        }

        var bytes = Encoding.UTF8.GetBytes(license.Content);
        return Results.File(bytes, "application/json", license.FileName);
    }
}
