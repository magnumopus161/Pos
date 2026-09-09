param(
    [Parameter(Mandatory = $true)][string]$Evidence,
    [string]$OutputDirectory = "",
    [int]$MaximumEvidenceAgeHours = 24,
    [string]$PackageVersion = "1.0.0",
    [int]$PackageBuild = 1,
    [ValidateSet("Pilot", "Stable")][string]$PackageChannel = "Stable",
    [string]$PackageUri = $env:POS_UPDATE_PACKAGE_URI,
    [string]$OldPackage = $env:POS_OLD_MSIX_PATH,
    [switch]$SkipAutomatedExecution
)

# Compatibility entry point. There is intentionally only one release policy implementation:
# booleans cannot stand in for signed, commit-bound evidence.
$canonical = Join-Path $PSScriptRoot "run-release-gate.ps1"
& $canonical @PSBoundParameters
exit $LASTEXITCODE
