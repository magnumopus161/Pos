using System.Diagnostics;
using Microsoft.Playwright;
using Pos.Data;
using SQLite;
using NUnit.Framework;
using static Microsoft.Playwright.Assertions;

namespace Pos.E2E.Tests;

[TestFixture, NonParallelizable, Category("WebView")]
public sealed class WebViewStartupTests
{
    [Test]
    public async Task Retired_server_cannot_restart_or_modify_database_after_offline_freeze()
    {
        if (Environment.GetEnvironmentVariable("POS_RUN_WEBVIEW_E2E") != "1")
            Assert.Ignore("Set POS_RUN_WEBVIEW_E2E=1 for a real Windows process test.");
        var root = Path.Combine(Path.GetTempPath(), "pos-webview-e2e", Guid.NewGuid().ToString("N"));
        var data = Path.Combine(root, "data");
        Directory.CreateDirectory(data);
        var database = Path.Combine(data, "pos.db3");
        using (var db = new SQLiteConnection(database))
        {
            db.Execute("CREATE TABLE proof (Value TEXT NOT NULL)");
            db.Execute("INSERT INTO proof VALUES (?)", "handover-test-fixture");
        }
        var originalHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(database)));
        try
        {
            var (receipt, backup) = await LocalHandoverFence.FreezeWithBackupAsync(data, "isolated-target", Path.Combine(root, "transfer"));
            Assert.That(File.Exists(backup), Is.True);
            await using (var stream = File.OpenRead(backup))
                Assert.That(Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream)), Is.EqualTo(receipt.BackupSha256));
            var repo = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var executable = Environment.GetEnvironmentVariable("POS_E2E_APP_PATH") ?? Path.Combine(repo,
                "src", "Pos.App", "bin", "Debug", "net10.0-windows10.0.19041.0", "win-x64", "Pos.App.exe");
            Assert.That(File.Exists(executable), Is.True);
            var start = new ProcessStartInfo(executable) { UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(executable)! };
            start.ArgumentList.Add($"--e2e-data={data}");
            start.Environment["WEBVIEW2_USER_DATA_FOLDER"] = Path.Combine(root, "webview");
            using var process = Process.Start(start)!;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(25));
                await process.WaitForExitAsync(timeout.Token);
                Assert.That(process.ExitCode, Is.Not.EqualTo(0), "A frozen server must refuse startup.");
            }
            finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            Assert.That(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(database))),
                Is.EqualTo(originalHash));
            Assert.That(File.Exists(LocalHandoverFence.MarkerPath(data)), Is.True);
            Assert.That(receipt.Id, Has.Length.EqualTo(32));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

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
