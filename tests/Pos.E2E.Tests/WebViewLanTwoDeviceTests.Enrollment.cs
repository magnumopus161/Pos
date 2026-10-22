using Microsoft.Playwright;
using NUnit.Framework;

namespace Pos.E2E.Tests;

// Real Server + Client processes. Enrollment is discovery-selected one-tap only: the Client requests,
// the Server operator allows or denies, and no human-visible SRP secret/code/QR exists in either UI.
// PairFixture binds loopback, which production discovery deliberately excludes, so these Windows tests
// use the retained HTTPS endpoint fallback after exercising the discovery surface. Physical WiFi E2E
// below this fixture proves actual candidate discovery and selection.
public sealed partial class WebViewLanTwoDeviceTests
{
    private const string EnrollmentReset = "--e2e-reset-lan-enrollment";

    // MAUI SecureStorage is per OS user, so a Client started by an earlier LAN scenario keeps that scenario's durable
    // money/bill intents. Re-pair deliberately refuses to abandon an unconfirmed command, so an enrollment scenario
    // that wants a clean device must clear them explicitly: the blocking is correct product behaviour, not a bug.
    private static readonly string[] CleanClientArguments =
    [
        EnrollmentReset,
        "--e2e-reset-lan-cash-intent",
        "--e2e-reset-lan-checkout-intent",
        "--e2e-reset-lan-bill-edit-intent"
    ];

    private static async Task<WebViewApp> StartUnenrolledClientAsync(PairFixture fixture)
    {
        var client = await WebViewApp.StartAsync(childArguments: CleanClientArguments, executablePath: fixture.ClientExe);
        await client.Page.Locator("#lan-discover").WaitForAsync(new() { Timeout = 45_000 });
        await AssertPairingScreenShapeAsync(client);
        return client;
    }

    private static async Task ResetClientEnrollmentAsync(WebViewApp client)
    {
        try { await client.RestartAsync(childArguments: CleanClientArguments); }
        catch (Exception error) { TestContext.Progress.WriteLine($"Enrollment cleanup restart: {error.GetType().Name}"); }
    }

    private static async Task AssertPairingScreenShapeAsync(WebViewApp client)
    {
        Assert.That(client.Page.Url, Does.Contain("/connect-server"));
        Assert.That(await client.Page.Locator("#username, #password, #lan-server-pin").CountAsync(), Is.Zero,
            "Device enrollment is separate from account login and never asks for a certificate hash.");
        await Assertions.Expect(client.Page.Locator("#lan-discover")).ToBeVisibleAsync();
        // The action stays available with no server chosen: the library Input raises its value on `change`, so a
        // value-gated button would stay dead until the operator clicks elsewhere. The refusal is a field error.
        await Assertions.Expect(client.Page.Locator("#lan-pairing-one-tap")).ToBeEnabledAsync();
    }

    private static async Task OpenSettingsOnServerAsync(PairFixture fixture)
    {
        await fixture.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/settings')");
        await fixture.Server.Page.Locator("#lan-pairing-enabled").WaitForAsync(new() { Timeout = 30_000 });
    }

    private static async Task SelectLoopbackServerAsync(WebViewApp client, PairFixture fixture)
    {
        // Production discovery excludes loopback by design. Exercise the discovery action and then use its documented
        // endpoint fallback solely for this single-PC process harness; no secret/code is entered.
        var discover = client.Page.Locator("#lan-discover");
        // The component runs its own discovery on first render. Wait for that pass to end before clicking, so the
        // busy signal observed below can only be this click's search.
        await Assertions.Expect(discover).ToBeEnabledAsync(new() { Timeout = 45_000 });
        await discover.ClickAsync();
        // The button IS the component's busy signal: it reads "Đang tìm…" and is disabled for exactly as long as a
        // search runs. Observing busy before idle removes the race where the previous enabled state is still on
        // screen when the click is dispatched.
        await Assertions.Expect(discover).ToBeDisabledAsync(new() { Timeout = 30_000 });
        await Assertions.Expect(discover).ToBeEnabledAsync(new() { Timeout = 45_000 });
        await client.Page.Locator("#lan-server-endpoint").FillAsync(fixture.Origin.AbsoluteUri);
        await client.Page.Locator("#lan-server-endpoint").BlurAsync();
        await Assertions.Expect(client.Page.Locator("#lan-server-endpoint")).ToHaveValueAsync(fixture.Origin.AbsoluteUri);
        await Assertions.Expect(client.Page.Locator("#lan-pairing-one-tap")).ToBeEnabledAsync();
    }

