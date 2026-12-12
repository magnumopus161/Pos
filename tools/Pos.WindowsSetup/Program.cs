using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Pos.WindowsSetup;

internal static class Program
{
    private const string PayloadResourceName = "Pos.WindowsSetup.payload.zip";

    [STAThread]
    private static int Main(string[] args)
    {
        var silent = args.Any(arg => string.Equals(arg, "--silent", StringComparison.OrdinalIgnoreCase)
                                  || string.Equals(arg, "/S", StringComparison.OrdinalIgnoreCase));
        var noLaunch = args.Any(arg => string.Equals(arg, "--no-launch", StringComparison.OrdinalIgnoreCase));

        var role = GetMeta("PosSetupRole", "Local");
        var version = GetMeta("PosSetupVersion", "1.0.0");
        var build = GetMeta("PosSetupBuild", "1");
        var feedUrl = GetMeta("PosSetupUpdateFeedUrl", string.Empty);
        var roleLabel = role switch
        {
            "LanServer" => "Máy chủ quán (LAN Server)",
            "LanClient" => "Máy phụ (LAN Client)",
            _ => "Máy đơn (Local)"
        };

        var installFolderName = role switch
        {
            "LanServer" => "ORKOI POS LAN Server",
            "LanClient" => "ORKOI POS LAN Client",
            _ => "ORKOI POS"
        };
        var localPrograms = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs");
        var targetDir = Path.Combine(localPrograms, installFolderName);

        using var payloadStream = typeof(Program).Assembly.GetManifestResourceStream(PayloadResourceName);
        if (payloadStream is null)
        {
            ShowError("Bộ cài chưa chứa gói ứng dụng (payload.zip). Vui lòng tải lại bản cài đặt đầy đủ.");
            return 1;
        }

        if (!silent)
        {
            var prompt = $"Cài đặt ORKOI POS — {roleLabel}\n"
                       + $"Phiên bản: {version} (build {build})\n\n"
                       + $"Thư mục cài đặt:\n{targetDir}\n\n"
                       + "Dữ liệu bán hàng và cài đặt hiện có của quán được giữ nguyên.\n"
                       + "Bấm Yes để bắt đầu cài đặt ngay.";
            var choice = MessageBoxW(IntPtr.Zero, prompt, "Cài đặt ORKOI POS", 0x00000004 | 0x00000040); // MB_YESNO | MB_ICONINFORMATION
            if (choice != 6) // IDYES
            {
                return 0;
            }
        }

        try
        {
            StopExistingApp(targetDir);
            InstallPayload(payloadStream, targetDir);

            if (!string.IsNullOrWhiteSpace(feedUrl))
            {
                WriteUpdateFeedHint(targetDir, feedUrl);
            }

            TryCreateShortcuts(targetDir, installFolderName, roleLabel);

            var exePath = Path.Combine(targetDir, "Pos.Uno.exe");
            if (!File.Exists(exePath))
            {
                throw new FileNotFoundException("Không tìm thấy Pos.Uno.exe sau khi giải nén.", exePath);
            }

            if (!noLaunch)
            {
                Process.Start(new ProcessStartInfo(exePath)
                {
                    WorkingDirectory = targetDir,
                    UseShellExecute = true
                });
            }

            return 0;
        }
        catch (Exception ex)
        {
            ShowError($"Cài đặt không thành công:\n{ex.Message}");
            return 1;
        }
    }

    private static void StopExistingApp(string targetDir)
    {
        var normalizedTarget = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (var process in Process.GetProcessesByName("Pos.Uno"))
        {
            try
            {
                var path = process.MainModule?.FileName;
                if (!string.IsNullOrWhiteSpace(path)
                    && path.StartsWith(normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    if (!process.CloseMainWindow())
                    {
                        process.Kill(entireProcessTree: true);
                    }
                    if (!process.WaitForExit(8000))
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(5000);
                    }
                }
            }
            catch
            {
                // Ignore processes owned by other sessions or already exited.
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    private static void InstallPayload(Stream payloadStream, string targetDir)
    {
        var parent = Path.GetDirectoryName(targetDir)!;
        Directory.CreateDirectory(parent);

        var stagingDir = targetDir + ".staging-" + Guid.NewGuid().ToString("N")[..8];
        var backupDir = targetDir + ".backup-" + Guid.NewGuid().ToString("N")[..8];

        Directory.CreateDirectory(stagingDir);
        try
        {
            using (var archive = new ZipArchive(payloadStream, ZipArchiveMode.Read, leaveOpen: true))
            {
                archive.ExtractToDirectory(stagingDir, overwriteFiles: true);
            }

            if (Directory.Exists(targetDir))
            {
                Directory.Move(targetDir, backupDir);
            }

            try
            {
                Directory.Move(stagingDir, targetDir);
            }
            catch
            {
                if (!Directory.Exists(targetDir) && Directory.Exists(backupDir))
                {
                    Directory.Move(backupDir, targetDir);
                }
                throw;
            }

            if (Directory.Exists(backupDir))
            {
                try { Directory.Delete(backupDir, recursive: true); } catch { }
            }
        }
        finally
        {
            if (Directory.Exists(stagingDir))
            {
                try { Directory.Delete(stagingDir, recursive: true); } catch { }
            }
        }
    }

    private static void WriteUpdateFeedHint(string targetDir, string feedUrl)
    {
        var path = Path.Combine(targetDir, "pos-update-feed.json");
        using var stream = File.Create(path);
        using var writer = new Utf8JsonWriter(stream);
        writer.WriteStartObject();
        writer.WriteString("updateFeedUri", feedUrl.Trim());
        writer.WriteEndObject();
    }

    private static void TryCreateShortcuts(string targetDir, string shortcutName, string description)
    {
        try
        {
            var exePath = Path.Combine(targetDir, "Pos.Uno.exe");
            var desktopLink = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                shortcutName + ".lnk");
            var startMenuDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                "Programs",
                "ORKOI POS");
            Directory.CreateDirectory(startMenuDir);
            var startMenuLink = Path.Combine(startMenuDir, shortcutName + ".lnk");

            var script = "$ws = New-Object -ComObject WScript.Shell; "
                       + $"foreach ($lnkPath in @('{EscapePs(desktopLink)}', '{EscapePs(startMenuLink)}')) {{ "
                       + "$s = $ws.CreateShortcut($lnkPath); "
                       + $"$s.TargetPath = '{EscapePs(exePath)}'; "
                       + $"$s.WorkingDirectory = '{EscapePs(targetDir)}'; "
                       + $"$s.Description = '{EscapePs(description)}'; "
                       + "$s.Save() }";
            using var proc = Process.Start(new ProcessStartInfo("powershell.exe")
            {
                Arguments = "-NoProfile -NonInteractive -WindowStyle Hidden -Command \"" + script.Replace("\"", "\\\"") + "\"",
                CreateNoWindow = true,
                UseShellExecute = false
            });
            proc?.WaitForExit(5000);
        }
        catch
        {
            // Shortcut creation is best-effort and must not fail installation.
        }
    }

    private static string EscapePs(string value) => value.Replace("'", "''", StringComparison.Ordinal);

    private static string GetMeta(string key, string fallback) =>
        typeof(Program).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(attr => string.Equals(attr.Key, key, StringComparison.Ordinal))?.Value is { Length: > 0 } found
            ? found
            : fallback;

    private static void ShowError(string message) =>
        MessageBoxW(IntPtr.Zero, message, "Cài đặt ORKOI POS", 0x00000010); // MB_ICONERROR

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
