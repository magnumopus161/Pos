using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
using Pos.Tests;
using Pos.Data;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture]
public sealed class WebViewDistributionTests : WebViewFeatureFixture
{
    [Test]
    public async Task Signed_license_import_and_distribution_status_survive_restart()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var environment = new Dictionary<string, string>
        {
            ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem(),
            ["POS_RELEASE_CHANNEL"] = "Stable"
        };
        await StartWithEnvironment("/support", environment);
        await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Không yêu cầu bản quyền");
        await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Stable");

        var now = DateTimeOffset.UtcNow;
        var envelope = TestSignedEnvelopeSigner.Sign(
            new LicenseEntitlement("shop-e2e", "Standard", now.AddDays(-1), now.AddDays(45), 14), signer);
        var licensePath = Path.Combine(TestContext.CurrentContext.WorkDirectory, "active-" + Guid.NewGuid().ToString("N") + ".bblicense");
        await File.WriteAllTextAsync(licensePath, JsonSerializer.Serialize(envelope));
        try
        {
            await Page.Locator("#distribution-license-file").SetInputFilesAsync(licensePath);
            var importButton = Page.Locator("#distribution-import-license");
            await Expect(importButton).ToBeEnabledAsync();
            await importButton.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Hoạt động");
            await App.RestartAsync();
            await Login();
            await OpenShift();
            await Navigate("/support");
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Hoạt động");
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("1.0");
        }
        finally { File.Delete(licensePath); }
    }

    [Test]
    public async Task Signed_subscription_tiers_never_hide_links_or_deny_direct_routes_on_desktop_and_mobile()
    {
        // Licence enforcement removed (owner decision 2026-10-26): every imported tier keeps every
        // permitted, toggle-enabled module visible and reachable; the import itself is still verified.
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await StartWithEnvironment("/support", new Dictionary<string, string>
        {
            ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem()
        });
        // Inventory is off by default; turn its independent store toggle on so the
        // inventory link reflects tier handling, not toggle state.
        await Navigate("/settings");
        await Page.GetByRole(AriaRole.Switch, new() { Name = "Bật kho nguyên liệu" }).ClickAsync();
        await Button("Lưu tính năng").ClickAsync();
        await Navigate("/support");
        var paths = new List<string>();
        var sidebar = Page.Locator("[aria-label='Điều hướng chính']");
        async Task ImportAsync(SubscriptionTier tier, int sequence)
        {
            var now = DateTimeOffset.UtcNow;
            var entitlement = new LicenseEntitlement("sub-nav-" + sequence, tier.Name,
                now.AddDays(-1).AddMinutes(sequence), now.AddDays(30 + sequence), 7,
                Modules: tier.Modules, LastPaidOrderReference: "SUB-NAV-" + sequence);
            var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"sub-nav-{Guid.NewGuid():N}.bblicense");
            paths.Add(path);
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(TestSignedEnvelopeSigner.Sign(entitlement, signer)));
            await Page.Locator("#distribution-license-file").SetInputFilesAsync(path);
            await Page.Locator("#distribution-import-license").ClickAsync();
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Hoạt động");
        }
        try
        {
            await ImportAsync(SubscriptionPlans.Mini, 0);
            await Expect(sidebar.Locator("a[href='/tables']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/inventory']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/waiter-devices']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/kitchen']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/orders']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/support']")).ToHaveCountAsync(1);
            await Navigate("/menu-management");
            await CreateProduct();
            await Navigate("/");
            await AddToCart();
            await Expect(Page.Locator("#license-sale-blocked")).ToHaveCountAsync(0);
            await Expect(Page.Locator("button[data-target='customer-lookup']")).ToHaveCountAsync(1);
            await Expect(Button("Gửi bar/bếp")).ToHaveCountAsync(1);
            await Page.Locator("button[data-target='discounts-promotions']").ClickAsync();
            await Expect(Page.Locator("#coupon-code")).ToHaveCountAsync(1);
            await Expect(Page.Locator("#loyalty-points")).ToHaveCountAsync(1);
            await Button(Dialog("discounts-promotions"), "Đóng").ClickAsync();
            await Navigate("/tables");
            await Expect(Page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/tables$"));
            await Navigate("/support");
            await ImportAsync(SubscriptionPlans.Lite, 1);
            await Expect(sidebar.Locator("a[href='/tables']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/promotions']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/waiter-devices']")).ToHaveCountAsync(1);
            await ImportAsync(SubscriptionPlans.Standard, 2);
            await Expect(sidebar.Locator("a[href='/waiter-devices']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/self-orders']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/inventory']")).ToHaveCountAsync(1);
            await Page.SetViewportSizeAsync(390, 800);
            // Mobile navigation is the /functions launcher (bottom bar tab), which follows the same rules.
            await Page.Locator(".pos-bottom-nav [data-slot='floating-dock-desktop'] a[data-nav-tab='/functions']").ClickAsync();
            await Expect(Page.Locator("a[data-feature-tile='/waiter-devices']")).ToHaveCountAsync(1);
            await Expect(Page.Locator("a[data-feature-tile='/inventory']")).ToHaveCountAsync(1);
            await Navigate("/support");
            await ImportAsync(SubscriptionPlans.ProFnb, 3);
            await Expect(sidebar.Locator("a[href='/inventory']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/branch-reports']")).ToHaveCountAsync(1);
            await Expect(sidebar.Locator("a[href='/kitchen']")).ToHaveCountAsync(1);
            await App.RestartAsync();
            await Login();
            await OpenShift();
            var restartedSidebar = Page.Locator("[aria-label='Điều hướng chính']");
            await Expect(restartedSidebar.Locator("a[href='/inventory']")).ToHaveCountAsync(1);
            await Expect(restartedSidebar.Locator("a[href='/kitchen']")).ToHaveCountAsync(1);
        }
        finally { foreach (var path in paths) File.Delete(path); }
    }

    [Test]
    public async Task Invalid_license_retry_and_downgrade_keep_last_verified_entitlement_after_restart()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await StartWithEnvironment("/support", new Dictionary<string, string>
        {
            ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem()
        });
        var import = Page.Locator("#distribution-import-license");
        await Expect(import).ToBeDisabledAsync(); // No file: no partial import.
        await Expect(Page.Locator("#distribution-download-update")).ToHaveCountAsync(0);
        await Page.Locator("#distribution-check-update").ClickAsync();
        await Expect(Page.Locator("#distribution-download-update")).ToHaveCountAsync(0); // No update channel configured.
        await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Không yêu cầu bản quyền");
        var now = DateTimeOffset.UtcNow;
        var active = TestSignedEnvelopeSigner.Sign(
            new LicenseEntitlement("us20-verified", "Standard", now.AddDays(-1), now.AddDays(45), 14), signer);
        var downgrade = TestSignedEnvelopeSigner.Sign(
            new LicenseEntitlement("us20-older", "Standard", now.AddDays(-2), now.AddDays(30), 14), signer);
        var invalidDates = TestSignedEnvelopeSigner.Sign(
            new LicenseEntitlement("us20-invalid", "Standard", now.AddDays(-2), now.AddDays(-3), 14), signer);
        var paths = new List<string>();
        async Task UploadAsync(string name, string content)
        {
            var path = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"us20-{name}-{Guid.NewGuid():N}.bblicense");
            paths.Add(path);
            await File.WriteAllTextAsync(path, content);
            await Page.Locator("#distribution-license-file").SetInputFilesAsync(path);
            await Expect(import).ToBeEnabledAsync();
            await import.ClickAsync();
        }
        try
        {
            await UploadAsync("empty", "");
            await Expect(Page.GetByText("File bản quyền trống.")).ToBeVisibleAsync();
            await Expect(Page.Locator("#distribution-license-file")).ToHaveAttributeAsync("aria-invalid", "true");
            await UploadAsync("bad-json", "not JSON");
            await Expect(Page.GetByText("File bản quyền không đúng định dạng JSON.")).ToBeVisibleAsync();
            await UploadAsync("oversize", new string('a', 64 * 1024 + 1));
            // BrowserFile may reject the oversized stream before its metadata is available to Blazor.
            await Expect(Page.Locator("[data-slot='field-error']")).ToContainTextAsync("64 KB");
            await Expect(Page.Locator("#distribution-license-file")).ToHaveAttributeAsync("aria-invalid", "true");
            await UploadAsync("tampered", JsonSerializer.Serialize(active with { Payload = Convert.ToBase64String("tampered"u8) }));
            await Expect(Page.GetByText("Chữ ký", new() { Exact = false })).ToBeVisibleAsync();
            await Expect(Page.Locator("#distribution-license-file")).ToHaveAttributeAsync("aria-invalid", "true");
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Không yêu cầu bản quyền");

            await UploadAsync("active", JsonSerializer.Serialize(active));
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Hoạt động");
            await Expect(Page.Locator("#local-store-identity")).ToContainTextAsync("us20-verified");
            await Expect(import).ToBeDisabledAsync(); // Successful import consumes the selected file.

            await UploadAsync("invalid-dates", JsonSerializer.Serialize(invalidDates));
            await Expect(Page.GetByText("Nội dung bản quyền không hợp lệ.")).ToBeVisibleAsync();
            await UploadAsync("downgrade", JsonSerializer.Serialize(downgrade));
            await Expect(Page.GetByText("Không thể hạ cấp bản quyền đã xác minh.")).ToBeVisibleAsync();
            await Expect(Page.Locator("#local-store-identity")).ToContainTextAsync("us20-verified");

            // Dispatch two submit events in the same browser task, before Blazor can disable the control.
            // The same signed entitlement must be safe whether the handler runs once or twice.
            var retryPath = Path.Combine(TestContext.CurrentContext.WorkDirectory, $"us20-double-{Guid.NewGuid():N}.bblicense");
            paths.Add(retryPath);
            await File.WriteAllTextAsync(retryPath, JsonSerializer.Serialize(active));
            await Page.Locator("#distribution-license-file").SetInputFilesAsync(retryPath);
            await Expect(import).ToBeEnabledAsync();
            await Page.EvaluateAsync("() => { const button = document.getElementById('distribution-import-license'); button.click(); button.click(); }");
            await Expect(import).ToBeDisabledAsync();
            await Expect(Page.Locator("#local-store-identity")).ToContainTextAsync("us20-verified");
            await App.RestartAsync();
            await Login();
            await OpenShift();
            await Navigate("/support");
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Hoạt động");
            await Expect(Page.Locator("#local-store-identity")).ToContainTextAsync("us20-verified");
            await Expect(Page.Locator("#distribution-import-license")).ToBeDisabledAsync();
            await Navigate("/orders");
            await Expect(Page.Locator("tbody tr")).ToHaveCountAsync(0);
        }
        finally { foreach (var path in paths) File.Delete(path); }
    }

    [Test]
    public async Task Unavailable_update_endpoint_remains_uninstallable_after_restart_and_retry()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await StartWithEnvironment("/support", new Dictionary<string, string>
        {
            ["POS_UPDATE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem(),
            ["POS_UPDATE_MANIFEST_URI"] = "https://127.0.0.1:1/pos-e2e-no-update"
        });
        async Task CheckUnavailableAsync()
        {
            await Page.Locator("#distribution-check-update").ClickAsync();
            await Expect(Page.GetByRole(AriaRole.Alert).Last).ToBeVisibleAsync();
            await Expect(Page.Locator("#distribution-download-update")).ToHaveCountAsync(0);
            await Expect(Page.Locator("#distribution-update-package")).ToHaveCountAsync(0);
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Không yêu cầu bản quyền");
        }
        await CheckUnavailableAsync();
        await App.RestartAsync();
        await Login();
        await OpenShift();
        await Navigate("/support");
        await CheckUnavailableAsync();
    }

    [Test]
    public async Task Expired_signed_license_is_shown_but_never_blocks_a_new_sale()
    {
        using var signer = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        await StartWithEnvironment("/menu-management", new Dictionary<string, string>
        {
            ["POS_LICENSE_PUBLIC_KEY_PEM"] = signer.ExportSubjectPublicKeyInfoPem()
        });
        await new SqliteProductStore(Path.Combine(App.DataDirectory, "pos.db3"))
            .SaveAsync(new Product("license-gate-e2e", "License gate E2E", 50_000m, "E2E"));
        await Navigate("/support");
        await Expect(Page.Locator("#distribution-status")).ToBeVisibleAsync();

        var now = DateTimeOffset.UtcNow;
        var envelope = TestSignedEnvelopeSigner.Sign(
            new LicenseEntitlement("expired-shop", "Standard", now.AddDays(-60), now.AddDays(-30), 14), signer);
        var licensePath = Path.Combine(TestContext.CurrentContext.WorkDirectory, "expired-" + Guid.NewGuid().ToString("N") + ".bblicense");
        await File.WriteAllTextAsync(licensePath, JsonSerializer.Serialize(envelope));
        try
        {
            await Page.Locator("#distribution-license-file").SetInputFilesAsync(licensePath);
            var importButton = Page.Locator("#distribution-import-license");
            await Expect(importButton).ToBeEnabledAsync();
            await importButton.FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Hết hạn");
            // Licence enforcement removed (owner decision 2026-10-26): the expired state is informational.
            await Navigate("/");
            await Expect(Page.Locator("#license-sale-blocked")).ToHaveCountAsync(0);
            await Expect(Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = "License gate E2E" })).ToBeEnabledAsync();
            await Navigate("/support");
            await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Hết hạn");
            await Expect(Page.Locator("#distribution-status")).ToBeVisibleAsync();
        }
        finally { File.Delete(licensePath); }
    }
}
