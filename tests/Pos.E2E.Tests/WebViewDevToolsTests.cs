using System.Diagnostics;
using Microsoft.Playwright;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable, Category("WebView"), Category("DevTools")]
public sealed class WebViewDevToolsTests
{
    [TestCase(null, false)]
    [TestCase("--open-devtool", false)]
    [TestCase("--open-devtools", true)]
    public async Task Debug_devtools_are_opt_in_and_published_titlebar_is_styled(string? argument, bool opens)
    {
        var existing = DevToolsHandles();
        await using var app = await WebViewApp.StartAsync(childArguments: argument is null ? [] : [argument]);
        await Expect(app.Page.Locator(".bh-titlebar__icon svg")).ToBeVisibleAsync();
        await Expect(app.Page.Locator("#blazor-error-ui")).ToBeHiddenAsync();
        var layout = await app.Page.Locator(".bh-titlebar__icon svg").BoundingBoxAsync();
        Assert.That(layout, Is.Not.Null);
        Assert.That(layout!.Width, Is.InRange(8f, 32f), "The titlebar icon must not expand across the entire app when its RCL stylesheet is missing.");
        Assert.That(await app.Page.EvaluateAsync<bool>("""
            () => [...document.styleSheets].some(sheet => {
                if (!sheet.href?.endsWith('/_content/BlazorHybrid.TitleBarKit/titlebar.css')) return false;
                try { return [...sheet.cssRules].some(rule => rule.selectorText === '.bh-titlebar'); }
                catch { return false; }
            })
            """), Is.True, "The native WebView must load real titlebar CSS, not just have an executable that stays alive.");
        if (opens)
        {
            var watch = Stopwatch.StartNew();
            while (!DevToolsHandles().Except(existing).Any() && watch.Elapsed < TimeSpan.FromSeconds(10))
                await Task.Delay(100);
            Assert.That(DevToolsHandles().Except(existing).Any(), Is.True, "Explicit opt-in must open a real native DevTools window.");
        }
        else
        {
            Assert.That(DevToolsHandles().Except(existing), Is.Empty, "Normal startup and a misspelled flag must not open DevTools.");
        }
        Directory.CreateDirectory(app.ArtifactDirectory);
        await app.Page.ScreenshotAsync(new() { Path = Path.Combine(app.ArtifactDirectory, "titlebar-and-rendering.png") });
    }

    private static HashSet<nint> DevToolsHandles()
    {
        var handles = new HashSet<nint>();
        foreach (var process in Process.GetProcessesByName("msedgewebview2"))
        {
            using (process)
            {
                try
                {
                    if (process.MainWindowTitle.StartsWith("DevTools - 0.0.0.1/", StringComparison.Ordinal))
                        handles.Add(process.MainWindowHandle);
                }
                catch (InvalidOperationException) { }
            }
        }
        return handles;
    }
}
