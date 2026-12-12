using System.Diagnostics;
using System.Text;
using System.Windows.Automation;
using NUnit.Framework;
using Pos.Core;
using Pos.Data;

namespace Pos.E2E.Tests.Uno;

/// <summary>Owns one real Pos.Uno Skia Desktop process and isolated SQLite data directory per E2E test.</summary>
public sealed class UnoDesktopApp : IAsyncDisposable
{
    private readonly string _directory;
    private readonly bool _preserveDirectory;
    private Process? _process;

    private UnoDesktopApp(string directory, bool preserveDirectory)
    {
        _directory = directory;
        _preserveDirectory = preserveDirectory;
    }

    public string DataDirectory => Path.Combine(_directory, "data");
    public string DatabasePath => Path.Combine(DataDirectory, "pos.db3");
    public string AssetsDirectory => Path.Combine(Path.GetDirectoryName(ExecutableAssemblyPath)!, "Assets");
    public string ExecutableAssemblyPath { get; private set; } = string.Empty;
    public AutomationElement Root { get; private set; } = null!;
    public UnoUiDriver Ui { get; private set; } = null!;

    public string ArtifactDirectory { get; } = Path.Combine(
        TestContext.CurrentContext.WorkDirectory,
        "uno-e2e-artifacts",
        DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + TestContext.CurrentContext.Test.ID + "-" + Guid.NewGuid().ToString("N")[..8]);

    public bool IsRunning => _process is not null && !_process.HasExited;

    public static async Task<UnoDesktopApp> StartAsync(
        IReadOnlyDictionary<string, string>? childEnvironment = null,
        IReadOnlyList<string>? childArguments = null,
        string? dllPath = null,
        CancellationToken ct = default)
    {
        if (Environment.GetEnvironmentVariable("POS_RUN_UNO_E2E") != "1")
        {
            Assert.Ignore("Set POS_RUN_UNO_E2E=1 to launch the real Pos.Uno desktop app.");
        }

        var rootDir = Path.Combine(Path.GetTempPath(), "pos-uno-e2e", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(rootDir);
        var app = new UnoDesktopApp(rootDir, preserveDirectory: false);
        try
        {
            await app.StartCoreAsync(childEnvironment, childArguments, dllPath, ct);
            return app;
        }
        catch
        {
            await app.CaptureFailureDiagnosticAsync();
            await app.DisposeAsync();
            throw;
        }
    }

    public static async Task<UnoDesktopApp> StartExistingAsync(
        string existingRootDirectory,
        IReadOnlyDictionary<string, string>? childEnvironment = null,
        IReadOnlyList<string>? childArguments = null,
        string? dllPath = null,
        CancellationToken ct = default)
    {
        if (Environment.GetEnvironmentVariable("POS_RUN_UNO_E2E") != "1")
        {
            Assert.Ignore("Set POS_RUN_UNO_E2E=1 to launch an existing Pos.Uno profile.");
        }

        var full = Path.GetFullPath(existingRootDirectory);
        if (!Directory.Exists(Path.Combine(full, "data")))
        {
            throw new InvalidOperationException($"Existing Uno E2E data directory not found: {Path.Combine(full, "data")}");
        }

        var app = new UnoDesktopApp(full, preserveDirectory: true);
        try
        {
            await app.StartCoreAsync(childEnvironment, childArguments, dllPath, ct);
            return app;
        }
        catch
        {
            await app.CaptureFailureDiagnosticAsync();
            await app.DisposeAsync();
            throw;
        }
    }

    public async Task<UnoDesktopApp> RestartAsync(
        IReadOnlyDictionary<string, string>? childEnvironment = null,
        IReadOnlyList<string>? childArguments = null,
        CancellationToken ct = default)
    {
        var preservedRoot = _directory;
        await StopProcessOnlyAsync();
        return await StartExistingAsync(preservedRoot, childEnvironment, childArguments, ExecutableAssemblyPath, ct);
    }

    private async Task StartCoreAsync(
        IReadOnlyDictionary<string, string>? childEnvironment,
        IReadOnlyList<string>? childArguments,
        string? dllPath,
        CancellationToken ct)
    {
        Directory.CreateDirectory(DataDirectory);
        ExecutableAssemblyPath = ResolveUnoDllPath(dllPath);

        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(ExecutableAssemblyPath)!
        };
        startInfo.ArgumentList.Add(ExecutableAssemblyPath);
        startInfo.ArgumentList.Add($"--e2e-data={DataDirectory}");
        if (childArguments is not null)
        {
            foreach (var arg in childArguments)
            {
                startInfo.ArgumentList.Add(arg);
            }
        }

        if (childEnvironment is not null)
        {
            foreach (var pair in childEnvironment)
            {
                startInfo.Environment[pair.Key] = pair.Value;
            }
        }

        _process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Failed to launch dotnet Pos.Uno.dll.");

        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < 20_000)
        {
            ct.ThrowIfCancellationRequested();
            _process.Refresh();
            if (_process.HasExited)
            {
                throw new InvalidOperationException($"Pos.Uno exited prematurely during startup with code {_process.ExitCode}.");
            }

            if (_process.MainWindowHandle != nint.Zero)
            {
                var root = AutomationElement.FromHandle(_process.MainWindowHandle);
                if (root is not null)
                {
                    Root = root;
                    Ui = new UnoUiDriver(Root, _process);
                    if (Ui.GetAllTexts().Count > 0)
                    {
                        return;
                    }
                }
            }

            await Task.Delay(250, ct);
        }

