using Microsoft.Playwright;
using NUnit.Framework;

namespace Pos.E2E.Tests;

/// <summary>Separates manual endpoint HTTPS reachability from UDP discovery. Never discovery acceptance.</summary>
[TestFixture, NonParallelizable]
[Category("WebView"), Category("PhysicalAndroid"), Category("LanWifiDiagnostic")]
public sealed class WebViewPhysicalAndroidWifiDiagnosticTests
{
    public static IEnumerable<TestCaseData> Devices() => PhysicalAndroidApp.RequestedSerials.Select((serial, index) =>
        new TestCaseData(serial).SetName("{m}_device" + (index + 1)));

    /// <summary>
    /// Measures actual UDP discovery delivery on the real WLAN across repeated searches with the page's own button, and
    /// records whether the Windows responder socket exists. Counters only; no addresses are written to evidence.
    /// </summary>
    [TestCaseSource(nameof(Devices))]
    public async Task Discovery_delivery_over_real_WLAN_is_measured_across_repeated_searches(string serial)
    {
        Assert.That(Environment.GetEnvironmentVariable("POS_E2E_ANDROID_TRANSPORT"), Is.EqualTo("wifi"));
        await using var fixture = await PhysicalAndroidLanFixture.CreateAsync();
        var client = await fixture.AddClientAsync(serial);
        var responderListening = System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties()
            .GetActiveUdpListeners().Any(l => l.Port == 45873 && l.Address.ToString() == fixture.Origin.Host);
        const int attempts = 12;
        var matched = 0; var anyCandidate = 0;
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            var button = client.Page.Locator("#lan-discover");
            await Assertions.Expect(button).ToBeEnabledAsync(new() { Timeout = 15_000 });
            await button.ClickAsync();
            await Task.Delay(3_800); // discovery deadline is 3 s
            var candidates = client.Page.Locator("[data-testid='lan-server-candidate']");
            if (await candidates.CountAsync() > 0) anyCandidate++;
            if (await candidates.Filter(new() { HasText = fixture.Origin.Host }).CountAsync() > 0) matched++;
        }
        var summary = $"responderListeningOnServerAddress={responderListening};attempts={attempts};anyCandidate={anyCandidate};expectedServerCandidate={matched}\n";
        var path = Path.Combine(client.EvidenceDirectory, "discovery-delivery.txt");
        await File.WriteAllTextAsync(path, summary);
        TestContext.AddTestAttachment(path);
        TestContext.Progress.WriteLine("DISCOVERY-DELIVERY " + summary.Trim());
        Assert.That(responderListening, Is.True, "Windows responder socket must exist on the Server address.");
        Assert.That(matched, Is.GreaterThan(0), "No discovery search reached the expected Server across all attempts.");
    }

    [TestCaseSource(nameof(Devices))]
    public async Task Manual_endpoint_pairs_and_pays_over_real_WLAN_without_claiming_discovery(string serial)
    {
        Assert.That(Environment.GetEnvironmentVariable("POS_E2E_ANDROID_TRANSPORT"), Is.EqualTo("wifi"),
            "Diagnostic requires real WLAN, not a USB reverse fallback.");
        await using var fixture = await PhysicalAndroidLanFixture.CreateAsync();
        Assert.That(fixture.UsbTransport, Is.False);
        var client = await fixture.AddClientAsync(serial); // Verifies WLAN route and absence of a reverse tunnel.
        // Existing operator UI still performs the one-tap exchange and Server approval; no pin/trust injection.
        await client.Page.Locator("#lan-server-endpoint").FillAsync(fixture.Origin.AbsoluteUri);
        await client.Page.Locator("#lan-server-endpoint").BlurAsync();
        await Assertions.Expect(client.Page.Locator("#lan-pairing-one-tap")).ToBeEnabledAsync();
        await client.Page.Locator("#lan-pairing-one-tap").ClickAsync();
        await fixture.Server.Page.Locator("#lan-pairing-request").WaitForAsync(new() { Timeout = 60_000 });
        await fixture.Server.Page.Locator("#lan-pairing-approve").ClickAsync();
        await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 60_000 });
        await PhysicalAndroidLanFixture.LoginAsync(client);
        var code = await PhysicalAndroidLanFixture.SellCashAsync(client);
        await fixture.AssertCashAsync(code);
        Assert.That(fixture.Count("orders"), Is.EqualTo(1));
        await client.AssertNoLocalDatabaseAsync();
        await Assertions.Expect(client.Page.Locator("#blazor-error-ui")).Not.ToBeVisibleAsync();
        client.AssertNoRendererErrors();
        await client.CaptureAsync("manual-endpoint-wlan-diagnostic-not-discovery");
    }
}
