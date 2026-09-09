using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;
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
        await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Dùng thử");
        await Expect(Page.Locator("#distribution-status")).ToContainTextAsync("Stable");

        var now = DateTimeOffset.UtcNow;
        var envelope = SignedEnvelopeVerifier.SignForTesting(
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
    public async Task Expired_signed_license_blocks_new_sale_but_keeps_support_available()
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
        var envelope = SignedEnvelopeVerifier.SignForTesting(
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
            await Navigate("/");
            await Expect(Page.Locator("#license-sale-blocked")).ToBeVisibleAsync();
            await Expect(Page.Locator("button[data-target='product-configurator']").Filter(new() { HasText = "License gate E2E" })).ToBeDisabledAsync();
            await Navigate("/support");
            await Expect(Page.Locator("#distribution-status")).ToBeVisibleAsync();
        }
        finally { File.Delete(licensePath); }
    }
}
