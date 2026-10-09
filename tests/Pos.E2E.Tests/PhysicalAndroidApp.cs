using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Pos.E2E.Tests;

/// <summary>A real, disposable LanClient APK. Never invokes clear/uninstall or touches another package.</summary>
public sealed class PhysicalAndroidApp : IAsyncDisposable
{
    public const string ApplicationId = "com.beansandbills.pos.lane2e";
    public const string DefaultAdb = @"C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe";
    private readonly string _adb;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private int _forwardPort;
    private string? _component;
    private string? _pid;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _events = new();
    public string Serial { get; }
    public IPage Page { get; private set; } = null!;
    public string EvidenceDirectory { get; }
    private PhysicalAndroidApp(string serial, string adb)
    {
        if (!Regex.IsMatch(serial, "^[A-Za-z0-9._:-]+$")) throw new ArgumentException("Invalid explicit ADB serial.");
        Serial = serial; _adb = adb;
        EvidenceDirectory = Path.Combine(TestContext.CurrentContext.WorkDirectory, "physical-android-artifacts",
            TestContext.CurrentContext.Test.ID + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(EvidenceDirectory);
    }

    public static string[] RequestedSerials => (Environment.GetEnvironmentVariable("POS_E2E_ANDROID_SERIALS") ??
        Environment.GetEnvironmentVariable("POS_E2E_ANDROID_SERIAL") ?? "10HBCA0DT4001KH")
        .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();

    public static async Task<PhysicalAndroidApp> StartAsync(string serial)
    {
        if (Environment.GetEnvironmentVariable("POS_RUN_WEBVIEW_E2E") != "1")
            Assert.Ignore("Physical Android E2E requires POS_RUN_WEBVIEW_E2E=1.");
        var apk = Environment.GetEnvironmentVariable("POS_E2E_ANDROID_APK_PATH");
        var adb = Environment.GetEnvironmentVariable("POS_E2E_ADB_PATH") ?? DefaultAdb;
        if (string.IsNullOrWhiteSpace(apk) || !File.Exists(apk) || !File.Exists(adb) || !Path.IsPathFullyQualified(adb))
            Assert.Fail("Provide existing POS_E2E_ANDROID_APK_PATH and absolute POS_E2E_ADB_PATH.");
        var app = new PhysicalAndroidApp(serial, adb);
        try
        {
            // Inspect APK identity BEFORE adb install. Filename identity is not a security boundary.
            var aapt = Environment.GetEnvironmentVariable("POS_E2E_AAPT_PATH");
            if (string.IsNullOrWhiteSpace(aapt))
            {
                var sdk = Directory.GetParent(Path.GetDirectoryName(adb)!)!.FullName;
                var tools = Path.Combine(sdk, "build-tools");
                aapt = Directory.Exists(tools) ? Directory.EnumerateFiles(tools, "aapt.exe", SearchOption.AllDirectories)
                    .OrderByDescending(x => x, StringComparer.Ordinal).FirstOrDefault() : null;
            }
            if (aapt is null || !File.Exists(aapt)) throw new FileNotFoundException("Set POS_E2E_AAPT_PATH to SDK aapt.exe.");
            var badging = await RunAsync(aapt, ["dump", "badging", Path.GetFullPath(apk!)]);
            ValidateApkBadging(badging);
            if ((await app.AdbAsync("get-state")).Trim() != "device") throw new InvalidOperationException("Selected physical device is not online/authorized.");
            if ((await app.AdbAsync("shell", "getprop", "ro.kernel.qemu")).Trim() == "1")
                throw new InvalidOperationException("Physical-device evidence cannot use an emulator.");
            var installed = await app.AdbAsync("install", "-r", Path.GetFullPath(apk!));
            if (!installed.Contains("Success", StringComparison.Ordinal)) throw new InvalidOperationException("Isolated APK install did not succeed.");
            var resolution = await app.AdbAsync("shell", "cmd", "package", "resolve-activity", "--brief", "-a", "android.intent.action.MAIN",
                "-c", "android.intent.category.LAUNCHER", ApplicationId);
            app._component = resolution.Split('\n', StringSplitOptions.TrimEntries).LastOrDefault(x => x.StartsWith(ApplicationId + "/", StringComparison.Ordinal));
            if (app._component is null) throw new InvalidOperationException("Cannot resolve isolated MAUI launcher component.");
            await File.WriteAllTextAsync(Path.Combine(app.EvidenceDirectory, "identity.txt"),
                "application=" + ApplicationId + "\napk-sha256=" + Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(apk!))) +
                "\nmodel=" + (await app.AdbAsync("shell", "getprop", "ro.product.model")).Trim() +
                "\nandroid=" + (await app.AdbAsync("shell", "getprop", "ro.build.version.release")).Trim() + "\nserial=[REDACTED]\n");
            await app.LaunchAndConnectAsync();
            return app;
        }
        catch { await app.DisposeAsync(); throw; }
    }

    internal static void ValidateApkBadging(string badging)
    {
        if (!Regex.IsMatch(badging, "^package: name='" + Regex.Escape(ApplicationId) + "'", RegexOptions.Multiline) ||
            !Regex.IsMatch(badging, "^application-debuggable\\r?$", RegexOptions.Multiline))
            throw new InvalidOperationException("Refusing APK: exact isolated application id and Debug APK required.");
    }

    public Task<string> AdbAsync(params string[] arguments) => RunAsync(_adb, ["-s", Serial, .. arguments]);

    private static async Task<string> RunAsync(string executable, IReadOnlyList<string> arguments, bool allowExitOne = false)
    {
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start Android tooling.");
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        try { await process.WaitForExitAsync(timeout.Token); }
        catch { if (!process.HasExited) process.Kill(entireProcessTree: true); throw; }
        var output = await stdout; _ = await stderr; // Never dump commands, device endpoints or raw diagnostic messages.
        if (process.ExitCode != 0 && !(allowExitOne && process.ExitCode == 1)) throw new InvalidOperationException($"Android tooling {Path.GetFileName(executable)} failed (exit {process.ExitCode}); raw output intentionally withheld.");
        return output;
    }

    private async Task LaunchAndConnectAsync()
    {
        // MainActivity has no launch-options bridge. Extras are real Android intent metadata only;
        // NOT --e2e-bootstrap/--lan-server command line options. Enrollment happens through the UI.
        await AdbAsync("shell", "am", "start", "-W", "-n", _component!, "--es", "pos.e2e.harness", "physical-lan", "--ez", "pos.e2e.synthetic", "true");
        await EventuallyAsync(async () =>
        {
            // pidof exit 1 specifically means no process yet; it is a readiness condition, not an ignored install failure.
            var pid = (await RunAsync(_adb, ["-s", Serial, "shell", "pidof", ApplicationId], allowExitOne: true)).Trim();
            if (!Regex.IsMatch(pid, "^[0-9]+$")) return false;
            var sockets = await AdbAsync("shell", "cat", "/proc/net/unix");
            if (!sockets.Contains("@webview_devtools_remote_" + pid, StringComparison.Ordinal)) return false;
            _pid = pid; return true;
        }, "Isolated Android WebView devtools socket", 60);
        _forwardPort = FreePort();
        await AdbAsync("forward", $"tcp:{_forwardPort}", "localabstract:webview_devtools_remote_" + _pid);
        _playwright = await Playwright.CreateAsync();
        await EventuallyAsync(async () =>
        {
            try
            {
                _browser = await _playwright.Chromium.ConnectOverCDPAsync($"http://127.0.0.1:{_forwardPort}", new() { NoDefaults = true, Timeout = 3_000 });
                return true;
            }
            catch (PlaywrightException) { return false; }
        }, "Android CDP connection", 60);
        await EventuallyAsync(() =>
        {
            var page = _browser!.Contexts.SelectMany(x => x.Pages).FirstOrDefault(x => x.Url.Contains("0.0.0.1", StringComparison.Ordinal));
            if (page is null) return Task.FromResult(false);
            Page = page; return Task.FromResult(true);
        }, "real BlazorWebView page", 60);
        Page.SetDefaultTimeout(30_000);
        // Retain event kinds, not potentially secret-bearing console or exception bodies.
        Page.Console += (_, e) => _events.Enqueue("console." + e.Type + " [message redacted]");
        Page.PageError += (_, _) => _events.Enqueue("pageerror [message redacted]");
        await Page.Locator("#lan-discover, #username, [placeholder='Tìm kiếm sản phẩm...']").First.WaitForAsync(new() { Timeout = 60_000 });
    }

    public async Task RestartAsync()
    {
        await DisconnectAsync();
        await AdbAsync("shell", "am", "force-stop", ApplicationId);
        await LaunchAndConnectAsync(); // No install, clear, pairing reset or intent reset.
    }

    /// <summary>Clears input focus so the Android soft keyboard closes. A focused text input keeps the keyboard
    /// open, which resizes the WebView while Playwright is trying to click something else; the target then keeps
    /// moving and never satisfies the "stable" actionability check (observed on the real vivo V2134).</summary>
    public async Task BlurAsync()
    {
        try
        {
            await Page.EvaluateAsync(
                "() => { const active = document.activeElement; if (active instanceof HTMLElement) active.blur(); }");
        }
        catch (PlaywrightException) { }
        await Task.Delay(300);
    }

    public void AssertNoRendererErrors() => Assert.That(_events.Any(x => x.StartsWith("pageerror", StringComparison.Ordinal)), Is.False,
        "Physical Android WebView emitted a renderer exception; message bodies are redacted in evidence.");

    public async Task AssertNoLocalDatabaseAsync()
    {
        var result = await AdbAsync("shell", "run-as", ApplicationId, "find", ".", "-type", "f");
        var files = result.Split('\n').Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        // The embedded Chromium/WebView profile ships its own SQLite files (observed on the real device:
        // app_webview/Default/declarative_performance_observer.db and -journal). Those belong to the browser, not to
        // the POS. The invariant is that the CLIENT creates no business SQLite authority of its own, so the browser
        // profile directories are excluded while everything else is still checked - including the POS database name
        // wherever it appears.
        static bool IsBrowserProfile(string path) =>
            path.Contains("/app_webview/", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/cache/WebView/", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/.webview/", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("/shared_prefs/", StringComparison.OrdinalIgnoreCase);
        var businessDatabase = @"(?i)(^|/)pos[^/]*\.(db3?|sqlite3?)(-wal|-shm|-journal)?$";
        var anySqlite = @"(?i)\.(db3|sqlite3?)(-wal|-shm|-journal)?$";
        var offenders = files
            .Where(path => Regex.IsMatch(path, businessDatabase) ||
                (!IsBrowserProfile(path) && Regex.IsMatch(path, anySqlite)))
            .ToArray();
        Assert.That(offenders, Is.Empty,
            "LanClient must not create a local business SQLite database: " + string.Join(", ", offenders));
    }

    /// <summary>Explicit physical-screen coordinates; no guessed CSS/status-bar offset conversion.</summary>
    public Task<string> NativeTapAsync(int x, int y)
    {
        if (Environment.GetEnvironmentVariable("POS_E2E_ANDROID_NATIVE_TAPS") != "1")
            throw new InvalidOperationException("Native taps require explicit POS_E2E_ANDROID_NATIVE_TAPS=1 and calibrated screen coordinates.");
        if (x < 0 || y < 0) throw new ArgumentOutOfRangeException(nameof(x));
        return AdbAsync("shell", "input", "tap", x.ToString(System.Globalization.CultureInfo.InvariantCulture), y.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public async Task CaptureAsync(string stage)
    {
        var safe = Regex.Replace(stage, "[^A-Za-z0-9_-]", "_");
        try
        {
            if (Page is not null && !Page.IsClosed)
                await Page.ScreenshotAsync(new() { Path = Path.Combine(EvidenceDirectory, safe + ".png"), FullPage = true,
                    Mask = [Page.Locator("input, textarea, #lan-pairing-request, #lan-pairing-request-name")] });
            if (_pid is not null)
            {
                var logcat = await AdbAsync("logcat", "-d", "--pid=" + _pid, "-v", "brief", "*:W");
                // A generic regex cannot reliably remove every token/PII format. Drop message bodies entirely.
                var metadata = logcat.Split('\n').Select(line => Regex.Match(line, @"^[VDIWEF]/[A-Za-z0-9_. -]+\(\s*\d+\):"))
                    .Where(match => match.Success).Select(match => match.Value + " [message redacted]");
                await File.WriteAllLinesAsync(Path.Combine(EvidenceDirectory, safe + "-logcat.txt"), metadata);
            }
            await File.WriteAllLinesAsync(Path.Combine(EvidenceDirectory, safe + "-browser.txt"), _events);
            foreach (var file in Directory.GetFiles(EvidenceDirectory, safe + "*")) TestContext.AddTestAttachment(file);
            if (stage == "final")
                foreach (var metadata in new[] { "identity.txt", "transport.txt" })
                {
                    var file = Path.Combine(EvidenceDirectory, metadata);
                    if (File.Exists(file)) TestContext.AddTestAttachment(file);
                }
        }
        catch (Exception error) { TestContext.Progress.WriteLine("Physical evidence unavailable: " + error.GetType().Name); }
    }

    public static async Task EventuallyAsync(Func<Task<bool>> predicate, string description, int seconds = 30)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.Elapsed < TimeSpan.FromSeconds(seconds))
        {
            if (await predicate()) return;
            await Task.Delay(250); // Condition polling, not a Blazor NetworkIdle wait.
        }
        throw new TimeoutException(description + " did not become ready.");
    }
    public static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
    private async Task DisconnectAsync()
    {
        // Close the CDP connection before force-stop; never close individual app-owned pages/contexts.
        if (_browser is not null) { await _browser.CloseAsync(); _browser = null; }
        _playwright?.Dispose(); _playwright = null;
        if (_forwardPort != 0)
        {
            // Removing a forward that is already gone (the app died, or the device re-enumerated) exits 1. That is a
            // successful cleanup of a harness-owned rule, not a failed test, so it must not fail the run.
            await RunAsync(_adb, ["-s", Serial, "forward", "--remove", $"tcp:{_forwardPort}"], allowExitOne: true);
            _forwardPort = 0;
        }
    }
    public async ValueTask DisposeAsync()
    {
        try { await CaptureAsync("final"); }
        finally
        {
            try { await DisconnectAsync(); }
            finally { if (_component is not null) await AdbAsync("shell", "am", "force-stop", ApplicationId); }
        }
    }
}
