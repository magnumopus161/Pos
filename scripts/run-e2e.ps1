param(
    [int]$StepDelayMs = 700,
    [string]$Filter = ""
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
if (-not $wad) {
    throw "WinAppDriver 1.2.1 is missing. See tests/Pos.E2E.Tests/README.md."
}
if (-not (Get-Command appium -ErrorAction SilentlyContinue)) {
    throw "Appium is missing. Run: npm install -g appium; appium driver install windows"
}

Get-Process Pos.App -ErrorAction SilentlyContinue | Stop-Process -Force
dotnet build $appProject --no-restore -v:minimal

$wadProcess = $null
$appiumProcess = $null
$wadLog = Join-Path $env:TEMP "pos-winappdriver.log"
$wadErrorLog = Join-Path $env:TEMP "pos-winappdriver-error.log"
try {
    Remove-Item $wadLog, $wadErrorLog -ErrorAction SilentlyContinue
    $wadProcess = Start-Process -FilePath $wad -ArgumentList "127.0.0.1", "4724" -RedirectStandardOutput $wadLog -RedirectStandardError $wadErrorLog -PassThru
    Start-Sleep -Seconds 1
    if ($wadProcess.HasExited) {
        throw "WinAppDriver could not start. Enable Windows Developer Mode and retry. Log: $wadLog"
    }
    $appiumProcess = Start-Process -FilePath "appium.cmd" -ArgumentList "--port", "4723", "--log-level", "warn" -PassThru -WindowStyle Minimized
    Start-Sleep -Seconds 3

    $env:POS_RUN_E2E = "1"
    $env:POS_E2E_STEP_DELAY_MS = $StepDelayMs.ToString()
    $env:POS_E2E_APP_PATH = $appPath
    $env:POS_WAD_URL = "http://127.0.0.1:4724"
    $env:POS_APPIUM_URL = "http://127.0.0.1:4723"

    $arguments = @("test", $testProject, "--no-restore", "--logger", "console;verbosity=normal")
    if ($Filter) { $arguments += @("--filter", $Filter) }
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Remove-Item Env:POS_RUN_E2E -ErrorAction SilentlyContinue
    Get-Process Pos.App -ErrorAction SilentlyContinue | Stop-Process -Force
    if ($appiumProcess -and -not $appiumProcess.HasExited) { Stop-Process -Id $appiumProcess.Id -Force }
    if ($wadProcess -and -not $wadProcess.HasExited) { Stop-Process -Id $wadProcess.Id -Force }
}
