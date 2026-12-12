using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http.Features;
using Pos.Portal.Web;

namespace Pos.Portal.Web;

/// <summary>
/// Plain-HTML page routes. Each handler builds a small model and lets <see cref="PortalHtml"/> fill the
/// static markup, so the site needs no Razor, no component library and no client framework.
/// </summary>
public static class PortalPages
{
    private static readonly Dictionary<string, object?> NoModel = new(StringComparer.Ordinal);

    public static void MapPortalPages(this WebApplication app)
    {
        var html = app.Services.GetRequiredService<PortalHtml>();

        app.MapGet("/", (HttpContext context, PortalOptions options) =>
            Home(html, context, options));

        app.MapGet("/pricing", (HttpContext context, PortalOptions options, PortalSubscriptionPriceSchedule prices,
            PortalImplementationPriceSchedule implementation) =>
            Pricing(html, context, options, prices, implementation, context.Request.Query["period"]));

        app.MapGet("/download", async (HttpContext context, PortalReleaseStore releases, PortalOptions options) =>
            await DownloadAsync(html, context, releases, options));
        app.MapGet("/guides/install", (HttpContext context) => Simple(html, context, "Hướng dẫn cài đặt ORKOI", "install"));
        app.MapGet("/contact", (HttpContext context) => Simple(html, context, "Hỗ trợ · ORKOI", "contact"));
        app.MapGet("/error", (HttpContext context) => Simple(html, context, "Không thể hoàn tất · ORKOI", "error"));

        app.MapGet("/design-options", (HttpContext context) =>
        {
            var cards = new StringBuilder();
            foreach (var design in PortalDesignCatalog.All)
            {
                cards.Append("<div class=\"ui-card\">")
                     .Append("<div class=\"ui-card-header\"><div class=\"ui-card-title\">")
                     .Append(PortalHtml.Escape(design.Name))
                     .Append("</div><div class=\"ui-card-description\">")
                     .Append(PortalHtml.Escape(design.Style))
                     .Append("</div></div><div class=\"ui-card-footer\"><a class=\"ui-btn ui-btn-outline ui-btn-sm\" href=\"/concept/")
                     .Append(PortalHtml.Escape(design.Slug)).Append("\">Xem mẫu</a></div></div>");
            }

            var body = html.Render("design-options", new Dictionary<string, object?>
            {
                ["designs"] = cards.ToString()
            });
            return Results.Content(html.Page("Bộ sưu tập mẫu — ORKOI", body, NoModel), "text/html; charset=utf-8");
        });

        app.MapGet("/concept/{variant}", (HttpContext context, string variant) =>
        {
            var design = PortalDesignCatalog.All.FirstOrDefault(item =>
                string.Equals(item.Slug, variant, StringComparison.OrdinalIgnoreCase));
            var body = html.Render("concept", new Dictionary<string, object?>
            {
                ["found"] = design is not null,
                ["designName"] = design?.Name ?? "Không tìm thấy mẫu",
                ["designStyle"] = design?.Style ?? string.Empty,
                ["headline"] = design?.Headline ?? string.Empty,
                ["accent"] = design?.Accent ?? string.Empty,
                ["description"] = "Gọi món, thanh toán và xem lịch sử trên máy Windows của quán."
            });
            var title = design is null ? "Không tìm thấy mẫu — ORKOI" : design.Name + " — ORKOI";
            return Results.Content(html.Page(title, body, NoModel), "text/html; charset=utf-8");
        });

        app.MapGet("/account", async (HttpContext context, PortalHtml pages, PortalAccountStore accounts,
            PortalOrderStore orders, PortalOptions options, PortalSubscriptionPriceSchedule prices,
            IAntiforgery antiforgery) =>
        {
            var planCode = context.Request.Query["plan"].ToString();
            var plan = PortalPlanCatalog.Find(planCode);
            var status = context.Request.Query["status"].ToString();
            var account = await CurrentAccountAsync(context, accounts);
            var accountOrders = account is null ? [] : await orders.ListAccountOrdersAsync(account.Id);

            var model = new Dictionary<string, object?>
            {
                ["antiforgery"] = PortalHtml.AntiforgeryField(context, antiforgery),
                ["statusMessage"] = StatusMessage(status),
                ["pilotOff"] = !options.SubscriptionPilotEnabled,
                ["noEmail"] = !options.CanEmail,
                ["hasPlan"] = plan is not null,
                ["planCode"] = plan?.Code ?? string.Empty,
                ["planName"] = plan is null ? string.Empty : PortalSubscriptionBrand.PlanName(plan.Code),
                ["planPrice"] = plan is null ? string.Empty : PortalCopy.FormatVnd(prices.ForPlan(plan.Code).Monthly),
                ["signedOut"] = account is null,
                ["signedIn"] = account is not null,
                ["accountEmail"] = account?.Email ?? string.Empty,
                ["noOrders"] = accountOrders.Count == 0,
                ["planOptions"] = PlanOptions(planCode, prices),
                ["orders"] = OrderCards(accountOrders, context, antiforgery, options)
            };

            var body = pages.Render("account", model);
            return Results.Content(pages.Page("Tài khoản và thuê bao · ORKOI", body, NoModel), "text/html; charset=utf-8");
        });

        app.MapGet("/account/verify", (HttpContext context, PortalHtml pages, IAntiforgery antiforgery) =>
        {
            var id = context.Request.Query["id"].ToString();
            var token = context.Request.Query["token"].ToString();
            var plan = context.Request.Query["plan"].ToString();
            var model = new Dictionary<string, object?>
            {
                ["antiforgery"] = PortalHtml.AntiforgeryField(context, antiforgery),
                ["missing"] = string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(token),
                ["id"] = id,
                ["token"] = token,
                ["planCode"] = PortalPlanCatalog.Find(plan)?.Code ?? string.Empty
            };
            var body = pages.Render("verify", model);
            return Results.Content(pages.Page("Xác nhận email · ORKOI", body, NoModel), "text/html; charset=utf-8");
        });

        app.MapGet("/don-hang/{reference?}", (HttpContext context, string? reference, PortalHtml pages,
            IAntiforgery antiforgery) =>
        {
            var body = pages.Render("order-lookup", LookupModel(context, antiforgery, reference, null, null, null));
            return Results.Content(pages.Page("Tra cứu đơn và tải license · ORKOI", body, NoModel), "text/html; charset=utf-8");
        });

        app.MapPost("/don-hang", async (HttpContext context, PortalHtml pages, PortalCheckoutService checkout,
            IAntiforgery antiforgery) =>
        {
            if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync();
            var reference = PortalOrderStore.NormalizeReference(form["reference"].ToString());
            var phone = form["phone"].ToString();

            if (reference.Length < 4)
            {
                var invalid = pages.Render("order-lookup",
                    LookupModel(context, antiforgery, reference, phone, null, "reference"));
                return Results.Content(pages.Page("Tra cứu đơn và tải license · ORKOI", invalid, NoModel),
                    "text/html; charset=utf-8");
            }

            var order = await checkout.FindForLookupAsync(reference, phone);
            if (order is null)
            {
                const string notFound =
                    "Không tìm thấy đơn khớp mã đơn và số điện thoại. Kiểm tra lại mã đơn trong tin nhắn xác nhận hoặc liên hệ hỗ trợ.";
                var failed = pages.Render("order-lookup",
                    LookupModel(context, antiforgery, reference, phone, notFound, "phone"));
                return Results.Content(pages.Page("Tra cứu đơn và tải license · ORKOI", failed, NoModel),
                    "text/html; charset=utf-8");
            }

            var found = pages.Render("order-lookup",
                LookupModel(context, antiforgery, reference, phone, null, null, order));
            return Results.Content(pages.Page("Tra cứu đơn và tải license · ORKOI", found, NoModel),
                "text/html; charset=utf-8");
        });

        app.MapGet("/admin", async (HttpContext context, PortalHtml pages, IAntiforgery antiforgery,
            PortalReleaseStore releases) =>
        {
            var body = pages.Render("admin", AdminModel(context, antiforgery, null, null,
                releases: await releases.ListAsync(context.RequestAborted)));
            return Results.Content(pages.Page("Quản trị đơn license · ORKOI", body, NoModel), "text/html; charset=utf-8");
        });

        app.MapPost("/admin", async (HttpContext context, PortalHtml pages, PortalCheckoutService checkout,
            PortalOptions options, PortalLicenseSigner signer, PortalReleaseStore releases, IAntiforgery antiforgery) =>
        {
            if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync();
            var token = form["token"].ToString();
            var action = form["action"].ToString();

            if (!Authorized(options, token))
            {
                var denied = pages.Render("admin", AdminModel(context, antiforgery, null, null, authError: true));
                return Results.Content(pages.Page("Quản trị đơn license · ORKOI", denied, NoModel),
                    "text/html; charset=utf-8");
            }

            string? message = null;
            if (action.StartsWith("confirm:", StringComparison.Ordinal))
            {
                var reference = action["confirm:".Length..];
                var confirmed = await checkout.ConfirmPaymentAsync(reference, form["note"].ToString());
                message = confirmed is null
                    ? $"Không tìm thấy đơn {reference}."
                    : confirmed.IsPaid
                        ? $"Đơn {confirmed.Reference} đã được xác nhận và license đã phát hành."
                        : $"Đơn {confirmed.Reference} chưa thể xác nhận (trạng thái {OrderStatusLabel(confirmed)}).";
            }

            var model = AdminModel(context, antiforgery, options, signer, authorized: true, token: token, message: message,
                orders: await checkout.ListRecentAsync(), releases: await releases.ListAsync(context.RequestAborted));
            var body = pages.Render("admin", model);
            return Results.Content(pages.Page("Quản trị đơn license · ORKOI", body, NoModel), "text/html; charset=utf-8");
        });

        app.MapPost("/admin/upload-release", async (HttpContext context, PortalHtml pages, PortalCheckoutService checkout,
            PortalOptions options, PortalLicenseSigner signer, PortalReleaseStore releases, IAntiforgery antiforgery) =>
        {
            if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodyLimit)
            {
                bodyLimit.MaxRequestBodySize = PortalReleaseStore.MaxPackageBytes;
            }
            if (!await ValidFormAsync(context, antiforgery)) return Results.BadRequest();
            var form = await context.Request.ReadFormAsync();
            var token = form["token"].ToString();

            if (!Authorized(options, token))
            {
                var denied = pages.Render("admin", AdminModel(context, antiforgery, null, null, authError: true));
                return Results.Content(pages.Page("Quản trị đơn license · ORKOI", denied, NoModel),
                    "text/html; charset=utf-8");
            }

            string? releaseMessage = null;
            string? releaseError = null;
            try
            {
                var file = form.Files.GetFile("file");
                if (file is null || file.Length == 0)
                {
                    throw new InvalidOperationException("Vui lòng chọn file cài đặt (.exe, .zip hoặc .apk).");
                }
                if (!int.TryParse(form["build"].ToString(), out var build))
                {
                    throw new InvalidOperationException("Số build phải là số nguyên dương.");
                }

                await using var stream = file.OpenReadStream();
                var saved = await releases.SaveUploadAsync(
                    form["platform"].ToString(),
                    form["role"].ToString(),
                    form["version"].ToString(),
                    build,
                    form["releaseNotes"].ToString(),
                    file.FileName,
                    stream,
                    cancellationToken: context.RequestAborted);
                releaseMessage = $"Đã phát hành {saved.Platform} ({PortalReleaseStore.RoleDisplayName(saved.Role)}) phiên bản {saved.Version}.{saved.Build}.";
            }
            catch (InvalidOperationException ex)
            {
                releaseError = ex.Message;
            }

            var model = AdminModel(context, antiforgery, options, signer, authorized: true, token: token,
                orders: await checkout.ListRecentAsync(), releases: await releases.ListAsync(context.RequestAborted),
                releaseMessage: releaseMessage, releaseError: releaseError);
            var body = pages.Render("admin", model);
            return Results.Content(pages.Page("Quản trị đơn license · ORKOI", body, NoModel), "text/html; charset=utf-8");
        });
    }

    private static IResult Home(PortalHtml pages, HttpContext context, PortalOptions options)
    {
        var body = pages.Render("home", new Dictionary<string, object?>
        {
            ["pilotOff"] = !options.SubscriptionPilotEnabled
        });
        return Results.Content(pages.Page("ORKOI — Thu ngân cho Windows", body, NoModel), "text/html; charset=utf-8");
    }

    private static IResult Pricing(PortalHtml pages, HttpContext context, PortalOptions options,
        PortalSubscriptionPriceSchedule prices, PortalImplementationPriceSchedule implementation, string? periodRequest)
    {
        var period = string.Equals(periodRequest, "yearly", StringComparison.OrdinalIgnoreCase) ? "yearly" : "monthly";
        var planCards = new StringBuilder();
        foreach (var plan in PortalPlanCatalog.All)
        {
            var rate = prices.ForPlan(plan.Code);
            var amount = period == "yearly" ? rate.Yearly : rate.Monthly;
            planCards.Append("<div class=\"ui-card portal-plan-card\">")
                     .Append("<div class=\"ui-card-header\"><h3 class=\"ui-card-title\">")
                     .Append(PortalHtml.Escape(PortalSubscriptionBrand.PlanName(plan.Code)))
                     .Append("</h3><div class=\"ui-card-description\">")
                     .Append(period == "yearly" ? "Thanh toán theo năm" : "Thanh toán theo tháng")
                     .Append("</div></div><div class=\"portal-price\">")
                     .Append(PortalHtml.Escape(PortalCopy.FormatVnd(amount)))
                     .Append("</div><div class=\"ui-card-body\"><ul class=\"portal-list\">");
            // A subscription is entitled by SubscriptionPlanModules, not by the perpetual plan line: the
            // card must list what the buyer actually receives.
            foreach (var module in SubscriptionPlanModules.ForCode(plan.Code))
            {
                planCards.Append("<li>").Append(PortalHtml.Escape(SubscriptionFeatureLabels.All
                    .FirstOrDefault(feature => feature.Code == module).Label ?? PortalCopy.ModuleLabel(module))).Append("</li>");
            }

            planCards.Append("</ul></div><div class=\"ui-card-footer\"><a class=\"ui-btn ui-btn-outline ui-btn-sm\" href=\"/account?plan=")
                     .Append(PortalHtml.Escape(plan.Code)).Append("\">Chọn gói</a></div></div>");
        }

        var packageCards = new StringBuilder();
        foreach (var package in implementation.Packages)
        {
            packageCards.Append("<div class=\"ui-card portal-plan-card\"><div class=\"ui-card-header\"><h3 class=\"ui-card-title\">")
                          .Append(PortalHtml.Escape(package.Name))
                          .Append("</h3><div class=\"ui-card-description\">")
                          .Append(PortalHtml.Escape(package.Summary))
                          .Append("</div></div><div class=\"portal-price\">")
                          .Append(PortalHtml.Escape(PortalCopy.FormatVnd(package.PriceVnd)))
                          .Append("</div></div>");
        }

        var body = pages.Render("pricing", new Dictionary<string, object?>
        {
            ["pilotOff"] = !options.SubscriptionPilotEnabled,
            ["plans"] = planCards.ToString(),
            ["packages"] = packageCards.ToString(),
            ["monthlyBtnClass"] = period == "yearly" ? "ui-btn-ghost" : string.Empty,
            ["yearlyBtnClass"] = period == "yearly" ? string.Empty : "ui-btn-ghost",
            ["monthlyCurrent"] = period == "yearly" ? string.Empty : "aria-current=\"page\"",
            ["yearlyCurrent"] = period == "yearly" ? "aria-current=\"page\"" : string.Empty
        });
        return Results.Content(pages.Page("Bảng giá · ORKOI", body, NoModel), "text/html; charset=utf-8");
    }

    private static async Task<IResult> DownloadAsync(
        PortalHtml pages,
        HttpContext context,
        PortalReleaseStore releases,
        PortalOptions options)
    {
        var items = await releases.ListAsync(context.RequestAborted);
        var windows = items.Where(item => item.Platform == "windows").ToArray();
        var android = items.Where(item => item.Platform == "android").ToArray();
        var latestVersion = items.OrderByDescending(i => i.PublishedAtUtc).FirstOrDefault();

        var body = pages.Render("download", new Dictionary<string, object?>
        {
            ["hasAnyRelease"] = items.Count > 0,
            ["hasWindows"] = windows.Length > 0,
            ["hasAndroid"] = android.Length > 0,
            ["latestSummary"] = latestVersion is null
                ? string.Empty
                : $"Phiên bản mới nhất: {latestVersion.Version} (build {latestVersion.Build}) · cập nhật {Local(latestVersion.PublishedAtUtc)}",
            ["windowsCards"] = BuildReleaseCards(windows, context, options, includeQr: false),
            ["androidCards"] = BuildReleaseCards(android, context, options, includeQr: true)
        });
        return Results.Content(pages.Page("Tải và cài ORKOI", body, NoModel), "text/html; charset=utf-8");
    }

    private static string BuildReleaseCards(
        IReadOnlyList<PortalReleaseEntry> items,
        HttpContext context,
        PortalOptions options,
        bool includeQr)
    {
        if (items.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        foreach (var entry in items)
        {
            var primaryFile = entry.InstallerFileName ?? entry.UpdateFileName ?? string.Empty;
            var primarySize = entry.InstallerFileName is not null ? entry.InstallerSizeBytes : entry.UpdateSizeBytes;
            var primarySha = entry.InstallerFileName is not null ? entry.InstallerSha256 : entry.UpdateSha256;
            var downloadPath = $"/releases/download/{entry.Platform}/{entry.Role}";
            var absoluteUrl = PortalEndpoints.ResolvePublicUrl(context, options, downloadPath);
            var primaryLabel = entry.Platform == "windows"
                ? (primaryFile.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? "Cài đặt Windows (.exe)" : "Tải bản Windows")
                : "Tải về & cài đặt (.apk)";
            var isPrimaryRole = (entry.Platform == "windows" && entry.Role == "local")
                || (entry.Platform == "android" && entry.Role == "lan-client");
            var platformChip = entry.Platform == "windows" ? "WIN" : "APK";

            builder.Append("<div class=\"ui-card portal-release-card\">")
                   .Append("<div class=\"ui-card-header\">")
                   .Append("<div class=\"portal-row\">")
                   .Append("<span class=\"portal-platform-chip\" aria-hidden=\"true\">").Append(platformChip).Append("</span>")
                   .Append("<h3 class=\"ui-card-title\">").Append(PortalHtml.Escape(PortalReleaseStore.RoleDisplayName(entry.Role))).Append("</h3>")
                   .Append("<span class=\"ui-badge").Append(isPrimaryRole ? " ui-badge-default" : string.Empty).Append(" portal-mono\">v")
                   .Append(PortalHtml.Escape(entry.Version)).Append(" · build ").Append(entry.Build).Append("</span>")
                   .Append("</div>")
                   .Append("<div class=\"ui-card-description\">")
                   .Append(PortalHtml.Escape(PortalReleaseStore.RoleDescription(entry.Platform, entry.Role)))
                   .Append("</div></div>")
                   .Append("<div class=\"ui-card-body\">");

            builder.Append("<div class=\"portal-kv-box\">")
                   .Append("<div class=\"portal-kv-row\"><span class=\"portal-kv-label\">Dung lượng</span><span class=\"portal-kv-value\">")
                   .Append(FormatSize(primarySize)).Append("</span></div>")
                   .Append("<div class=\"portal-kv-row\"><span class=\"portal-kv-label\">Phát hành</span><span class=\"portal-kv-value\">")
                   .Append(PortalHtml.Escape(Local(entry.PublishedAtUtc))).Append("</span></div>");
            if (!string.IsNullOrWhiteSpace(entry.ReleaseNotes))
            {
                builder.Append("<div class=\"portal-kv-divider\"></div>")
                       .Append("<div class=\"portal-kv-row\"><span class=\"portal-kv-label\">Có gì mới</span><span class=\"portal-kv-value\">")
                       .Append(PortalHtml.Escape(entry.ReleaseNotes)).Append("</span></div>");
            }
            builder.Append("</div>");

            if (includeQr)
            {
                builder.Append("<div class=\"portal-qr-row\">")
                       .Append("<div class=\"portal-qr-box\">")
                       .Append(PortalQrCode.RenderSvg(absoluteUrl, $"QR tải Android {PortalReleaseStore.RoleDisplayName(entry.Role)}"))
                       .Append("</div>")
                       .Append("<div class=\"portal-stack\">")
                       .Append("<span class=\"portal-muted\">Quét mã bằng camera điện thoại để mở thẳng link cài đặt APK.</span>")
                       .Append("<a class=\"ui-btn\" href=\"").Append(PortalHtml.Escape(downloadPath)).Append("\">")
                       .Append(PortalHtml.Escape(primaryLabel)).Append("</a>")
                       .Append("</div></div>");
            }
            else
            {
                builder.Append("<div class=\"portal-actions\">")
                       .Append("<a class=\"ui-btn\" href=\"").Append(PortalHtml.Escape(downloadPath)).Append("\">")
                       .Append(PortalHtml.Escape(primaryLabel)).Append("</a>");

                if (!string.IsNullOrWhiteSpace(entry.InstallerFileName) && !string.IsNullOrWhiteSpace(entry.UpdateFileName))
                {
                    builder.Append("<a class=\"ui-btn ui-btn-outline\" href=\"")
                           .Append(PortalHtml.Escape(downloadPath)).Append("?kind=update\">Gói .zip (")
                           .Append(FormatSize(entry.UpdateSizeBytes)).Append(")</a>");
                }

                builder.Append("</div>");
            }

            if (!string.IsNullOrWhiteSpace(primarySha))
            {
                builder.Append("<div class=\"portal-sha portal-muted\">SHA-256: <code>")
                       .Append(PortalHtml.Escape(primarySha))
                       .Append("</code></div>");
            }

            builder.Append("</div></div>");
        }

        return builder.ToString();
    }

    private static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "0 MB";
        var mb = bytes / (1024d * 1024d);
        return mb >= 100
            ? $"{mb.ToString("0", CultureInfo.InvariantCulture)} MB"
            : $"{mb.ToString("0.0", CultureInfo.InvariantCulture)} MB";
    }

    private static IResult Simple(PortalHtml pages, HttpContext context, string title, string template)
    {
        var body = pages.Render(template, new Dictionary<string, object?>());
        return Results.Content(pages.Page(title, body, NoModel), "text/html; charset=utf-8");
    }

    private static Dictionary<string, object?> LookupModel(HttpContext context, IAntiforgery antiforgery,
        string? reference, string? phone, string? error, string? fieldError, PortalOrder? order = null)
    {
        var orderBlock = order is null ? string.Empty : OrderBlock(order);
        return new Dictionary<string, object?>
        {
            ["antiforgery"] = PortalHtml.AntiforgeryField(context, antiforgery),
            ["reference"] = reference ?? string.Empty,
            ["phone"] = phone ?? string.Empty,
            ["error"] = error ?? string.Empty,
            ["fieldReference"] = fieldError == "reference",
            ["fieldPhone"] = fieldError == "phone",
            ["referenceInvalid"] = fieldError == "reference" ? "aria-invalid=\"true\"" : string.Empty,
            ["phoneInvalid"] = fieldError == "phone" ? "aria-invalid=\"true\"" : string.Empty,
            ["orderBlock"] = orderBlock
        };
    }

    private static string OrderBlock(PortalOrder order)
    {
        var alertClass = order.State switch
        {
            PortalOrderState.Paid => "ui-alert ui-alert-positive",
            PortalOrderState.AmountMismatch => "ui-alert ui-alert-destructive",
            _ => "ui-alert"
        };

        var builder = new StringBuilder();
        builder.Append("<div class=\"ui-card portal-order\"><div class=\"ui-card-header\">")
               .Append("<p class=\"portal-section-kicker\">Chi tiết đơn hàng</p>")
               .Append("<div class=\"ui-card-title\">Đơn <span class=\"portal-order-reference\">")
               .Append(PortalHtml.Escape(order.Reference))
               .Append("</span></div></div><div class=\"ui-card-body\">")
               .Append("<div class=\"").Append(alertClass).Append("\"><div class=\"ui-alert-title\">Trạng thái: ")
               .Append(PortalHtml.Escape(OrderStatusLabel(order))).Append("</div></div>")
               .Append("<div class=\"portal-kv-box\">")
               .Append("<div class=\"portal-kv-row\"><span class=\"portal-kv-label\">Gói</span><span class=\"portal-kv-value\">")
               .Append(PortalHtml.Escape(order.PlanName)).Append("</span></div>")
               .Append("<div class=\"portal-kv-row\"><span class=\"portal-kv-label\">Tổ chức</span><span class=\"portal-kv-value\">")
               .Append(PortalHtml.Escape(order.OrganizationName)).Append("</span></div>")
               .Append("<div class=\"portal-kv-row\"><span class=\"portal-kv-label\">Tạo lúc</span><span class=\"portal-kv-value\">")
               .Append(PortalHtml.Escape(Local(order.CreatedAtUtc))).Append("</span></div>");
        if (order.PaidAtUtc is { } paidAt)
        {
            builder.Append("<div class=\"portal-kv-row\"><span class=\"portal-kv-label\">Thanh toán</span><span class=\"portal-kv-value\">")
                   .Append(PortalHtml.Escape(Local(paidAt))).Append("</span></div>");
        }
        builder.Append("<div class=\"portal-kv-divider\"></div>")
               .Append("<div class=\"portal-kv-row\"><span class=\"portal-kv-total-label\">Tổng thanh toán</span><span class=\"portal-kv-total-value\">")
               .Append(PortalHtml.Escape(PortalCopy.FormatVnd(order.AmountVnd))).Append("</span></div></div>");

        if (order.State == PortalOrderState.AmountMismatch)
        {
            builder.Append("<div class=\"ui-alert ui-alert-destructive\" role=\"alert\"><div class=\"ui-alert-title\">Cần kiểm tra thanh toán</div>")
                   .Append("<div class=\"ui-alert-description\">Số tiền nhận được không khớp giá niêm yết của gói. Liên hệ hỗ trợ kèm mã đơn ")
                   .Append(PortalHtml.Escape(order.Reference)).Append(" để được xử lý.</div></div>");
        }
        else if (order.IsPaid)
        {
            builder.Append("<div class=\"ui-alert\"><div class=\"ui-alert-title\">License đã sẵn sàng</div>")
                   .Append("<div class=\"ui-alert-description\">Tải file bên dưới rồi mở phần mềm POS → <strong>Hỗ trợ</strong> → chọn file <strong>.bblicense</strong> → <strong>Kích hoạt</strong>. License mua một lần, dùng tiếp sau khi hết hạn hỗ trợ/cập nhật.</div></div>")
                   .Append("<div class=\"portal-actions\"><a class=\"ui-btn\" href=\"/license/")
                   .Append(PortalHtml.Escape(order.Reference)).Append("?token=")
                   .Append(PortalHtml.Escape(order.DownloadToken)).Append("\">Tải license (.bblicense)</a>")
                   .Append("<a class=\"ui-btn ui-btn-outline\" href=\"/guides/install\">Hướng dẫn cài đặt</a></div>");
        }
        else if (order.PaymentPending)
        {
            if (!string.IsNullOrWhiteSpace(order.ProviderCheckoutUrl))
            {
                builder.Append("<div class=\"portal-actions\"><a class=\"ui-btn\" href=\"")
                       .Append(PortalHtml.Escape(order.ProviderCheckoutUrl)).Append("\">Thanh toán ")
                       .Append(PortalHtml.Escape(PortalCopy.FormatVnd(order.AmountVnd))).Append("</a></div>");
            }
            else
            {
                builder.Append("<div class=\"ui-alert\"><div class=\"ui-alert-title\">Đang chờ thanh toán</div>")
                       .Append("<div class=\"ui-alert-description\">Chuyển khoản ")
                       .Append(PortalHtml.Escape(PortalCopy.FormatVnd(order.AmountVnd))).Append(" với nội dung <strong>")
                       .Append(PortalHtml.Escape(order.Reference))
                       .Append("</strong>. License được phát hành ngay khi người bán xác nhận đã nhận tiền.</div></div>");
            }
        }
        else
        {
            builder.Append("<div class=\"ui-alert\"><div class=\"ui-alert-title\">Đơn đã hủy</div>")
                   .Append("<div class=\"ui-alert-description\">Đơn này không còn hiệu lực. Xem các gói thuê bao hoặc liên hệ hỗ trợ.</div></div>");
        }

        builder.Append("</div></div>");
        return builder.ToString();
    }

    private static string OrderCards(IReadOnlyList<PortalOrder> orders, HttpContext context,
        IAntiforgery antiforgery, PortalOptions options)
    {
        var builder = new StringBuilder();
        foreach (var order in orders)
        {
            builder.Append("<div class=\"ui-card\"><div class=\"ui-card-header\"><div class=\"ui-card-title\">Đơn ")
                   .Append(PortalHtml.Escape(order.Reference))
                   .Append("</div><div class=\"ui-card-description\">")
                   .Append(PortalHtml.Escape(PortalSubscriptionBrand.PlanName(order.PlanCode))).Append(" · ")
                   .Append(PortalHtml.Escape(PortalCopy.FormatVnd(order.AmountVnd))).Append(" · ")
                   .Append(order.IsPaid ? "Đã thanh toán" : "Chờ thanh toán")
                   .Append("</div></div><div class=\"ui-card-footer\">");

            if (order.IsPaid)
            {
                builder.Append("<a class=\"ui-btn ui-btn-sm\" href=\"/account/license/")
                       .Append(PortalHtml.Escape(order.Reference)).Append("\">Tải licence kỳ</a>");
                if (options.SubscriptionPilotEnabled)
                {
                    builder.Append("<form method=\"post\" action=\"/account/subscribe\">")
                           .Append(PortalHtml.AntiforgeryField(context, antiforgery))
                           .Append("<input type=\"hidden\" name=\"subscription\" value=\"").Append(PortalHtml.Escape(order.SubscriptionId)).Append("\" />")
                           .Append("<input type=\"hidden\" name=\"plan\" value=\"").Append(PortalHtml.Escape(order.PlanCode)).Append("\" />")
                           .Append("<input type=\"hidden\" name=\"period\" value=\"").Append(PortalHtml.Escape(order.BillingPeriod)).Append("\" />")
                           .Append("<input type=\"hidden\" name=\"organization\" value=\"").Append(PortalHtml.Escape(order.OrganizationName)).Append("\" />")
                           .Append("<button class=\"ui-btn ui-btn-outline ui-btn-sm\" type=\"submit\">Gia hạn</button></form>");
                }
            }
            else if (!string.IsNullOrWhiteSpace(order.ProviderCheckoutUrl))
            {
                builder.Append("<a class=\"ui-btn ui-btn-sm\" href=\"")
                       .Append(PortalHtml.Escape(order.ProviderCheckoutUrl)).Append("\">Tiếp tục thanh toán</a>");
            }
            else
            {
                builder.Append("<span class=\"portal-muted\">Liên hệ hỗ trợ kèm mã đơn nếu chưa nhận được link thanh toán.</span>");
            }

            builder.Append("</div></div>");
        }

        return builder.ToString();
    }

    private static Dictionary<string, object?> AdminModel(HttpContext context, IAntiforgery antiforgery,
        PortalOptions? options, PortalLicenseSigner? signer, bool authError = false, bool authorized = false,
        string? token = null, string? message = null, IReadOnlyList<PortalOrder>? orders = null,
        string? publicKey = null, string? keyError = null, IReadOnlyList<PortalReleaseEntry>? releases = null,
        string? releaseMessage = null, string? releaseError = null)
    {
        orders ??= [];
        releases ??= [];
        if (authorized && signer is not null && publicKey is null && keyError is null)
        {
            try
            {
                publicKey = signer.PublicKeyPem;
            }
            catch (Exception exception)
            {
                keyError = exception.Message;
            }
        }

        var rows = new StringBuilder();
        if (orders.Count == 0)
        {
            rows.Append("<p class=\"portal-muted\">")
                .Append(authorized ? "Chưa có đơn nào." : "Nhập mã quản trị ở trên để xem đơn.")
                .Append("</p>");
        }
        else
        {
            rows.Append("<div class=\"portal-table-wrap\"><table class=\"portal-table\">")
                .Append("<thead><tr>")
                .Append("<th scope=\"col\">Mã đơn</th><th scope=\"col\">Gói</th><th scope=\"col\">Người mua</th>")
                .Append("<th scope=\"col\">Trạng thái</th><th scope=\"col\">Tạo lúc</th><th scope=\"col\">Thanh toán</th>")
                .Append("<th scope=\"col\">Thao tác</th></tr></thead><tbody>");

            foreach (var order in orders)
            {
                rows.Append("<tr>")
                    .Append("<td><strong>").Append(PortalHtml.Escape(order.Reference)).Append("</strong><br /><span class=\"portal-muted\">")
                    .Append(PortalHtml.Escape(PortalCopy.FormatVnd(order.AmountVnd))).Append("</span></td>")
                    .Append("<td>").Append(PortalHtml.Escape(order.PlanName)).Append("</td>")
                    .Append("<td>").Append(PortalHtml.Escape(order.BuyerName)).Append("<br /><span class=\"portal-muted\">")
                    .Append(PortalHtml.Escape(order.BuyerPhone)).Append(" · ").Append(PortalHtml.Escape(order.OrganizationName)).Append("</span></td>")
                    .Append("<td>").Append(PortalHtml.Escape(OrderStatusLabel(order)));

                if (!string.IsNullOrWhiteSpace(order.OperatorNote))
                {
                    rows.Append("<br /><span class=\"portal-muted\">").Append(PortalHtml.Escape(order.OperatorNote)).Append("</span>");
                }

                rows.Append("</td><td>").Append(PortalHtml.Escape(Local(order.CreatedAtUtc))).Append("</td>")
                    .Append("<td>").Append(order.PaidAtUtc is { } paidAt ? PortalHtml.Escape(Local(paidAt)) : "—").Append("</td>")
                    .Append("<td style=\"text-align:right\">");

                if (string.IsNullOrWhiteSpace(order.SubscriptionId) && string.IsNullOrWhiteSpace(order.AccountId))
                {
                    if (!order.IsPaid)
                    {
                        rows.Append("<form method=\"post\" action=\"/admin\" style=\"display:inline\">")
                            .Append(PortalHtml.AntiforgeryField(context, antiforgery))
                            .Append("<input type=\"hidden\" name=\"token\" value=\"").Append(PortalHtml.Escape(token ?? string.Empty)).Append("\" />")
                            .Append("<input type=\"hidden\" name=\"note\" value=\"\" />")
                            .Append("<button class=\"ui-btn ui-btn-sm\" type=\"submit\" name=\"action\" value=\"confirm:")
                            .Append(PortalHtml.Escape(order.Reference)).Append("\">Đối soát đơn cũ</button></form>");
                    }
                    else
                    {
                        rows.Append("<a class=\"ui-btn ui-btn-outline ui-btn-sm\" href=\"/license/")
                            .Append(PortalHtml.Escape(order.Reference)).Append("?token=")
                            .Append(PortalHtml.Escape(order.DownloadToken)).Append("\">Tải license đã cấp</a>");
                    }
                }
                else
                {
                    rows.Append("<span class=\"portal-muted\">Đơn thuê bao · tài khoản chủ sở hữu</span>");
                }

                rows.Append("</td></tr>");
            }

            rows.Append("</tbody></table></div>");
        }

        return new Dictionary<string, object?>
        {
            ["antiforgery"] = PortalHtml.AntiforgeryField(context, antiforgery),
            ["authError"] = authError,
            ["authorized"] = authorized,
            ["token"] = token ?? string.Empty,
            ["publicKey"] = publicKey ?? string.Empty,
            ["keyError"] = keyError ?? string.Empty,
            ["provider"] = options?.Provider ?? string.Empty,
            ["webhookUrl"] = options?.AbsoluteUrl("/api/payments/payos/webhook") ?? string.Empty,
            ["orderCount"] = orders.Count,
            ["message"] = message ?? string.Empty,
            ["orders"] = rows.ToString(),
            ["messageBlock"] = string.IsNullOrWhiteSpace(message)
                ? string.Empty
                : $"<div class=\"ui-alert\"><div class=\"ui-alert-description\">{PortalHtml.Escape(message)}</div></div>",
            ["releaseAlerts"] = (string.IsNullOrWhiteSpace(releaseMessage), string.IsNullOrWhiteSpace(releaseError)) switch
            {
                (false, _) => $"<div class=\"ui-alert\"><div class=\"ui-alert-description\">{PortalHtml.Escape(releaseMessage)}</div></div>",
                (_, false) => $"<div class=\"ui-alert ui-alert-destructive\" role=\"alert\"><div class=\"ui-alert-description\">{PortalHtml.Escape(releaseError)}</div></div>",
                _ => string.Empty
            },
            ["publicKeyBlock"] = string.IsNullOrWhiteSpace(keyError)
                ? $"<pre class=\"portal-code\">{PortalHtml.Escape(publicKey ?? string.Empty)}</pre>"
                : $"<div class=\"ui-alert ui-alert-destructive\" role=\"alert\"><div class=\"ui-alert-description\">{PortalHtml.Escape(keyError)}</div></div>",
            ["releaseRows"] = BuildAdminReleaseRows(releases)
        };
    }

    private static string BuildAdminReleaseRows(IReadOnlyList<PortalReleaseEntry> releases)
    {
        if (releases.Count == 0)
        {
            return "<p class=\"portal-muted\">Chưa có bộ cài nào được tải lên.</p>";
        }

        var builder = new StringBuilder();
        builder.Append("<div class=\"portal-table-wrap\"><table class=\"portal-table\"><thead><tr>")
               .Append("<th scope=\"col\">Nền tảng</th><th scope=\"col\">Vai trò</th><th scope=\"col\">Phiên bản</th>")
               .Append("<th scope=\"col\">Bộ cài</th><th scope=\"col\">Gói update</th><th scope=\"col\">Cập nhật</th>")
               .Append("</tr></thead><tbody>");

        foreach (var item in releases)
        {
            builder.Append("<tr>")
                   .Append("<td>").Append(PortalHtml.Escape(item.Platform)).Append("</td>")
                   .Append("<td>").Append(PortalHtml.Escape(PortalReleaseStore.RoleDisplayName(item.Role))).Append("</td>")
                   .Append("<td><strong>").Append(PortalHtml.Escape(item.Version)).Append('.').Append(item.Build).Append("</strong></td>")
                   .Append("<td>").Append(PortalHtml.Escape(item.InstallerFileName ?? "—"))
                   .Append(item.InstallerSizeBytes > 0 ? $" ({FormatSize(item.InstallerSizeBytes)})" : string.Empty).Append("</td>")
                   .Append("<td>").Append(PortalHtml.Escape(item.UpdateFileName ?? "—"))
                   .Append(item.UpdateSizeBytes > 0 ? $" ({FormatSize(item.UpdateSizeBytes)})" : string.Empty).Append("</td>")
                   .Append("<td>").Append(PortalHtml.Escape(Local(item.PublishedAtUtc))).Append("</td>")
                   .Append("</tr>");
        }

        builder.Append("</tbody></table></div>");
        return builder.ToString();
    }

    private static string PlanOptions(string? selected, PortalSubscriptionPriceSchedule prices)
    {
        var builder = new StringBuilder();
        foreach (var plan in PortalPlanCatalog.All)
        {
            builder.Append("<option value=\"").Append(PortalHtml.Escape(plan.Code)).Append('"');
            if (string.Equals(selected, plan.Code, StringComparison.OrdinalIgnoreCase))
            {
                builder.Append(" selected");
            }

            builder.Append('>')
                .Append(PortalHtml.Escape(PortalSubscriptionBrand.PlanName(plan.Code)))
                .Append(" · ")
                .Append(PortalHtml.Escape(PortalCopy.FormatVnd(prices.ForPlan(plan.Code).Monthly)))
                .Append("/tháng</option>");
        }

        return builder.ToString();
    }

    private static string StatusMessage(string? status) => status switch
    {
        "check-email" => "Nếu địa chỉ hợp lệ và được phép đăng nhập, hãy kiểm tra email (cả thư rác). Link có hiệu lực 15 phút; nếu chưa nhận, thử lại sau một phút hoặc liên hệ hỗ trợ.",
        "invalid-link" => "Link không hợp lệ, đã dùng hoặc hết hạn. Hãy yêu cầu link mới.",
        "order-created" => "Đơn đã tạo. Xem link thanh toán bên dưới.",
        "payment-returned" => "Đã trở lại từ PayOS. Chỉ khi cổng xác nhận thanh toán, licence kỳ mới xuất hiện bên dưới.",
        "payment-cancelled" => "Bạn đã hủy trang thanh toán; đơn chưa được xác nhận.",
        "payment-unavailable" => "Đơn đã lưu nhưng chưa tạo được link. Liên hệ hỗ trợ kèm mã đơn; không tạo lại đơn.",
        "invalid-order" => "Không thể tạo đơn. Kiểm tra gói, kỳ và quyền sở hữu hoặc liên hệ hỗ trợ.",
        "unavailable" => "Chưa cấu hình gửi email xác minh.",
        "signed-in" => "Đã đăng nhập. Đơn và licence của bạn ở bên dưới.",
        "signed-out" => "Đã đăng xuất.",
        "" => string.Empty,
        _ => "Trạng thái tài khoản đã cập nhật."
    };

    private static string OrderStatusLabel(PortalOrder order) => order.State switch
    {
        PortalOrderState.Paid => "Đã thanh toán",
        PortalOrderState.AmountMismatch => "Cần kiểm tra thanh toán",
        PortalOrderState.Cancelled => "Đã hủy",
        _ => "Chờ thanh toán"
    };

    private static string Local(DateTimeOffset value) => value.ToLocalTime().ToString("dd/MM/yyyy HH:mm");

    private static bool Authorized(PortalOptions options, string? token)
    {
        if (string.IsNullOrWhiteSpace(options.AdminToken) || string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(options.AdminToken), Encoding.UTF8.GetBytes(token.Trim()));
    }

    private static async Task<PortalAccount?> CurrentAccountAsync(HttpContext context, PortalAccountStore accounts) =>
        context.User.Identity?.IsAuthenticated == true
            ? await accounts.FindVerifiedAsync(context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "")
            : null;

    private static async Task<bool> ValidFormAsync(HttpContext context, IAntiforgery antiforgery) =>
        context.Request.HasFormContentType && await antiforgery.IsRequestValidAsync(context);
}
