using Microsoft.Playwright;
using NUnit.Framework;
using Pos.Core;

namespace Pos.E2E.Tests;

// Real Server + Client processes: the Client pairs from its own SEPARATE /connect-server screen using the
// 6-digit code issued on the Server, never by typing a certificate hash, and only then reaches /login.
// Loopback is the only address the harness can bind, so discovery itself is a Core/UDP unit concern;
// these scenarios exercise manual endpoint + OTP over the real pinned HTTPS bootstrap channel.
// Known harness limit: MAUI SecureStorage is per OS user, so every scenario clears the persisted
// enrolment (debug-only --e2e-reset-lan-enrollment) before and after it runs.
public sealed partial class WebViewLanTwoDeviceTests
{
    private const string EnrollmentReset = "--e2e-reset-lan-enrollment";

    private static async Task<WebViewApp> StartUnenrolledClientAsync(PairFixture fixture)
    {
        var client = await WebViewApp.StartAsync(childArguments: [EnrollmentReset], executablePath: fixture.ClientExe);
        await client.Page.Locator("#lan-pairing-code").WaitForAsync(new() { Timeout = 45_000 });
        return client;
    }

    private static async Task ResetClientEnrollmentAsync(WebViewApp client)
    {
        try { await client.RestartAsync(childArguments: [EnrollmentReset]); }
        catch (Exception error) { TestContext.Progress.WriteLine($"Enrollment cleanup restart: {error.GetType().Name}"); }
    }

    private static async Task<string> IssueCodeOnServerAsync(PairFixture fixture)
    {
        await fixture.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/settings')");
        var otp = fixture.Server.Page.Locator("#lan-pairing-otp");
        // A previous issuance may still be displayed; wait for the NEW code instead of reading a stale one.
        var previous = await otp.CountAsync() > 0 ? await otp.InputValueAsync() : null;
        await fixture.Server.Page.Locator("#lan-pairing-issue").ClickAsync(new() { Timeout = 30_000 });
        await otp.WaitForAsync(new() { Timeout = 15_000 });
        if (previous is not null) await Assertions.Expect(otp).Not.ToHaveValueAsync(previous, new() { Timeout = 15_000 });
        var code = await otp.InputValueAsync();
        Assert.That(code, Does.Match("^[0-9]{6}$"), "Server must show a six-digit one-time code.");
        await Assertions.Expect(fixture.Server.Page.GetByLabel("QR ghép máy Client")).ToBeVisibleAsync();
        return code;
    }

    private static async Task SubmitPairingAsync(WebViewApp client, PairFixture fixture, string code, string? endpoint = null)
    {
        await client.Page.Locator("#lan-server-endpoint").FillAsync(endpoint ?? fixture.Origin.AbsoluteUri);
        await client.Page.Locator("#lan-pairing-code").FillAsync(code);
        await client.Page.Locator("#lan-pairing-submit").ClickAsync(new() { Timeout = 30_000 });
    }

    private static async Task AssertPairingScreenShapeAsync(WebViewApp client)
    {
        Assert.That(client.Page.Url, Does.Contain("/connect-server"));
        // The pairing screen never asks for account credentials or a certificate hash.
        Assert.That(await client.Page.Locator("#username").CountAsync(), Is.EqualTo(0));
        Assert.That(await client.Page.Locator("#password").CountAsync(), Is.EqualTo(0));
        Assert.That(await client.Page.Locator("#lan-server-pin").CountAsync(), Is.EqualTo(0));
    }

    private static async Task OpenSettingsOnServerAsync(PairFixture fixture)
    {
        await fixture.Server.Page.EvaluateAsync("() => Blazor.navigateTo('/settings')");
        await fixture.Server.Page.Locator("#lan-pairing-enabled").WaitForAsync(new() { Timeout = 30_000 });
    }

