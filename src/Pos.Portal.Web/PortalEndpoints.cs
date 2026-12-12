using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;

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
        app.MapPost("/account/email-link", EmailLinkAsync).RequireRateLimiting("account-write");
        app.MapPost("/account/confirm-link", VerifyLinkAsync).RequireRateLimiting("account-write");
        app.MapPost("/account/logout", LogoutAsync);
        app.MapPost("/account/subscribe", SubscribeAsync).RequireRateLimiting("account-write");
        app.MapGet("/account/license/{reference}", DownloadSubscriptionAsync);
        app.MapPost("/api/releases/upload", UploadReleaseAsync).DisableAntiforgery();
        app.MapGet("/releases/latest.json", GetLatestReleasesAsync);
        app.MapGet("/releases/download/{platform}/{role}", DownloadReleaseAsync);
        app.MapGet("/releases/qr/{platform}/{role}.svg", GetReleaseQrSvgAsync);
    }

    static async Task<bool> ValidFormAsync(HttpContext context, IAntiforgery antiforgery) =>
        context.Request.HasFormContentType && await antiforgery.IsRequestValidAsync(context);

    static IResult RedirectAccount(string result, string? planCode = null)
    {
        var plan = PortalPlanCatalog.Find(planCode)?.Code;
        return Results.Redirect($"/account?status={Uri.EscapeDataString(result)}"
            + (plan is null ? "" : $"&plan={Uri.EscapeDataString(plan)}"));
    }

    static async Task<IResult> EmailLinkAsync(HttpContext context, IAntiforgery antiforgery,
        PortalOptions options, PortalAccountStore accounts, IPortalVerificationMail mail)
    {
        if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest();
        if (!options.CanEmail) return RedirectAccount("unavailable");
        var form = await context.Request.ReadFormAsync();
        var plan = form["plan"].ToString();
        // When new sales are off, existing owners can still retrieve their already-issued licences.
        var link = await accounts.RequestMagicLinkAsync(form["email"].ToString(), options.SubscriptionPilotEnabled);
        if (link is { } requested)
        {
            try { await mail.SendAsync(requested.Account.Email, requested.Account.Id, requested.Token, plan); }
            catch (Exception exception) when (exception is System.Net.Mail.SmtpException or IOException or InvalidOperationException)
            {
                // Generic response prevents account enumeration; retry after cooldown or contact support.
            }
        }
        return RedirectAccount("check-email", plan);
    }

    static async Task<IResult> VerifyLinkAsync(HttpContext context, IAntiforgery antiforgery,
        PortalAccountStore accounts)
    {
        if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest();
        var form = await context.Request.ReadFormAsync();
        var account = await accounts.ConsumeMagicLinkAsync(form["id"].ToString(), form["token"].ToString());
        if (account is null) return RedirectAccount("invalid-link", form["plan"].ToString());
        await context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, account.Id)],
                CookieAuthenticationDefaults.AuthenticationScheme)));
        return RedirectAccount("signed-in", form["plan"].ToString());
    }

    static async Task<IResult> LogoutAsync(HttpContext context, IAntiforgery antiforgery)
    {
        if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest();
        await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectAccount("signed-out");
    }

    static async Task<PortalAccount?> CurrentAccountAsync(HttpContext context, PortalAccountStore accounts) =>
        context.User.Identity?.IsAuthenticated == true
            ? await accounts.FindVerifiedAsync(context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "") : null;

    static async Task<IResult> SubscribeAsync(HttpContext context, IAntiforgery antiforgery,
        PortalAccountStore accounts, PortalCheckoutService checkout, PortalOptions options)
    {
        if (!options.SubscriptionPilotEnabled) return Results.NotFound();
        if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest();
        var account = await CurrentAccountAsync(context, accounts);
        if (account is null) return Results.Unauthorized();
        var form = await context.Request.ReadFormAsync();
        try
        {
            var purchase = await checkout.PrepareSubscriptionAsync(accounts, account.Id,
                form["plan"].ToString(), form["period"].ToString(), form["organization"].ToString(),
                string.IsNullOrWhiteSpace(form["subscription"].ToString()) ? null : form["subscription"].ToString());
            return RedirectAccount(purchase.Warning is null ? "order-created" : "payment-unavailable");
        }
        catch (InvalidOperationException) { return RedirectAccount("invalid-order"); }
    }

    static async Task<IResult> DownloadSubscriptionAsync(string reference, HttpContext context,
        PortalAccountStore accounts, PortalCheckoutService checkout)
    {
        var account = await CurrentAccountAsync(context, accounts);
        if (account is null) return Results.Unauthorized();
        var (content, _) = await checkout.GetSubscriptionLicenseAsync(account.Id, reference);
        return content is null ? Results.NotFound() : Results.File(Encoding.UTF8.GetBytes(content),
            "application/json", $"lic-{reference}.bblicense");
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
        catch (InvalidOperationException exception)
        {
            logger.LogError("Payment requires operator investigation: {Reason}", exception.Message);
            return Results.Json(new { success = false, error = "payment requires investigation" },
                statusCode: StatusCodes.Status409Conflict);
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

    static async Task<IResult> UploadReleaseAsync(
        HttpContext context,
        PortalOptions options,
        PortalReleaseStore releases,
        ILogger<PortalReleaseStore> logger)
    {
        if (!IsValidAdminRequest(context, options))
        {
            return Results.Json(new { success = false, error = "Unauthorized" }, statusCode: StatusCodes.Status401Unauthorized);
        }

        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit)
        {
            bodyLimit.MaxRequestBodySize = PortalReleaseStore.MaxPackageBytes;
        }

        if (!context.Request.HasFormContentType)
        {
            return Results.BadRequest(new { success = false, error = "Expected multipart/form-data." });
        }

        var form = await context.Request.ReadFormAsync(context.RequestAborted);
        var file = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
        if (file is null || file.Length == 0)
        {
            return Results.BadRequest(new { success = false, error = "Thiếu file cài đặt." });
        }

        if (!int.TryParse(form["build"].ToString(), out var build))
        {
            return Results.BadRequest(new { success = false, error = "Số build không hợp lệ." });
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var entry = await releases.SaveUploadAsync(
                form["platform"].ToString(),
                form["role"].ToString(),
                form["version"].ToString(),
                build,
                form["releaseNotes"].ToString(),
                file.FileName,
                stream,
                form["kind"].ToString(),
                context.RequestAborted);

            logger.LogInformation("Published {Platform}/{Role} release {Version}.{Build} ({FileName})",
                entry.Platform, entry.Role, entry.Version, entry.Build, file.FileName);

            return Results.Ok(new
            {
                success = true,
                release = ToPublicReleaseDto(entry, context, options)
            });
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new { success = false, error = ex.Message });
        }
    }

    static async Task<IResult> GetLatestReleasesAsync(
        HttpContext context,
        PortalOptions options,
        PortalReleaseStore releases)
    {
        var items = await releases.ListAsync(context.RequestAborted);
        return Results.Ok(new
        {
            generatedAtUtc = DateTimeOffset.UtcNow,
            releases = items.Select(item => ToPublicReleaseDto(item, context, options)).ToArray()
        });
    }

    static async Task<IResult> DownloadReleaseAsync(
        string platform,
        string role,
        string? kind,
        PortalReleaseStore releases,
        HttpContext context)
    {
        var artifact = await releases.ResolveDownloadAsync(platform, role, kind, context.RequestAborted);
        if (artifact is null)
        {
            return Results.NotFound(new { success = false, error = "Chưa có bản cài đặt cho nền tảng và vai trò này." });
        }

        context.Response.Headers["X-Release-Version"] = artifact.Entry.Version;
        context.Response.Headers["X-Release-Build"] = artifact.Entry.Build.ToString();
        context.Response.Headers["X-Release-Sha256"] = artifact.Sha256;
        context.Response.Headers["Cache-Control"] = "public, max-age=60";

        return Results.File(
            artifact.FilePath,
            artifact.ContentType,
            artifact.FileName,
            lastModified: artifact.Entry.PublishedAtUtc,
            enableRangeProcessing: true);
    }

    static async Task<IResult> GetReleaseQrSvgAsync(
        string platform,
        string role,
        HttpContext context,
        PortalOptions options,
        PortalReleaseStore releases)
    {
        var artifact = await releases.ResolveDownloadAsync(platform, role, "installer", context.RequestAborted);
        if (artifact is null)
        {
            return Results.NotFound();
        }

        var url = ResolvePublicUrl(context, options, $"/releases/download/{artifact.Entry.Platform}/{artifact.Entry.Role}");
        var svg = PortalQrCode.RenderSvg(url, $"Mã QR tải ORKOI {artifact.Entry.Platform} {PortalReleaseStore.RoleDisplayName(artifact.Entry.Role)}");
        context.Response.Headers["Cache-Control"] = "public, max-age=300";
        return Results.Content(svg, "image/svg+xml; charset=utf-8");
    }

    internal static string ResolvePublicUrl(HttpContext context, PortalOptions options, string path)
    {
        if (!string.IsNullOrWhiteSpace(options.PublicBaseUrl))
        {
            return options.AbsoluteUrl(path);
        }

        var host = context.Request.Host.HasValue ? context.Request.Host.Value : "localhost";
        var scheme = string.IsNullOrWhiteSpace(context.Request.Scheme) ? "https" : context.Request.Scheme;
        return $"{scheme}://{host}/{path.TrimStart('/')}";
    }

    private static object ToPublicReleaseDto(PortalReleaseEntry entry, HttpContext context, PortalOptions options)
    {
        var hasInstaller = !string.IsNullOrWhiteSpace(entry.InstallerFileName);
        var hasUpdate = !string.IsNullOrWhiteSpace(entry.UpdateFileName);
        var downloadPath = $"/releases/download/{entry.Platform}/{entry.Role}";
        var updatePath = hasUpdate
            ? $"/releases/download/{entry.Platform}/{entry.Role}?kind=update"
            : downloadPath;

        return new
        {
            platform = entry.Platform,
            role = entry.Role,
            roleLabel = PortalReleaseStore.RoleDisplayName(entry.Role),
            version = entry.Version,
            build = entry.Build,
            releaseNotes = entry.ReleaseNotes,
            publishedAtUtc = entry.PublishedAtUtc,
            downloadUrl = ResolvePublicUrl(context, options, downloadPath),
            downloadFileName = hasInstaller ? entry.InstallerFileName : entry.UpdateFileName,
            downloadSizeBytes = hasInstaller ? entry.InstallerSizeBytes : entry.UpdateSizeBytes,
            downloadSha256 = hasInstaller ? entry.InstallerSha256 : entry.UpdateSha256,
            updateUrl = ResolvePublicUrl(context, options, updatePath),
            updateFileName = hasUpdate ? entry.UpdateFileName : entry.InstallerFileName,
            updateSizeBytes = hasUpdate ? entry.UpdateSizeBytes : entry.InstallerSizeBytes,
            updateSha256 = hasUpdate ? entry.UpdateSha256 : entry.InstallerSha256,
            qrUrl = ResolvePublicUrl(context, options, $"/releases/qr/{entry.Platform}/{entry.Role}.svg")
        };
    }

    private static bool IsValidAdminRequest(HttpContext context, PortalOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.AdminToken))
        {
            return false;
        }

        var provided = context.Request.Headers["X-Admin-Token"].ToString();
        if (string.IsNullOrWhiteSpace(provided))
        {
            var auth = context.Request.Headers.Authorization.ToString();
            const string prefix = "Bearer ";
            if (auth.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                provided = auth[prefix.Length..].Trim();
            }
        }

        if (string.IsNullOrWhiteSpace(provided))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(options.AdminToken),
            Encoding.UTF8.GetBytes(provided.Trim()));
    }
}
