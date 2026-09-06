param(
    [int]$StepDelayMs = 700,
    [string]$Filter = "",
    [switch]$CaptureScreenshots,
    [string]$ScreenshotDir = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $root "src\Pos.App\Pos.App.csproj"
$testProject = Join-Path $root "tests\Pos.E2E.Tests\Pos.E2E.Tests.csproj"
$appPath = Join-Path $root "src\Pos.App\bin\Debug\net10.0-windows10.0.19041.0\win-x64\Pos.App.exe"
$wadCandidates = @(
    "C:\Program Files (x86)\Windows Application Driver\WinAppDriver.exe",
    "C:\Program Files\Windows Application Driver\WinAppDriver.exe",
    (Join-Path $env:LOCALAPPDATA "WinAppDriver\Windows Application Driver\WinAppDriver.exe")
)
$wad = $wadCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $CaptureScreenshots) {
    if (-not $wad) {
        throw "WinAppDriver 1.2.1 is missing. See tests/Pos.E2E.Tests/README.md."
    }
    if (-not (Get-Command appium -ErrorAction SilentlyContinue)) {
        throw "Appium is missing. Run: npm install -g appium; appium driver install windows"
    }
}

Get-Process Pos.App -ErrorAction SilentlyContinue | Stop-Process -Force
dotnet build $appProject --no-restore -v:minimal

