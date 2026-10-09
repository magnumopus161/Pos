using Microsoft.Playwright;
using NUnit.Framework;

namespace Pos.E2E.Tests;

[TestFixture]
[Category("WebView")]
[Category("LanClient")]
[NonParallelizable]
public sealed class WebViewLanClientRoleTests
{
    [Test]
    public async Task Unenrolled_client_starts_at_the_pairing_screen_and_creates_no_local_pos_database()
    {
        // This fixture is the LanClient role: say so explicitly. Relying on the default path made it launch whatever
        // POS_E2E_APP_PATH pointed at (the Local build in the LAN suite), which shows first-run setup, not the Client.
        var clientExe = Environment.GetEnvironmentVariable("POS_E2E_LAN_CLIENT_APP_PATH");
        if (string.IsNullOrWhiteSpace(clientExe) || !File.Exists(clientExe))
            Assert.Ignore("Set POS_E2E_LAN_CLIENT_APP_PATH to a fresh immutable LanClient build.");
        await using var app = await WebViewApp.StartAsync(childArguments: ["--e2e-reset-lan-enrollment"], executablePath: clientExe);
        // An unenrolled Client's entry point is discovery + one-tap approval; no code/QR enrollment UI exists.
        await app.Page.Locator("#lan-discover").WaitForAsync(new LocatorWaitForOptions { Timeout = 30_000 });
        // The one-tap action stays available with nothing selected (the library Input raises its value on `change`,
        // so a value-gated button would stay dead until blur); being on this screen at all is what this asserts.
        await Assertions.Expect(app.Page.Locator("#lan-pairing-one-tap")).ToBeVisibleAsync();
        Assert.That(await app.Page.Locator("[data-login-input='start']").CountAsync(), Is.Zero);
        Assert.That(File.Exists(Path.Combine(app.DataDirectory, "pos.db3")), Is.False);
        Assert.That(Directory.Exists(app.DataDirectory) && Directory.EnumerateFiles(app.DataDirectory, "*.db*", SearchOption.AllDirectories).Any(), Is.False);
    }
}
