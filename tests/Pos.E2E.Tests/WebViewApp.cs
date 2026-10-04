using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Microsoft.Playwright;
using NUnit.Framework;

namespace Pos.E2E.Tests;

/// <summary>Owns one real MAUI process, SQLite directory and WebView2 profile per test.</summary>
public sealed class WebViewApp : IAsyncDisposable
{
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> _browserLog = new();
    private Process? _process;
    private IPlaywright? _playwright;
    private IBrowser? _browser;
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "pos-webview-e2e", Guid.NewGuid().ToString("N"));
    private readonly bool _preserveDirectory;
    private WebViewApp() { }
    private WebViewApp(string existingDirectory)
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "pos-webview-e2e")) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(existingDirectory);
        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(Path.Combine(fullPath, "data")))
            throw new InvalidOperationException("Recovery requires an existing isolated E2E profile.");
        _directory = fullPath;
        _preserveDirectory = true;
    }
    private IReadOnlyDictionary<string, string> _childEnvironment = new Dictionary<string, string>();
    private IReadOnlyList<string> _childArguments = Array.Empty<string>();
    private string? _executablePath;
    public IPage Page { get; private set; } = null!;
    public string DataDirectory => Path.Combine(_directory, "data");
    public nint MainWindowHandle
    {
        get
        {
            _process?.Refresh();
            return _process?.MainWindowHandle ?? 0;
        }
    }
    public string ArtifactDirectory { get; } = Path.Combine(TestContext.CurrentContext.WorkDirectory, "webview-artifacts",
        DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + TestContext.CurrentContext.Test.ID + "-" + Guid.NewGuid().ToString("N")[..8]);

    public static async Task<WebViewApp> StartAsync(string? mode = null, string route = "/", string? dialog = null,
        IReadOnlyDictionary<string, string>? childEnvironment = null,
        IReadOnlyList<string>? childArguments = null,
        string? executablePath = null)
    {
        if (Environment.GetEnvironmentVariable("POS_RUN_WEBVIEW_E2E") != "1")
            Assert.Ignore("Set POS_RUN_WEBVIEW_E2E=1 to launch the real Windows app and audit WebView2.");

        var app = new WebViewApp
        {
            _childEnvironment = childEnvironment ?? new Dictionary<string, string>(),
            _childArguments = childArguments ?? Array.Empty<string>(),
            _executablePath = executablePath
        };
        try { await app.StartCoreAsync(mode, route, dialog); return app; }
        catch
        {
            var startupDiagnostic = Path.Combine(app.DataDirectory, "e2e-startup-failure.txt");
            if (File.Exists(startupDiagnostic))
            {
                Directory.CreateDirectory(app.ArtifactDirectory);
                var evidence = Path.Combine(app.ArtifactDirectory, "e2e-startup-failure.txt");
                File.Copy(startupDiagnostic, evidence, overwrite: false);
                TestContext.AddTestAttachment(evidence);
            }
            await app.DisposeAsync();
            throw;
        }
    }

    public static async Task<WebViewApp> StartExistingAsync(string existingDirectory,
        IReadOnlyDictionary<string, string>? childEnvironment = null)
    {
        if (Environment.GetEnvironmentVariable("POS_RUN_WEBVIEW_E2E") != "1")
            Assert.Ignore("Set POS_RUN_WEBVIEW_E2E=1 for an existing live UAT profile.");
        var app = new WebViewApp(existingDirectory) { _childEnvironment = childEnvironment ?? new Dictionary<string, string>() };
        try { await app.StartCoreAsync(null, "/", null); return app; }
        catch
        {
            var startupDiagnostic = Path.Combine(app.DataDirectory, "e2e-startup-failure.txt");
            if (File.Exists(startupDiagnostic))
            {
                Directory.CreateDirectory(app.ArtifactDirectory);
                var evidence = Path.Combine(app.ArtifactDirectory, "e2e-startup-failure.txt");
                File.Copy(startupDiagnostic, evidence, overwrite: false);
                TestContext.AddTestAttachment(evidence);
            }
            await app.DisposeAsync();
            throw;
        }
    }

    internal static void ValidateTitleBarAssets(string executable)
    {
        var root = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(executable))!, "wwwroot", "_content", "BlazorHybrid.TitleBarKit");
        foreach (var asset in new[] { "titlebar.js", "titlebar.css" })
        {
            var path = Path.Combine(root, asset);
            if (!File.Exists(path))
                throw new FileNotFoundException(
                    "The app output is missing an uncompressed titlebar RCL asset. A root copy or .gz/.br file is not sufficient for BlazorWebView. " +
                    "Publish the Windows app with -c Debug and set POS_E2E_APP_PATH to the published Pos.App.exe before running E2E.", path);
        }
    }

    private async Task StartCoreAsync(string? mode, string route, string? dialog)
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var executable = _executablePath ?? Environment.GetEnvironmentVariable("POS_E2E_APP_PATH") ??
            Path.Combine(root, "src", "Pos.App", "bin", "Debug", "net10.0-windows10.0.19041.0", "win-x64", "Pos.App.exe");
        if (!File.Exists(executable)) throw new FileNotFoundException("Build the Debug Windows app first.", executable);
        ValidateTitleBarAssets(executable);
        Directory.CreateDirectory(_directory);
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable)! };
        start.ArgumentList.Add($"--e2e-data={Path.Combine(_directory, "data")}");
        foreach (var argument in _childArguments) start.ArgumentList.Add(argument);
        // Opt-in regression harness: run any existing (single-device) suite against the immutable LanServer build
        // (POS_E2E_APP_PATH=<LanServer Pos.App.exe>) to prove the Server role is a superset of the standalone app.
        // The LAN host is bound to loopback on a private free port; tests that pass their own --lan-listen are untouched.
        if (Environment.GetEnvironmentVariable("POS_E2E_LAN_SERVER_COMPAT") == "1" &&
            !_childArguments.Any(argument => argument.StartsWith("--lan-listen=", StringComparison.OrdinalIgnoreCase)))
        {
            using var lanListener = new TcpListener(IPAddress.Loopback, 0);
            lanListener.Start();
            var lanPort = ((IPEndPoint)lanListener.LocalEndpoint).Port;
            lanListener.Stop();
            start.ArgumentList.Add("--lan-listen=127.0.0.1");
            start.ArgumentList.Add($"--lan-port={lanPort}");
        }
        if (mode is not null)
        {
            start.ArgumentList.Add("--e2e-bootstrap");
            start.ArgumentList.Add($"--e2e-mode={mode}");
            start.ArgumentList.Add($"--e2e-route={route}");
            if (dialog is not null) start.ArgumentList.Add($"--e2e-dialog={dialog}");
        }
        // Only this child process exposes a loopback debug endpoint, never the production app.
        start.Environment["WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS"] = $"--remote-debugging-port={port} --remote-debugging-address=127.0.0.1";
        start.Environment["WEBVIEW2_USER_DATA_FOLDER"] = Path.Combine(_directory, "webview");
        // Live-UAT secrets belong to the test runner only; enter them through the protected
        // settings UI, never inherit them as desktop process configuration.
        foreach (var name in new[] { "POS_E2E_LIVE_PAYOS_API_KEY", "POS_E2E_LIVE_PAYOS_CHECKSUM_KEY", "POS_E2E_LIVE_PAYOS_CLIENT_ID" })
            start.Environment.Remove(name);
        // Most UI tests do not exercise the LAN host and may run beside the real app.
        // Focused self-order/waiter tests opt in with an isolated port below.
        start.Environment["POS_SELF_ORDER_ENABLED"] = "0";
        start.Environment["POS_WAITER_ENABLED"] = "0";
        foreach (var item in _childEnvironment) start.Environment[item.Key] = item.Value;
        _process = Process.Start(start) ?? throw new InvalidOperationException("Could not start POS.");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
        var endpoint = $"http://127.0.0.1:{port}";
        var deadline = Stopwatch.StartNew();
        while (true)
        {
            if (_process.HasExited) throw new InvalidOperationException($"POS exited with {_process.ExitCode}.");
            try { using var response = await http.GetAsync(endpoint + "/json/version"); if (response.IsSuccessStatusCode) break; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
            if (deadline.Elapsed > TimeSpan.FromSeconds(60)) throw new TimeoutException("WebView2 CDP endpoint did not become ready.");
            await Task.Delay(150);
        }
        _playwright = await Playwright.CreateAsync();
        while (true)
        {
            if (_process.HasExited) throw new InvalidOperationException($"POS exited with {_process.ExitCode} before CDP connect.");
            try { _browser = await _playwright.Chromium.ConnectOverCDPAsync(endpoint); break; }
            catch (Exception ex) when (ex is PlaywrightException or IOException or HttpRequestException)
            {
                if (deadline.Elapsed > TimeSpan.FromSeconds(60)) throw;
                TestContext.Progress.WriteLine($"CDP connect retry after {ex.GetType().Name}: {ex.Message}");
                await Task.Delay(250);
            }
        }
        while (true)
        {
            var page = _browser.Contexts.SelectMany(context => context.Pages)
                .FirstOrDefault(candidate => candidate.Url.Contains("0.0.0.1", StringComparison.Ordinal));
            if (page is not null) { Page = page; break; }
            if (deadline.Elapsed > TimeSpan.FromSeconds(60)) throw new TimeoutException("Blazor WebView page did not appear.");
            await Task.Delay(150);
        }
        Page.Console += (_, message) => _browserLog.Enqueue($"{DateTimeOffset.UtcNow:O} console.{message.Type}: {message.Text}");
        Page.PageError += (_, error) => _browserLog.Enqueue($"{DateTimeOffset.UtcNow:O} pageerror: {error}");
        // Passive document/IPC-type evidence only; never log message arguments,
        // render batches, navigation query strings, credentials or bearer tokens.
        const string lifecycleEvidence = """
            (() => {
                if (window.__posE2eLifecycleObserved) return;
                window.__posE2eLifecycleObserved = true;
                const documentId = Math.random().toString(16).slice(2, 10);
                const record = kind => console.debug(`[pos-e2e-lifecycle] ${documentId} ${Math.round(performance.now())} ${kind}`);
                record('document-ready');
                for (const kind of ['DOMContentLoaded', 'pagehide', 'pageshow', 'submit'])
                    window.addEventListener(kind, () => record(kind), true);
                window.chrome?.webview?.addEventListener('message', event => {
                    if (typeof event.data !== 'string' || !event.data.startsWith('__bwv:')) return;
                    try {
                        const type = JSON.parse(event.data.slice(6))[0];
                        if (['Navigate', 'AttachToDocument', 'RenderBatch', 'NotifyUnhandledException'].includes(type)) record(type);
                    } catch { /* malformed diagnostic input has no effect on application IPC */ }
                });
            })();
            """;
        await Page.AddInitScriptAsync(lifecycleEvidence);
        await Page.EvaluateAsync(lifecycleEvidence);
        Page.SetDefaultTimeout(15_000);
        // Match the 60s CDP/page readiness budget above. A timeout is not proof of slow startup:
        // renderer exceptions can leave the process alive, so retain the browser log and screenshot.
        try { await Page.Locator("form, h1, [data-slot='card-title'], [data-slot='empty-title']").First.WaitForAsync(new() { Timeout = 60_000 }); }
        catch (TimeoutException)
        {
            TestContext.Progress.WriteLine($"WebView bootstrap content timeout. URL={Page.Url}; browser log={string.Join(" | ", _browserLog.TakeLast(8))}");
            try
            {
                var snapshot = await Page.EvaluateAsync<string>("() => (document.body?.innerText || '<no body>').slice(0, 400)").WaitAsync(TimeSpan.FromSeconds(3));
                TestContext.Progress.WriteLine($"WebView bootstrap body: {snapshot}");
            }
            catch (Exception ex) { TestContext.Progress.WriteLine($"WebView bootstrap snapshot unavailable: {ex.Message}"); }
            if (!_preserveDirectory)
            {
                try { await CaptureAsync("bootstrap-failed"); }
                catch { /* Preserve the original bootstrap timeout if evidence cannot be saved. */ }
            }
            throw;
        }
    }

    public async Task CaptureAsync(string name)
    {
        var directory = ArtifactDirectory;
        Directory.CreateDirectory(directory);
        var logPath = Path.Combine(directory, name + "-browser.log");
        await File.WriteAllLinesAsync(logPath, _browserLog.ToArray());
        TestContext.AddTestAttachment(logPath);
        var path = Path.Combine(directory, name + ".png");
        await Page.ScreenshotAsync(new() { Path = path, FullPage = true });
        TestContext.AddTestAttachment(path);
    }

    /// <summary>Stop only the process/browser, preserving the isolated profile for an explicit recovery test.</summary>
    public Task StopForRecoveryAsync() => StopAsync();

    /// <summary>Restart the process with its existing database, without re-running bootstrap.</summary>
    public async Task RestartAsync(IReadOnlyDictionary<string, string>? childEnvironment = null,
        IReadOnlyList<string>? childArguments = null,
        string? executablePath = null)
    {
        await StopAsync();
        if (childEnvironment is not null) _childEnvironment = childEnvironment;
        if (childArguments is not null) _childArguments = childArguments;
        if (executablePath is not null) _executablePath = executablePath;
        // Windows App SDK/WebView2 can keep process activation state briefly after the root
        // process exits. Starting immediately is intermittently terminated with 0xc000027b.
        await Task.Delay(750);
        try { await StartCoreAsync(null, "/", null); }
        catch (TimeoutException ex) when (ex.Message.Contains("CDP endpoint", StringComparison.Ordinal))
        {
            TestContext.Progress.WriteLine($"WebView2 restart endpoint timeout; retrying once with the same data profile: {ex.Message}");
            await StopAsync();
            await Task.Delay(2_000);
            await StartCoreAsync(null, "/", null);
        }
    }

    private async Task StopAsync()
    {
        try
        {
            if (_browser is not null) await _browser.DisposeAsync();
        }
        finally
        {
            _playwright?.Dispose();
            if (_process is not null)
            {
                if (!_process.HasExited)
                {
                    try
                    {
                        _process.Kill(entireProcessTree: true);
                    }
                    catch (AggregateException ex) when (ex.InnerExceptions.Any(inner => inner is System.ComponentModel.Win32Exception win32 && win32.NativeErrorCode == 5))
                    {
                        TestContext.Progress.WriteLine($"Process-tree cleanup hit an access-denied WebView child; killing POS root only: {ex.Message}");
                        if (!_process.HasExited) _process.Kill();
                    }
                    await _process.WaitForExitAsync();
                }
                _process.Dispose();
            }
            _browser = null;
            _playwright = null;
            _process = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { await StopAsync(); }
        finally
        {
            for (var attempt = 0; !_preserveDirectory && attempt < 10 && Directory.Exists(_directory); attempt++)
            {
                try { Directory.Delete(_directory, true); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 9) TestContext.Progress.WriteLine($"Cleanup pending: {_directory}: {ex.Message}");
                    await Task.Delay(200);
                }
            }
        }
    }
}