if ($CaptureScreenshots) {
    $output = if ($ScreenshotDir) { $ScreenshotDir } else { Join-Path $root "artifacts\design-screenshots" }
    Remove-Item $output -Recurse -Force -ErrorAction SilentlyContinue
    New-Item -ItemType Directory -Path $output | Out-Null

    Add-Type -AssemblyName System.Drawing
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class PosWindowCapture {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left; public int Top; public int Right; public int Bottom; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
}
"@

    $shots = @(
        @{ Name = "01-first-run-setup"; Route = "/setup"; Mode = "none" },
        @{ Name = "02-login"; Route = "/login"; Mode = "user" },
        @{ Name = "03-open-shift"; Route = "/open-shift"; Mode = "authenticated" },
        @{ Name = "04-sales-empty"; Route = "/"; Mode = "open-shift" },
        @{ Name = "05-orders"; Route = "/orders"; Mode = "open-shift" },
        @{ Name = "06-transaction-history"; Route = "/history"; Mode = "open-shift" },
        @{ Name = "07-daily-revenue-report"; Route = "/reports/daily"; Mode = "open-shift" },
        @{ Name = "08-menu-management"; Route = "/menu-management"; Mode = "open-shift" },
        @{ Name = "09-menu-product-editor"; Route = "/menu-management"; Mode = "open-shift"; Dialog = "product-editor" },
        @{ Name = "10-settings"; Route = "/settings"; Mode = "open-shift" },
        @{ Name = "11-user-management"; Route = "/users"; Mode = "open-shift" },
        @{ Name = "12-close-shift"; Route = "/close-shift"; Mode = "open-shift" }
    )

    foreach ($shot in $shots) {
        $data = Join-Path $env:TEMP ("pos-shot-" + [guid]::NewGuid().ToString("N"))
        New-Item -ItemType Directory -Path $data | Out-Null
        $arguments = @("--e2e-data=`"$data`"")
        if ($shot.Mode -ne "none") { $arguments += @("--e2e-bootstrap", "--e2e-mode=$($shot.Mode)", "--e2e-route=$($shot.Route)") }
        if ($shot.Dialog) { $arguments += @("--e2e-dialog=$($shot.Dialog)") }
        $process = Start-Process -FilePath $appPath -ArgumentList $arguments -PassThru
        try {
            $deadline = (Get-Date).AddSeconds(20)
            while ((Get-Date) -lt $deadline -and ($process.MainWindowHandle -eq 0)) { Start-Sleep -Milliseconds 250; $process.Refresh() }
            Start-Sleep -Milliseconds ([Math]::Max(2500, $StepDelayMs))
            $process.Refresh()
            if ($process.HasExited -or $process.MainWindowHandle -eq 0) { throw "Could not capture $($shot.Name): Pos.App did not expose a main window." }
            $rect = New-Object PosWindowCapture+RECT
            [void][PosWindowCapture]::GetWindowRect($process.MainWindowHandle, [ref]$rect)
            $width = [Math]::Max(1, $rect.Right - $rect.Left)
            $height = [Math]::Max(1, $rect.Bottom - $rect.Top)
            $bitmap = New-Object System.Drawing.Bitmap $width, $height
            $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
            $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $bitmap.Size)
            $file = Join-Path $output ($shot.Name + ".png")
            $bitmap.Save($file, [System.Drawing.Imaging.ImageFormat]::Png)
            $graphics.Dispose(); $bitmap.Dispose()
            Write-Host "Captured $file"
        }
        finally {
            if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue }
            Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
    exit 0
}

$wadProcess = $null
$appiumProcess = $null
$wadLog = Join-Path $env:TEMP "pos-winappdriver.log"
$wadErrorLog = Join-Path $env:TEMP "pos-winappdriver-error.log"
try {
    Remove-Item $wadLog, $wadErrorLog -ErrorAction SilentlyContinue
    $wadProcess = Start-Process -FilePath $wad -ArgumentList "127.0.0.1", "4724" -PassThru -WindowStyle Minimized
    Start-Sleep -Seconds 1
    if ($wadProcess.HasExited) {
        throw "WinAppDriver could not start. Enable Windows Developer Mode and retry."
    }
    $appiumProcess = Start-Process -FilePath "appium.cmd" -ArgumentList "--port", "4723", "--log-level", "warn" -PassThru -WindowStyle Minimized
    $appiumReady = $false
    for ($i = 0; $i -lt 30; $i++) {
        if ($appiumProcess.HasExited) { throw "Appium exited before accepting connections. Run 'appium driver list --installed' and ensure the Windows driver is installed." }
        try {
            $client = [System.Net.Sockets.TcpClient]::new()
            $connect = $client.BeginConnect("127.0.0.1", 4723, $null, $null)
            if ($connect.AsyncWaitHandle.WaitOne(500) -and $client.Connected) {
                $client.EndConnect($connect)
                $client.Dispose()
                $appiumReady = $true
                break
            }
            $client.Dispose()
        } catch { }
        Start-Sleep -Milliseconds 500
    }
    if (-not $appiumReady) { throw "Appium did not start listening on http://127.0.0.1:4723 within 15 seconds." }

    $env:POS_RUN_E2E = "1"
    $env:POS_E2E_STEP_DELAY_MS = $StepDelayMs.ToString()
    $env:POS_E2E_APP_PATH = $appPath
    $env:POS_WAD_URL = "http://127.0.0.1:4724"
    $env:POS_APPIUM_URL = "http://127.0.0.1:4723"
    if ($CaptureScreenshots) {
        $env:POS_CAPTURE_UI_SCREENSHOTS = "1"
        $env:POS_E2E_SCREENSHOT_DIR = if ($ScreenshotDir) { $ScreenshotDir } else { Join-Path $root "artifacts\design-screenshots" }
        if (-not $Filter) { $Filter = "FullyQualifiedName~Capture_design_review_screenshots" }
    }

    $arguments = @("test", $testProject, "--no-restore", "--logger", "console;verbosity=normal")
    if ($Filter) { $arguments += @("--filter", $Filter) }
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Remove-Item Env:POS_RUN_E2E -ErrorAction SilentlyContinue
    Remove-Item Env:POS_CAPTURE_UI_SCREENSHOTS -ErrorAction SilentlyContinue
    Remove-Item Env:POS_E2E_SCREENSHOT_DIR -ErrorAction SilentlyContinue
    Get-Process Pos.App -ErrorAction SilentlyContinue | Stop-Process -Force
    if ($appiumProcess -and -not $appiumProcess.HasExited) { Stop-Process -Id $appiumProcess.Id -Force }
    if ($wadProcess -and -not $wadProcess.HasExited) { Stop-Process -Id $wadProcess.Id -Force }
}