    private static async Task RequestOneTapAsync(WebViewApp client, PairFixture fixture)
    {
        await SelectLoopbackServerAsync(client, fixture);
        await client.Page.Locator("#lan-pairing-one-tap").ClickAsync(new() { Timeout = 30_000 });
    }

    private static async Task ApproveAsync(WebViewApp client, PairFixture fixture)
    {
        await RequestOneTapAsync(client, fixture);
        await Assertions.Expect(client.Page.Locator("#lan-pairing-waiting")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        var request = fixture.Server.Page.Locator("#lan-pairing-request");
        await request.WaitForAsync(new() { Timeout = 60_000 });
        Assert.That((await request.InnerTextAsync()).Trim().Length, Is.GreaterThan(0),
            "The approval prompt identifies the requesting device without showing a secret.");
        await fixture.Server.Page.Locator("#lan-pairing-approve").ClickAsync(new() { Timeout = 30_000 });
        await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 60_000 });
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_client_requests_one_tap_and_stays_enrolled_after_operator_allows()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            await ApproveAsync(client, fixture);
            Assert.That(client.Page.Url, Does.Contain("/login"));
            await LoginLanClientAsync(client);
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);

            await client.RestartAsync(childArguments: []);
            await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 45_000 });
            Assert.That(client.Page.Url, Does.Not.Contain("/connect-server"));
            Assert.That(await client.Page.Locator("#lan-discover").CountAsync(), Is.Zero);
        }
        catch { await client.CaptureAsync("lan-enrollment-one-tap-failure"); throw; }
        finally { await ResetClientEnrollmentAsync(client); await client.DisposeAsync(); }
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_client_request_is_refused_when_shop_disables_new_devices()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            await OpenSettingsOnServerAsync(fixture);
            await fixture.Server.Page.Locator("#lan-pairing-enabled").ClickAsync(new() { Timeout = 30_000 });
            await RequestOneTapAsync(client, fixture);
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await AssertPairingScreenShapeAfterSelectionAsync(client);
            Assert.That(await fixture.Server.Page.Locator("#lan-pairing-request").CountAsync(), Is.Zero);
        }
        catch { await client.CaptureAsync("lan-enrollment-one-tap-off-failure"); throw; }
        finally { await ResetClientEnrollmentAsync(client); await client.DisposeAsync(); }
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_operator_denial_does_not_enrol_and_retry_can_be_allowed()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            await RequestOneTapAsync(client, fixture);
            await fixture.Server.Page.Locator("#lan-pairing-request").WaitForAsync(new() { Timeout = 60_000 });
            await fixture.Server.Page.Locator("#lan-pairing-deny").ClickAsync();
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert)).ToContainTextAsync("từ chối", new() { Timeout = 60_000 });
            Assert.That(await client.Page.Locator("#username").CountAsync(), Is.Zero);

            await Task.Delay(3_100); // Product's bounded request debounce.
            await ApproveAsync(client, fixture);
            await LoginLanClientAsync(client);
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False);
        }
        catch { await client.CaptureAsync("lan-enrollment-deny-retry-failure"); throw; }
        finally { await ResetClientEnrollmentAsync(client); await client.DisposeAsync(); }
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_client_explicit_repair_forgets_enrollment_then_requires_new_discovery_and_approval()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            await ApproveAsync(client, fixture);
            await client.Page.Locator("#lan-repair-trigger").ClickAsync();
            await client.Page.Locator("#lan-repair-confirm").ClickAsync();
            await client.Page.Locator("#lan-discover").WaitForAsync(new() { Timeout = 45_000 });
            await AssertPairingScreenShapeAsync(client);

            await client.RestartAsync(childArguments: []);
            await client.Page.Locator("#lan-discover").WaitForAsync(new() { Timeout = 45_000 });
            await ApproveAsync(client, fixture);
            await LoginLanClientAsync(client);
        }
        catch { await client.CaptureAsync("lan-enrollment-repair-failure"); throw; }
        finally { await ResetClientEnrollmentAsync(client); await client.DisposeAsync(); }
    }

    private static async Task AssertPairingScreenShapeAfterSelectionAsync(WebViewApp client)
    {
        Assert.That(client.Page.Url, Does.Contain("/connect-server"));
        Assert.That(await client.Page.Locator("#username, #password").CountAsync(), Is.Zero);
        await Assertions.Expect(client.Page.Locator("#lan-server-endpoint")).Not.ToHaveValueAsync("");
    }
}
