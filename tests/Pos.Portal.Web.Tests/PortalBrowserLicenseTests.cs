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
            foreach (var stylesheet in new[] { "fonts.css", "brand.css", "compact.css", "portal-site.css" })
                Assert.Equal(HttpStatusCode.OK, (HttpStatusCode)(await page.APIRequest.GetAsync(baseUrl + "/" + stylesheet)).Status);

            await page.GotoAsync(baseUrl + "/");
            await page.GetByRole(AriaRole.Heading, new() { Name = "Quán nhỏ bán gọn. Không cần mua máy POS mới." }).WaitForAsync();
            await page.GetByRole(AriaRole.Heading, new() { Name = "Bắt đầu từ cách quán đang bán." }).WaitForAsync();
            await page.GetByText("chưa có ứng dụng thu ngân mobile offline", new() { Exact = false }).WaitForAsync();
            await page.GetByText("loa chưa tự xác nhận bill", new() { Exact = false }).WaitForAsync();
            Assert.Equal("Be Vietnam Pro", await page.Locator(".portal-hero h1").EvaluateAsync<string>("el => getComputedStyle(el).fontFamily.split(',')[0].replaceAll('\\\"', '').replaceAll(\"'\", '')"));
            Assert.Equal(1, await page.GetByRole(AriaRole.Link, new() { Name = "ZANA — trang chủ" }).First.CountAsync());
            var retired = await client.GetAsync(baseUrl + "/guides/backup");
            Assert.Equal(HttpStatusCode.OK, retired.StatusCode);
            Assert.EndsWith("/guides/install", retired.RequestMessage!.RequestUri!.AbsolutePath);
            await AssertPricingCardsAsync(page);
            await page.GetByText(PortalCopy.FormatVnd(75_000), new() { Exact = false }).First.WaitForAsync();
            foreach (var width in new[] { 320, 390, 1440 })
            {
                await page.SetViewportSizeAsync(width, 800);
                Assert.False(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth > innerWidth"));
                Assert.True(await page.GetByRole(AriaRole.Link, new() { Name = "Bảng giá" }).First.IsVisibleAsync());
                await page.EvaluateAsync("window.scrollTo(0, 900)");
                Assert.True(await page.EvaluateAsync<bool>("window.scrollY > 0"));
                await page.EvaluateAsync("window.scrollTo(0, 0)");
            }
            await page.SetViewportSizeAsync(390, 800);
            await page.GetByRole(AriaRole.Link, new() { Name = "Bảng giá" }).First.ClickAsync();
            await page.GetByRole(AriaRole.Heading, new() { Name = "Bắt đầu rẻ, không khóa thiết bị." }).WaitForAsync();
            await page.GetByText("Chưa có ứng dụng thu ngân offline trên điện thoại/tablet", new() { Exact = false }).WaitForAsync();
            await AssertPricingCardsAsync(page);
            foreach (var width in new[] { 320, 390, 1440 })
            {
                await page.SetViewportSizeAsync(width, 800);
                Assert.False(await page.EvaluateAsync<bool>("document.documentElement.scrollWidth > innerWidth"));
                await page.EvaluateAsync("window.scrollTo(0, document.body.scrollHeight)");
                Assert.True(await page.EvaluateAsync<bool>("window.scrollY > 0"));
            }
            await page.SetViewportSizeAsync(390, 800);
            await page.Locator(".portal-plan").Nth(1).GetByRole(AriaRole.Link, new() { Name = "Chọn ZANA Lite" }).ClickAsync();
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
            Assert.Contains("status=signed-in", page.Url); // includes selected plan and a session cookie
            await page.GetByText("pilot@example.test").WaitForAsync();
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
            await page.GetByText(PortalCopy.FormatVnd(750_000), new() { Exact = false }).First.WaitForAsync();
            await page.GetByRole(AriaRole.Heading, new() { Name = "Bắt đầu rẻ, không khóa thiết bị." }).WaitForAsync();
            await page.GotoAsync(baseUrl + "/portal");
            await page.GetByRole(AriaRole.Heading, new() { Name = "ZANA chuyển sang thuê bao" }).WaitForAsync();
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
                Assert.Contains(SubscriptionPlanModules.ForCode(plan.Code).Contains(feature.Code) ? "✓ Có" : "— Không", text);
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
