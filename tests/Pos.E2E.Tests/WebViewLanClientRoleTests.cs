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
    public async Task Unenrolled_client_starts_at_login_and_creates_no_local_pos_database()
    {
        await using var app = await WebViewApp.StartAsync();
        await app.Page.Locator("[data-login-input='start']").WaitForAsync(new LocatorWaitForOptions { Timeout = 15_000 });
        Assert.That(File.Exists(Path.Combine(app.DataDirectory, "pos.db3")), Is.False);
        Assert.That(Directory.Exists(app.DataDirectory) && Directory.EnumerateFiles(app.DataDirectory, "*.db*", SearchOption.AllDirectories).Any(), Is.False);
    }
}
