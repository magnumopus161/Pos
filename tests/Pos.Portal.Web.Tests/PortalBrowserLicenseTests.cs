using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Playwright;
using Pos.Core;
using Pos.Portal.Web;

namespace Pos.Portal.Web.Tests;

/// <summary>Opt-in real Edge + loopback website journey, with a temporary database and signing key.</summary>
public sealed class PortalBrowserLicenseTests
{
    [Fact]
    public async Task Subscription_pricing_scroll_and_historical_licence_download_remain_available()
    {
        if (Environment.GetEnvironmentVariable("POS_RUN_PORTAL_E2E") != "1")
        {
            throw Xunit.Sdk.SkipException.ForSkip("Set POS_RUN_PORTAL_E2E=1 to start the real website and Edge browser.");
        }

        var root = FindRoot();
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name; // Debug or Release
        var portalDll = Path.Combine(root, "src", "Pos.Portal.Web", "bin", configuration, "net10.0", "Pos.Portal.Web.dll");
        Assert.True(File.Exists(portalDll), $"Build {portalDll} before running the browser E2E test.");
        var dataDir = Path.Combine(Path.GetTempPath(), "pos-portal-browser", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataDir);
        var accounts = new PortalAccountStore(new PortalOptions { DataDirectory = dataDir });
        var magic = await accounts.RequestMagicLinkAsync("pilot@example.test", allowCreate: true);
        Assert.NotNull(magic);
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var legacyOptions = new PortalOptions { DataDirectory = dataDir, LicensePrivateKeyPem = key.ExportECPrivateKeyPem() };
        var legacyStore = new PortalOrderStore(legacyOptions);
        var historical = await legacyStore.CreateAsync(PortalPlanCatalog.Lite, "Khách cũ", "0905123456",
            "buyer@example.test", "Quán cũ", PortalOptions.ManualProvider, null);
        Assert.True(await legacyStore.TryMarkPaidAsync(historical.ProviderOrderCode, null, "historical-test"));
        var legacySigner = new PortalLicenseSigner(legacyOptions);
        var paidLegacy = (await legacyStore.FindByReferenceAsync(historical.Reference))!;
        await legacyStore.AttachLicenseAsync(paidLegacy.Id,
            legacySigner.IssueLicenseFile(paidLegacy, paidLegacy.PaidAtUtc!.Value), DateTimeOffset.UtcNow);
        var port = FreePort();
        var baseUrl = $"http://127.0.0.1:{port}";
        var processInfo = new ProcessStartInfo("dotnet", $"\"{portalDll}\"")
        {
            WorkingDirectory = Path.Combine(root, "src", "Pos.Portal.Web"),
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        processInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        processInfo.Environment["ASPNETCORE_URLS"] = baseUrl;
        processInfo.Environment["POS_PORTAL_DATA_DIR"] = dataDir;
        processInfo.Environment["POS_PAYMENT_PROVIDER"] = "manual";
        processInfo.Environment["POS_PORTAL_SUBSCRIPTION_PILOT"] = "1";
        // Show the browser form without real mail delivery; tokens are generated through the store below.
        processInfo.Environment["POS_PORTAL_PUBLIC_BASE_URL"] = "https://portal.example.test";
        processInfo.Environment["POS_PORTAL_SMTP_HOST"] = "127.0.0.1";
        processInfo.Environment["POS_PORTAL_SMTP_PORT"] = FreePort().ToString();
        processInfo.Environment["POS_PORTAL_SMTP_USER"] = "test";
        processInfo.Environment["POS_PORTAL_SMTP_PASSWORD"] = "test";
        processInfo.Environment["POS_PORTAL_SMTP_FROM"] = "no-reply@example.test";
        processInfo.Environment["Portal__SubscriptionPrices__lite__Monthly"] = "75000";
        processInfo.Environment["Portal__SubscriptionPrices__lite__Yearly"] = "750000";
        processInfo.Environment["POS_LICENSE_PRIVATE_KEY_PEM"] = key.ExportECPrivateKeyPem();
        processInfo.Environment["POS_LICENSE_PUBLIC_KEY_PEM"] = key.ExportSubjectPublicKeyInfoPem();
        processInfo.Environment["POS_PORTAL_ADMIN_TOKEN"] = "test-only-admin-token";
        processInfo.Environment.Remove("POS_PAYOS_CLIENT_ID");
        processInfo.Environment.Remove("POS_PAYOS_API_KEY");
        processInfo.Environment.Remove("POS_PAYOS_CHECKSUM_KEY");
        using var process = Process.Start(processInfo) ?? throw new InvalidOperationException("Portal did not start.");
        try
        {
            using var client = new HttpClient();
            var ready = false;
            for (var attempt = 0; attempt < 80; attempt++)
            {
                if (process.HasExited) throw new InvalidOperationException($"Portal exited with {process.ExitCode}.");
                try { ready = (await client.GetAsync(baseUrl + "/health/live")).IsSuccessStatusCode; }
                catch (HttpRequestException) { }
                if (ready) break;
                await Task.Delay(250);
            }
            Assert.True(ready, "Website health endpoint did not start.");
            using var playwright = await Playwright.CreateAsync();
            await using var browser = await playwright.Chromium.LaunchAsync(new() { Channel = "msedge", Headless = true });
            var page = await browser.NewPageAsync(new() { ViewportSize = new() { Width = 390, Height = 800 } });
            foreach (var stylesheet in new[] { "fonts.css", "brand.css", "compact.css", "portal-site.css",
                "fonts/JetBrainsMono-latin.woff2", "fonts/JetBrainsMono-vietnamese.woff2",
                "_content/Unpoly.Blazor.Shadcn/ui.js", "_content/Unpoly.Blazor/unpoly.min.js" })
                Assert.Equal(HttpStatusCode.OK, (HttpStatusCode)(await page.APIRequest.GetAsync(baseUrl + "/" + stylesheet)).Status);
            await using (var noJs = await browser.NewPageAsync(new() { JavaScriptEnabled = false }))
            {
                await noJs.GotoAsync(baseUrl + "/");
                await noJs.GetByRole(AriaRole.Navigation, new() { Name = "Điều hướng chính" })
                    .GetByRole(AriaRole.Link, new() { Name = "Bảng giá" }).ClickAsync();
                await noJs.GetByRole(AriaRole.Heading, new() { Name = "Bảng giá rõ ràng." }).WaitForAsync();
            }

            var previewCss = Environment.GetEnvironmentVariable("POS_PORTAL_E2E_CSS");
            Assert.True(previewCss is null or "v3" or "v4", "POS_PORTAL_E2E_CSS must be unset, v3 or v4 (test-only).");
            await page.GotoAsync(baseUrl + (previewCss is "v3" or "v4" ? "/?portal-css=" + previewCss : "/"));
            if (previewCss is "v3" or "v4")
            {
                var suffix = previewCss == "v3" ? ".v3.css" : ".css";
                Assert.Equal("app" + suffix, await page.Locator("#portal-app-css").GetAttributeAsync("href"));
                Assert.Equal("brand" + suffix, await page.Locator("#portal-brand-css").GetAttributeAsync("href"));
                Assert.Equal("portal-site" + suffix, await page.Locator("#portal-site-css").GetAttributeAsync("href"));
            }
            await page.GetByRole(AriaRole.Heading, new() { Name = "Bạn lo cho quán. ORKOI lo cho đơn." }).WaitForAsync();
            await page.Locator(".portal-terminal-order-head strong").GetByText("Đơn hàng mẫu").WaitForAsync();
            Assert.True(await page.Locator(".portal-terminal").IsVisibleAsync());
            Assert.Equal(3, await page.Locator(".portal-terminal-metrics > div").CountAsync());
            Assert.Equal(3, await page.Locator(".portal-terminal-item").CountAsync());
            Assert.Contains("187.000 ₫", await page.Locator(".portal-terminal-total").InnerTextAsync());
            Assert.Contains("Số liệu không phải giao dịch thật", await page.Locator(".portal-terminal figcaption").InnerTextAsync());
            Assert.Equal("JetBrains Mono", await page.Locator(".portal-terminal-metrics strong").First.EvaluateAsync<string>("el => getComputedStyle(el).fontFamily.split(',')[0].replaceAll('\\\"', '').replaceAll(\"'\", '')"));
            Assert.Equal(2, await page.Locator(".portal-terminal-mock-actions span").CountAsync());
            Assert.Equal(0, await page.Locator(".portal-terminal button").CountAsync());
            Assert.Equal(1, await page.Locator(".portal-header-actions a[href='/download']").CountAsync());
            Assert.DoesNotContain("SQLite Encrypted Engine", await page.Locator("body").InnerTextAsync());
            Assert.Equal("ORKOI — Thu ngân cho Windows", await page.TitleAsync());
            Assert.DoesNotContain("ZANA", await page.Locator("body").InnerTextAsync());
            Assert.True(await page.EvaluateAsync<bool>("typeof window.up !== 'undefined'"));
            // Public GET links swap only main; cookie/antiforgery POST forms and payment downloads
            // deliberately retain ordinary navigation. A full-page reload would lose this marker.
            await page.EvaluateAsync("document.body.dataset.navProbe = 'retained'");
            await page.GetByRole(AriaRole.Navigation, new() { Name = "Điều hướng chính" })
                .GetByRole(AriaRole.Link, new() { Name = "Bảng giá" }).ClickAsync();
            await page.GetByRole(AriaRole.Heading, new() { Name = "Bảng giá rõ ràng." }).WaitForAsync();
            Assert.Equal("retained", await page.Locator("body").GetAttributeAsync("data-nav-probe"));
            Assert.Equal("Bảng giá · ORKOI", await page.TitleAsync());
            await page.GetByRole(AriaRole.Link, new() { Name = "ORKOI — trang chủ" }).First.ClickAsync();
            await page.GetByRole(AriaRole.Heading, new() { Name = "Bạn lo cho quán. ORKOI lo cho đơn." }).WaitForAsync();
            Assert.Equal("retained", await page.Locator("body").GetAttributeAsync("data-nav-probe"));
            Assert.Equal("ms-windows-store://search/?query=ORKOI", await page.GetByRole(AriaRole.Link, new() { Name = "Tìm ORKOI trên Microsoft Store" }).GetAttributeAsync("href"));
            Assert.True(await page.GetByRole(AriaRole.Button, new() { Name = "Google Play: chưa có ứng dụng Android" }).IsDisabledAsync());
            Assert.DoesNotContain("loa báo chuyển khoản", await page.Locator("body").InnerTextAsync());
            Assert.Equal("Hanken Grotesk", await page.Locator(".portal-landing h1").EvaluateAsync<string>("el => getComputedStyle(el).fontFamily.split(',')[0].replaceAll('\\\"', '').replaceAll(\"'\", '')"));
            Assert.Contains("Hanken Grotesk", await page.Locator("body").EvaluateAsync<string>("el => getComputedStyle(el).fontFamily"));
            Assert.Equal(1, await page.GetByRole(AriaRole.Link, new() { Name = "ORKOI — trang chủ" }).First.CountAsync());
            var retired = await client.GetAsync(baseUrl + "/guides/backup");
            Assert.Equal(HttpStatusCode.OK, retired.StatusCode);
            Assert.EndsWith("/guides/install", retired.RequestMessage!.RequestUri!.AbsolutePath);
            Assert.Equal(0, await page.Locator(".portal-plan").CountAsync());
            Assert.Equal(1, await page.GetByRole(AriaRole.Navigation, new() { Name = "Điều hướng chính" }).CountAsync());
            Assert.Equal("sticky", await page.Locator(".portal-header").EvaluateAsync<string>("el => getComputedStyle(el).position"));
            Assert.Equal(4, await page.GetByRole(AriaRole.Navigation, new() { Name = "Điều hướng chính" }).Locator("li").CountAsync());
            foreach (var width in new[] { 320, 390, 1440 })
            {
                await page.SetViewportSizeAsync(width, 800);
                Assert.False(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth > innerWidth"));
                Assert.True(await page.GetByRole(AriaRole.Link, new() { Name = "Bảng giá" }).First.IsVisibleAsync());
                var brandBox = await page.Locator(".portal-header .portal-brand").BoundingBoxAsync();
                var navBox = await page.GetByRole(AriaRole.Navigation, new() { Name = "Điều hướng chính" }).BoundingBoxAsync();
                Assert.NotNull(brandBox);
                Assert.NotNull(navBox);
                if (width < 760) Assert.True(navBox.Y >= brandBox.Y + brandBox.Height, "Narrow navigation must stay on a separate row.");
                else
                {
                    Assert.True(navBox.Y < brandBox.Y + brandBox.Height, "Desktop navigation must align with the brand.");
                    Assert.True(await page.GetByRole(AriaRole.Link, new() { Name = "Bản Windows" }).IsVisibleAsync());
                }
                if (width is 390 or 1440)
                    await page.ScreenshotAsync(new() { Path = Path.Combine(Path.GetTempPath(), $"orkoi-home-{width}.png"), FullPage = true });
                await page.EvaluateAsync("window.scrollTo(0, 900)");
                Assert.True(await page.EvaluateAsync<bool>("document.documentElement.scrollHeight <= innerHeight || window.scrollY > 0"));
                await page.EvaluateAsync("window.scrollTo(0, 0)");
            }
            await page.SetViewportSizeAsync(390, 800);
            await page.GotoAsync(baseUrl + "/download");
            await page.GetByRole(AriaRole.Heading, new() { Name = "Tải ORKOI." }).WaitForAsync();
            Assert.Equal("ms-windows-store://search/?query=ORKOI", await page.GetByRole(AriaRole.Link, new() { Name = "Tìm ORKOI trên Microsoft Store" }).GetAttributeAsync("href"));
            Assert.True(await page.GetByRole(AriaRole.Button, new() { Name = "Google Play: chưa có ứng dụng Android" }).IsDisabledAsync());
            await page.GotoAsync(baseUrl + "/guides/install");
            await page.GetByRole(AriaRole.Heading, new() { Name = "Cài đặt tại quán." }).WaitForAsync();
            await page.GotoAsync(baseUrl + "/contact");
            await page.GetByRole(AriaRole.Heading, new() { Name = "Cần hỗ trợ?" }).WaitForAsync();
            await page.GotoAsync(baseUrl + "/don-hang");
            await page.GetByRole(AriaRole.Heading, new() { Name = "Tra cứu đơn cũ." }).WaitForAsync();
            await page.GotoAsync(baseUrl + "/");
            await page.Keyboard.PressAsync("Tab");
            Assert.True(await page.Locator(".portal-skip").IsVisibleAsync());
            await page.Keyboard.PressAsync("Enter");
            Assert.EndsWith("#main-content", page.Url);
            await page.GetByRole(AriaRole.Link, new() { Name = "Bảng giá" }).First.ClickAsync();
            await page.GetByRole(AriaRole.Heading, new() { Name = "Bảng giá rõ ràng." }).WaitForAsync();
            Assert.Equal(0, await page.GetByRole(AriaRole.Link, new() { Name = "Tìm ORKOI trên Microsoft Store" }).CountAsync());
            Assert.Equal(0, await page.GetByRole(AriaRole.Button, new() { Name = "Google Play: chưa có ứng dụng Android" }).CountAsync());
            Assert.Equal(0, await page.GetByRole(AriaRole.Link, new() { Name = "Hỏi về cấu hình" }).CountAsync());
            Assert.DoesNotContain("Tự cài và nhập dữ liệu", await page.Locator("body").InnerTextAsync());
            await AssertPricingCardsAsync(page);
            Assert.Equal(1, await page.GetByRole(AriaRole.Group, new() { Name = "Kỳ giá hiển thị" }).CountAsync());
            Assert.Equal("page", await page.GetByRole(AriaRole.Link, new() { Name = "Theo tháng" }).GetAttributeAsync("aria-current"));
            await page.GetByRole(AriaRole.Link, new() { Name = "Theo năm" }).ClickAsync();
            await page.WaitForURLAsync("**/pricing?period=yearly");
            Assert.Equal("page", await page.GetByRole(AriaRole.Link, new() { Name = "Theo năm" }).GetAttributeAsync("aria-current"));
            Assert.Contains(PortalCopy.FormatVnd(750_000), await page.Locator(".portal-plan").Nth(1).Locator(".portal-plan-price").InnerTextAsync());
            Assert.Contains("/ năm", await page.Locator(".portal-plan").Nth(1).Locator(".portal-plan-price").InnerTextAsync());
            await AssertPricingCardsAsync(page);
            await page.GetByRole(AriaRole.Link, new() { Name = "Theo tháng" }).ClickAsync();
            await page.WaitForURLAsync("**/pricing?period=monthly");
            Assert.Contains(PortalCopy.FormatVnd(75_000), await page.Locator(".portal-plan").Nth(1).Locator(".portal-plan-price").InnerTextAsync());
            Assert.DoesNotContain("ZANA", await page.Locator("body").InnerTextAsync());
            foreach (var width in new[] { 320, 390, 1440 })
            {
                await page.SetViewportSizeAsync(width, 800);
                Assert.False(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth > innerWidth"));
                if (width is 390 or 1440)
                    await page.ScreenshotAsync(new() { Path = Path.Combine(Path.GetTempPath(), $"orkoi-pricing-{width}.png"), FullPage = true });
                await page.EvaluateAsync("window.scrollTo(0, document.body.scrollHeight)");
                Assert.True(await page.EvaluateAsync<bool>("window.scrollY > 0"));
            }
            await page.SetViewportSizeAsync(390, 800);
            await page.Locator(".portal-plan").Nth(1).GetByRole(AriaRole.Link, new() { Name = "Chọn ORKOI Lite" }).ClickAsync();
            await page.WaitForURLAsync("**/account?plan=lite");
            Assert.Null(await page.Locator("body").GetAttributeAsync("data-nav-probe")); // account is a full navigation
            Assert.Contains("plan=lite", page.Url);
            await page.GetByText("Gói đã chọn:", new() { Exact = false }).WaitForAsync();
            await page.GetByText("Tiếp tục bằng email", new() { Exact = true }).WaitForAsync();
            Assert.Equal(0, await page.Locator("input[type=password]").CountAsync());
            await page.Locator("#account-email").FillAsync("unknown@example.test");
            await page.GetByRole(AriaRole.Button, new() { Name = "Gửi link đăng nhập" }).ClickAsync();
            await page.GetByText("Nếu địa chỉ hợp lệ", new() { Exact = false }).WaitForAsync();
            Assert.Contains("plan=lite", page.Url);
            var anonymousDownload = await page.APIRequest.GetAsync(baseUrl + "/account/license/POS-NOORDER");
            Assert.Equal(401, anonymousDownload.Status);
            var link = $"{baseUrl}/account/verify?id={magic.Value.Account.Id}&token={magic.Value.Token}&plan=lite";
            await page.GotoAsync(link);
            await page.GetByRole(AriaRole.Heading, new() { Name = "Xác nhận email" }).WaitForAsync();
            Assert.Equal(401, (await page.APIRequest.GetAsync(baseUrl + "/account/license/POS-NOORDER")).Status);
            var verificationResponse = await page.RunAndWaitForResponseAsync(() => page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận và tiếp tục" }).ClickAsync(), r => r.Url.EndsWith("/account/confirm-link") && r.Request.Method == "POST");
            Assert.Equal(302, verificationResponse.Status);
            await page.WaitForURLAsync("**/account?status=signed-in*");
            Assert.Contains("status=signed-in", page.Url); // includes selected plan and a session cookie
            await page.GetByText("pilot@example.test").WaitForAsync();
            Assert.DoesNotContain("ZANA", await page.Locator("body").InnerTextAsync());
            Assert.Contains("plan=lite", page.Url);
            Assert.Equal("lite", await page.Locator("#plan").InputValueAsync());
            Assert.Contains(await page.Context.CookiesAsync(), cookie => cookie.Name == "__Host-PosPortal");
            await page.Locator("#organization").FillAsync("Quán pilot");
            await page.GetByRole(AriaRole.Button, new() { Name = "Tạo link thanh toán PayOS" }).ClickAsync();
            await page.GetByText("Không thể tạo đơn.", new() { Exact = false }).WaitForAsync();
            Assert.DoesNotContain(await new PortalOrderStore(new PortalOptions { DataDirectory = dataDir }).ListAsync(),
                order => !string.IsNullOrWhiteSpace(order.SubscriptionId));
            await page.GetByRole(AriaRole.Button, new() { Name = "Đăng xuất" }).ClickAsync();
            await page.GetByRole(AriaRole.Button, new() { Name = "Gửi link đăng nhập" }).WaitForAsync();
            await page.GotoAsync(link);
            await page.GetByRole(AriaRole.Button, new() { Name = "Xác nhận và tiếp tục" }).ClickAsync();
            await page.GetByText("Link không hợp lệ", new() { Exact = false }).WaitForAsync();
            Assert.Equal(401, (await page.APIRequest.GetAsync(baseUrl + "/account/license/POS-NOORDER")).Status);
            await page.GotoAsync(baseUrl + "/pricing");
            if (previewCss is "v3" or "v4") Assert.Equal(previewCss == "v3" ? "app.v3.css" : "app.css", await page.Locator("#portal-app-css").GetAttributeAsync("href"));
            await page.GetByText(PortalCopy.FormatVnd(750_000), new() { Exact = false }).First.WaitForAsync();
            await page.GetByRole(AriaRole.Heading, new() { Name = "Bảng giá rõ ràng." }).WaitForAsync();
            await page.GotoAsync(baseUrl + "/portal");
            Assert.EndsWith("/pricing", page.Url);
            await page.GetByRole(AriaRole.Heading, new() { Name = "Bảng giá rõ ràng." }).WaitForAsync();
            Assert.Equal(0, await page.Locator("#buyer-name").CountAsync());
            var reference = historical.Reference;
            await page.GotoAsync(baseUrl + "/admin");
            await page.Locator("#admin-token").FillAsync("not-the-token");
            await page.GetByRole(AriaRole.Button, new() { Name = "Xem đơn hàng" }).ClickAsync();
            await page.GetByText("Mã quản trị không đúng.").WaitForAsync();
            Assert.Equal(0, await page.GetByText(reference).CountAsync());
            await page.Locator("#admin-token").FillAsync("test-only-admin-token");
            await page.GetByRole(AriaRole.Button, new() { Name = "Xem đơn hàng" }).ClickAsync();
            await page.GetByText(reference).First.WaitForAsync();
            await page.GetByText("Đã thanh toán").First.WaitForAsync();
            var downloadUrl = await page.GetByRole(AriaRole.Link, new() { Name = "Tải license đã cấp" }).First.GetAttributeAsync("href");
            Assert.NotNull(downloadUrl);
            var response = await page.APIRequest.GetAsync(baseUrl + downloadUrl);
            Assert.Equal(200, response.Status);
            var envelope = JsonSerializer.Deserialize<SignedEnvelope>(await response.TextAsync());
            var entitlement = SignedEnvelopeVerifier.Verify<LicenseEntitlement>(envelope!, key.ExportSubjectPublicKeyInfoPem());
            Assert.Equal("lite", entitlement.Edition);
            Assert.Equal([LicenseModules.Sales, LicenseModules.Backup, LicenseModules.Tables, LicenseModules.Reports], entitlement.Modules);
            Assert.DoesNotContain(LicenseModules.Kitchen, entitlement.Modules);
            Assert.False(await page.Locator("#blazor-error-ui").IsVisibleAsync());
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
            try { Directory.Delete(dataDir, recursive: true); } catch (IOException) { /* SQLite may release asynchronously. */ }
        }
    }

    static async Task AssertPricingCardsAsync(IPage page)
    {
        Assert.Equal(4, await page.Locator(".portal-plan").CountAsync());
        for (var planIndex = 0; planIndex < PortalPlanCatalog.All.Count; planIndex++)
        {
            var plan = PortalPlanCatalog.All[planIndex];
            var card = page.Locator(".portal-plan").Nth(planIndex);
            Assert.Equal(1, await card.GetByRole(AriaRole.Heading, new() { Name = PortalSubscriptionBrand.PlanName(plan.Code), Level = 3 }).CountAsync());
            var rows = card.Locator(".portal-plan-features li");
            Assert.Equal(SubscriptionFeatureLabels.All.Count, await rows.CountAsync());
            Assert.DoesNotContain("chi nhánh", await card.Locator(".portal-plan-term").InnerTextAsync(), StringComparison.OrdinalIgnoreCase);
            for (var rowIndex = 0; rowIndex < SubscriptionFeatureLabels.All.Count; rowIndex++)
            {
                var feature = SubscriptionFeatureLabels.All[rowIndex];
                var text = await rows.Nth(rowIndex).InnerTextAsync();
                Assert.Contains(feature.Label, text);
                Assert.Contains(SubscriptionPlanModules.ForCode(plan.Code).Contains(feature.Code) ? "Có" : "Không", text);
            }
        }
    }

    static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Pos.slnx"))) directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
