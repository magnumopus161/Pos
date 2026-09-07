param(
    [string]$Configuration = "Debug",
    [string]$EvidenceDirectory = "artifacts/release-gate",
    [switch]$WindowsSmokeApproved,
    [switch]$HardwareApproved,
    [switch]$SecurityReviewApproved,
    [switch]$RollbackRehearsalPassed,
    [switch]$DependenciesReady
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
New-Item -ItemType Directory -Force -Path $EvidenceDirectory | Out-Null
$stamp = Get-Date -Format "yyyyMMdd-HHmmss"
$results = @()

function Invoke-GateTest([string]$name, [string]$project, [string]$filter = "") {
    $trxName = "$stamp-$name.trx"
    $trx = Join-Path $EvidenceDirectory $trxName
    $args = @("test", $project, "--configuration", $Configuration, "--results-directory", $EvidenceDirectory, "--logger", "trx;LogFileName=$trxName")
    if ($filter) { $args += @("--filter", $filter) }
    & dotnet @args
    $script:results += [pscustomobject]@{ Name = $name; ExitCode = $LASTEXITCODE; Trx = $trx }
}

Invoke-GateTest "core" "tests/Pos.Core.Tests/Pos.Core.Tests.csproj"
Invoke-GateTest "app" "tests/Pos.App.Tests/Pos.App.Tests.csproj"
$env:POS_RUN_WEBVIEW_E2E = "1"
Invoke-GateTest "webview" "tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj" "TestCategory=WebView"

$vulnerabilityLog = Join-Path $EvidenceDirectory "$stamp-vulnerabilities.txt"
& dotnet list Pos.slnx package --vulnerable --include-transitive 2>&1 | Tee-Object -FilePath $vulnerabilityLog
$vulnerable = Select-String -Path $vulnerabilityLog -Pattern "has the following vulnerable packages|Critical|High" -Quiet

$failed = 0; $skipped = 0; $passed = 0
Get-ChildItem $EvidenceDirectory -Filter "$stamp-*.trx" | ForEach-Object {
    [xml]$trx = Get-Content $_.FullName
    $counters = $trx.TestRun.ResultSummary.Counters
    $failed += [int]$counters.failed + [int]$counters.error + [int]$counters.timeout + [int]$counters.aborted
    $skipped += [int]$counters.notExecuted
    $passed += [int]$counters.passed
}

$blockers = @()
if (($results | Where-Object ExitCode -ne 0).Count -gt 0 -or $failed -gt 0) { $blockers += "Automated suite has failures." }
if ($skipped -gt 0) { $blockers += "Automated suite has skipped/not-executed tests." }
if ($vulnerable) { $blockers += "Dependency scan reports vulnerable packages requiring review." }
if (-not $WindowsSmokeApproved) { $blockers += "Windows production-like smoke is not approved." }
if (-not $HardwareApproved) { $blockers += "Physical hardware matrix is not approved." }
if (-not $SecurityReviewApproved) { $blockers += "Security review is not approved." }
if (-not $RollbackRehearsalPassed) { $blockers += "Rollback rehearsal is not approved." }
if (-not $DependenciesReady) { $blockers += "Dependent P0 gates are not ready." }

$evidence = [ordered]@{
    generatedAt = (Get-Date).ToString("o")
    commit = (git rev-parse HEAD)
    configuration = $Configuration
    posRunWebViewE2e = $env:POS_RUN_WEBVIEW_E2E
    tests = @{ passed = $passed; failed = $failed; skipped = $skipped; runs = $results }
    dependencyScan = @{ log = $vulnerabilityLog; requiresReview = $vulnerable }
    approvals = @{
        windowsSmoke = [bool]$WindowsSmokeApproved; hardware = [bool]$HardwareApproved
        security = [bool]$SecurityReviewApproved; rollback = [bool]$RollbackRehearsalPassed
        dependencies = [bool]$DependenciesReady
    }
    decision = $(if ($blockers.Count -eq 0) { "GO" } else { "NO-GO" })
    blockers = $blockers
}
$evidencePath = Join-Path $EvidenceDirectory "$stamp-evidence.json"
$evidence | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 $evidencePath
Write-Host "Release decision: $($evidence.decision); evidence: $evidencePath"
$blockers | ForEach-Object { Write-Host "BLOCKER: $_" }
if ($blockers.Count -gt 0) { exit 1 }
