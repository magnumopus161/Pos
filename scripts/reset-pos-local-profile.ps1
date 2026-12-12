[CmdletBinding(SupportsShouldProcess = $true, ConfirmImpact = "Medium")]
param(
    [string]$DataDirectory = (Join-Path $env:LOCALAPPDATA "BeansAndBills\POS")
)

$ErrorActionPreference = "Stop"

$dataDirectory = [System.IO.Path]::GetFullPath($DataDirectory)
if (-not (Test-Path -LiteralPath $dataDirectory)) {
    Write-Host "POS already has no local profile: $dataDirectory"
    Write-Host "Launch Beans & Bills POS to open first-run setup."
    exit 0
}

$processes = Get-Process Pos.Uno, Pos.App -ErrorAction SilentlyContinue   # Pos.App is the retired Blazor host
if ($processes) {
    if (-not $PSCmdlet.ShouldProcess("Pos.Uno", "Stop the running app before resetting its local profile")) { exit 0 }
    $processes | Stop-Process -Force
    $processes | Wait-Process -ErrorAction SilentlyContinue
}

$archiveRoot = Join-Path (Split-Path -Parent $dataDirectory) "ResetArchives"
$archiveDirectory = Join-Path $archiveRoot ("POS-" + (Get-Date -Format "yyyyMMdd-HHmmss"))
if (-not $PSCmdlet.ShouldProcess($dataDirectory, "Archive the local profile to $archiveDirectory and create a fresh profile")) { exit 0 }

New-Item -ItemType Directory -Path $archiveRoot -Force | Out-Null
Move-Item -LiteralPath $dataDirectory -Destination $archiveDirectory
New-Item -ItemType Directory -Path $dataDirectory -Force | Out-Null

# Reset shop data without resetting or bypassing the signed licence/trial state.
foreach ($name in @("distribution-state.json", ".distribution-state-initialized")) {
    $source = Join-Path $archiveDirectory $name
    if (Test-Path -LiteralPath $source) {
        Copy-Item -LiteralPath $source -Destination (Join-Path $dataDirectory $name)
    }
}

Write-Host "POS local profile reset completed."
Write-Host "Archived profile: $archiveDirectory"
Write-Host "Fresh profile:    $dataDirectory"
Write-Host "Launch Beans & Bills POS; it should open first-run setup."
Write-Warning "Keep the archive until setup and any required restore checks succeed. Delete it only with shop-owner approval."