        throw new TimeoutException("Timed out waiting for Pos.Uno main window UIAutomation tree.");
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool MoveWindow(nint hWnd, int x, int y, int width, int height, bool repaint);

    /// <summary>Resizes the real desktop window, which is how a narrow POS terminal or split screen is exercised.</summary>
    public async Task<(int Width, int Height)> ResizeWindowAsync(int width, int height, CancellationToken ct = default)
    {
        _process!.Refresh();
        var handle = _process.MainWindowHandle;
        if (handle == nint.Zero)
        {
            throw new InvalidOperationException("Pos.Uno main window handle is not available for resizing.");
        }

        if (!MoveWindow(handle, 40, 40, width, height, true))
        {
            throw new InvalidOperationException(
                $"MoveWindow failed with Win32 error {System.Runtime.InteropServices.Marshal.GetLastWin32Error()}.");
        }

        await Task.Delay(600, ct);
        var root = AutomationElement.FromHandle(handle);
        if (root is not null)
        {
            Root = root;
            Ui = new UnoUiDriver(Root, _process);
        }

        return (width, height);
    }

    public async Task CaptureFailureDiagnosticAsync()
    {
        try
        {
            Directory.CreateDirectory(ArtifactDirectory);
            var sb = new StringBuilder();
            if (Ui is not null)
            {
                sb.AppendLine("=== VISIBLE UIA TEXTS ===");
                foreach (var text in Ui.GetAllTexts())
                {
                    sb.AppendLine(text);
                }
            }

            sb.AppendLine("=== DATABASE STATE ===");
            if (File.Exists(DatabasePath))
            {
                try
                {
                    var orders = await new Pos.Data.SqliteOrderStore(DatabasePath).ByDateAsync(DateOnly.FromDateTime(DateTime.Now));
                    sb.AppendLine($"orders={orders.Count}");
                    sb.AppendLine($"order_codes={string.Join(",", orders.Select(o => o.Code))}");
                    sb.AppendLine($"order_totals={string.Join(",", orders.Select(o => o.Total.ToString(System.Globalization.CultureInfo.InvariantCulture)))}");
                    var closures = await new Pos.Data.SqliteWorkSessionStore(DatabasePath).ByBusinessDateAsync(DateOnly.FromDateTime(DateTime.Now));
                    sb.AppendLine($"close_shifts={closures.Count}");
                }
                catch (Exception ex)
                {
                    sb.AppendLine($"db-diagnostic-failed: {ex.Message}");
                }
            }
            else
            {
                sb.AppendLine("database missing");
            }

            var path = Path.Combine(ArtifactDirectory, "uno-uia-snapshot.txt");
            await File.WriteAllTextAsync(path, sb.ToString());
            TestContext.AddTestAttachment(path);
            TestContext.Out.WriteLine(sb.ToString());
        }
        catch
        {
            // Diagnostic capture must not mask the primary test failure.
        }
    }