    private static async Task SubmitOneTapAsync(WebViewApp client, PairFixture fixture)
    {
        await client.Page.Locator("#lan-server-endpoint").FillAsync(fixture.Origin.AbsoluteUri);
        await client.Page.Locator("#lan-pairing-one-tap").ClickAsync(new() { Timeout = 30_000 });
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_client_pairs_with_one_tap_after_the_operator_allows_the_device()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            await AssertPairingScreenShapeAsync(client);

            // Nobody reads or types a code and nobody opens a dialog first: asking is what raises the prompt.
            await SubmitOneTapAsync(client, fixture);
            await Assertions.Expect(client.Page.Locator("#lan-pairing-waiting")).ToBeVisibleAsync(new() { Timeout = 30_000 });

            var request = fixture.Server.Page.Locator("#lan-pairing-request");
            await request.WaitForAsync(new() { Timeout = 60_000 });
            Assert.That((await request.InnerTextAsync()).Trim().Length, Is.GreaterThan(0), "The device name must identify the asking machine.");
            Assert.That(await fixture.Server.Page.Locator("#lan-pairing-otp").CountAsync(), Is.EqualTo(0), "One-tap must not display a code.");
            await fixture.Server.Page.Locator("#lan-pairing-approve").ClickAsync(new() { Timeout = 30_000 });

            // The client completes the same SRP proof and lands on the shared login screen, enrolled.
            await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 60_000 });
            Assert.That(client.Page.Url, Does.Contain("/login"));
            Assert.That(await client.Page.Locator("#lan-server-pin").CountAsync(), Is.EqualTo(0));
            await LoginLanClientAsync(client);
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False, "Client must not own business SQLite.");

            // Enrolment is durable: a restart without arguments never shows the pairing screen again.
            await client.RestartAsync(childArguments: []);
            await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 45_000 });
            Assert.That(client.Page.Url, Does.Not.Contain("/connect-server"));
        }
        catch { await client.CaptureAsync("lan-enrollment-one-tap-failure"); throw; }
        finally
        {
            await ResetClientEnrollmentAsync(client);
            await client.DisposeAsync();
        }
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_client_one_tap_is_refused_when_the_shop_switches_pairing_off()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            await OpenSettingsOnServerAsync(fixture);
            await fixture.Server.Page.Locator("#lan-pairing-enabled").ClickAsync(new() { Timeout = 30_000 });
            await Assertions.Expect(fixture.Server.Page.Locator("#lan-pairing-waiting")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
            await SubmitOneTapAsync(client, fixture);

            // Switched off: the client is told to ask the shop, no prompt is raised and nothing is enrolled.
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await AssertPairingScreenShapeAsync(client);
            Assert.That(await fixture.Server.Page.Locator("#lan-pairing-request").CountAsync(), Is.EqualTo(0));
            Assert.That(await fixture.Server.Page.Locator("#lan-pairing-otp").CountAsync(), Is.EqualTo(0));
        }
        catch { await client.CaptureAsync("lan-enrollment-one-tap-off-failure"); throw; }
        finally
        {
            await ResetClientEnrollmentAsync(client);
            await client.DisposeAsync();
        }
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_client_pairs_with_one_time_code_on_a_separate_screen_then_logs_in_and_stays_enrolled()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            await AssertPairingScreenShapeAsync(client);
            var code = await IssueCodeOnServerAsync(fixture);
            await SubmitPairingAsync(client, fixture, code);

            // Pairing leads to the account login screen, which no longer carries endpoint or hash fields.
            await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 45_000 });
            Assert.That(client.Page.Url, Does.Contain("/login"));
            Assert.That(await client.Page.Locator("#lan-server-endpoint").CountAsync(), Is.EqualTo(0));
            Assert.That(await client.Page.Locator("#lan-server-pin").CountAsync(), Is.EqualTo(0));
            await LoginLanClientAsync(client);
            Assert.That(File.Exists(Path.Combine(client.DataDirectory, "pos.db3")), Is.False, "Client must not own business SQLite.");

            // Restart without any enrolment argument: the device stays paired and goes straight to login.
            await client.RestartAsync(childArguments: []);
            await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 45_000 });
            Assert.That(client.Page.Url, Does.Not.Contain("/connect-server"));

            // The issuance was single-use: the same code cannot pair another unenrolled device.
            await ResetClientEnrollmentAsync(client);
            await client.Page.Locator("#lan-pairing-code").WaitForAsync(new() { Timeout = 45_000 });
            await SubmitPairingAsync(client, fixture, code);
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await AssertPairingScreenShapeAsync(client);
        }
        catch { await client.CaptureAsync("lan-enrollment-otp-failure"); throw; }
        finally
        {
            await ResetClientEnrollmentAsync(client);
            await client.DisposeAsync();
        }
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_client_can_deliberately_forget_the_server_and_pair_again_with_a_new_code()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            await SubmitPairingAsync(client, fixture, await IssueCodeOnServerAsync(fixture));
            await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 45_000 });

            // Re-pair is an explicit, confirmed action on the login screen; it is not offered on /connect-server.
            await client.Page.Locator("#lan-repair-trigger").ClickAsync();
            await client.Page.Locator("#lan-repair-confirm").ClickAsync();
            await client.Page.Locator("#lan-pairing-code").WaitForAsync(new() { Timeout = 45_000 });
            await AssertPairingScreenShapeAsync(client);
            await client.RestartAsync(childArguments: []);
            await client.Page.Locator("#lan-pairing-code").WaitForAsync(new() { Timeout = 45_000 });

            await SubmitPairingAsync(client, fixture, await IssueCodeOnServerAsync(fixture));
            await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 45_000 });
            await LoginLanClientAsync(client);
        }
        catch { await client.CaptureAsync("lan-enrollment-repair-failure"); throw; }
        finally
        {
            await ResetClientEnrollmentAsync(client);
            await client.DisposeAsync();
        }
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_client_wrong_code_does_not_enrol_and_the_real_code_still_works()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            var code = await IssueCodeOnServerAsync(fixture);
            var wrong = code == "000000" ? "000001" : "000000";
            await SubmitPairingAsync(client, fixture, wrong);
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await AssertPairingScreenShapeAsync(client);
            // A restart proves nothing was persisted by the failed attempt.
            await client.RestartAsync(childArguments: []);
            await client.Page.Locator("#lan-pairing-code").WaitForAsync(new() { Timeout = 45_000 });

            await SubmitPairingAsync(client, fixture, code);
            await client.Page.Locator("#username").WaitForAsync(new() { Timeout = 45_000 });
        }
        catch { await client.CaptureAsync("lan-enrollment-wrong-code-failure"); throw; }
        finally
        {
            await ResetClientEnrollmentAsync(client);
            await client.DisposeAsync();
        }
    }

    [Test]
    [Category("LanEnrollment")]
    public async Task Windows_client_cannot_use_a_code_the_operator_cancelled_or_an_unreachable_server()
    {
        await using var fixture = await PairFixture.CreateAsync();
        var client = await StartUnenrolledClientAsync(fixture);
        try
        {
            var code = await IssueCodeOnServerAsync(fixture);
            await fixture.Server.Page.GetByRole(AriaRole.Button, new() { Name = "Hủy mã ghép" }).ClickAsync();
            await Assertions.Expect(fixture.Server.Page.Locator("#lan-pairing-otp")).ToHaveCountAsync(0);
            await SubmitPairingAsync(client, fixture, code);
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await AssertPairingScreenShapeAsync(client);

            // A closed private port is reported without sending anything or persisting an endpoint.
            await SubmitPairingAsync(client, fixture, code, $"https://127.0.0.1:{FreePort()}/");
            await Assertions.Expect(client.Page.GetByRole(AriaRole.Alert)).ToBeVisibleAsync(new() { Timeout = 30_000 });
            await SubmitPairingAsync(client, fixture, code, "https://8.8.8.8:8443/");
            await Assertions.Expect(client.Page.Locator("[role=alert], [data-slot=field-error]").First).ToBeVisibleAsync();
            await client.RestartAsync(childArguments: []);
            await client.Page.Locator("#lan-pairing-code").WaitForAsync(new() { Timeout = 45_000 });
        }
        catch { await client.CaptureAsync("lan-enrollment-cancel-failure"); throw; }
        finally
        {
            await ResetClientEnrollmentAsync(client);
            await client.DisposeAsync();
        }
    }
}
