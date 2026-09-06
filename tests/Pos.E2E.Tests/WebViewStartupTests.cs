using System.Diagnostics;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable, Category("WebView")]
public sealed class WebViewStartupTests
{
    [Test]
    public async Task Fresh_profile_start_reaches_interactive_setup_without_document_reload()
    {
        // A new process, database and WebView profile; OS disk caches are not flushed.
        var watch = Stopwatch.StartNew();
        await using var app = await WebViewApp.StartAsync();
        var page = app.Page;
        await Expect(page.Locator("#password")).ToBeVisibleAsync();
        await page.Locator("#password").FillAsync("Startup-probe-123!");
        TestContext.Progress.WriteLine($"Fresh-profile launch to interactive setup: {watch.ElapsedMilliseconds} ms (includes CDP/automation; warm OS caches possible)");
        var navigation = await page.EvaluateAsync<string>("() => performance.getEntriesByType('navigation')[0]?.type ?? 'missing'");
        Assert.That(navigation, Is.EqualTo("navigate"), "Startup redirects must not reload the WebView document.");
        await Expect(page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
        TestContext.Progress.WriteLine(await page.EvaluateAsync<string>("""
            () => JSON.stringify({
                navigation: performance.getEntriesByType('navigation').map(n => ({domContentLoaded: n.domContentLoadedEventEnd, load: n.loadEventEnd})),
                slowResources: performance.getEntriesByType('resource').sort((a,b) => b.duration-a.duration).slice(0,5).map(r => ({name:r.name, duration:r.duration}))
            })
            """));
    }
}