    private async Task StopProcessOnlyAsync()
    {
        if (_process is null) return;
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync();
            }
        }
        catch
        {
            // Ignore already-exited race.
        }
        finally
        {
            _process.Dispose();
            _process = null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await StopProcessOnlyAsync();
        if (!_preserveDirectory)
        {
            try
            {
                if (Directory.Exists(_directory))
                {
                    Directory.Delete(_directory, recursive: true);
                }
            }
            catch
            {
                // Best-effort cleanup of temp profile.
            }
        }
    }

    /// <summary>
    /// Resolves a companion role build (LanServer / LanClient / Local) that sits beside the Local app used by
    /// the suite. Role builds are separate binaries because the role is a compile-time define.
    /// </summary>
    public static string ResolveRoleDll(string role)
    {
        var path = TryResolveRoleDll(role);
        if (path is null)
        {
            Assert.Ignore($"Build the {role} role first: dotnet build src/Pos.Uno/Pos.Uno.csproj -f net10.0-desktop -p:PosDeploymentRole={role} -o <dir>");
        }

        return path!;
    }

    /// <summary>
    /// Resolves a role build, building it next to the suite's app when it is missing, so a focused run does not
    /// depend on someone having prepared the role binaries by hand.
    /// </summary>
    public static string EnsureRoleDll(string role)
    {
        var existing = TryResolveRoleDll(role);
        if (existing is not null)
        {
            return existing;
        }

        var local = Environment.GetEnvironmentVariable("POS_UNO_DLL_PATH");
        if (string.IsNullOrWhiteSpace(local) || !File.Exists(local))
        {
            Assert.Ignore("POS_UNO_DLL_PATH must point at the Local app build before role builds can be built.");
        }

        var localDir = Path.GetDirectoryName(Path.GetFullPath(local!))!;
        var appRoot = Directory.GetParent(localDir)?.FullName ?? localDir;
        var target = Path.Combine(appRoot, "lan", role);
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Pos.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.That(dir, Is.Not.Null, "Could not locate the repository root to build a role binary.");
        var project = Path.Combine(dir!.FullName, "src", "Pos.Uno", "Pos.Uno.csproj");
        var start = new System.Diagnostics.ProcessStartInfo("dotnet",
            $"build \"{project}\" -f net10.0-desktop -c Debug -p:PosDeploymentRole={role} -o \"{target}\" --verbosity quiet")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd();
        process.WaitForExit(240_000);
        Assert.That(File.Exists(Path.Combine(target, "Pos.Uno.dll")), Is.True, $"Building the {role} role failed: {output}");
        return Path.Combine(target, "Pos.Uno.dll");
    }

    private static string? TryResolveRoleDll(string role)
    {
        var local = Environment.GetEnvironmentVariable("POS_UNO_DLL_PATH");
        if (string.IsNullOrWhiteSpace(local) || !File.Exists(local))
        {
            return null;
        }

        var localDir = Path.GetDirectoryName(Path.GetFullPath(local!))!;
        var appRoot = Directory.GetParent(localDir)?.FullName ?? localDir;
        var path = Path.Combine(appRoot, "lan", role, "Pos.Uno.dll");
        return File.Exists(path) ? path : null;
    }

    private static string ResolveUnoDllPath(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
        {
            return Path.GetFullPath(explicitPath);
        }

        var envOverride = Environment.GetEnvironmentVariable("POS_UNO_DLL_PATH");
        if (!string.IsNullOrWhiteSpace(envOverride) && File.Exists(envOverride))
        {
            return Path.GetFullPath(envOverride);
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Pos.slnx")))
            {
                var debugCandidate = Path.Combine(dir.FullName, "src", "Pos.Uno", "bin", "Debug", "net10.0-desktop", "Pos.Uno.dll");
                if (File.Exists(debugCandidate)) return debugCandidate;

                var releaseCandidate = Path.Combine(dir.FullName, "src", "Pos.Uno", "bin", "Release", "net10.0-desktop", "Pos.Uno.dll");
                if (File.Exists(releaseCandidate)) return releaseCandidate;
            }
            dir = dir.Parent;
        }

        throw new FileNotFoundException("Could not locate Pos.Uno.dll under src/Pos.Uno/bin/(Debug|Release)/net10.0-desktop. Build Pos.Uno for net10.0-desktop first.");
    }
}
