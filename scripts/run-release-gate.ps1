param(
    [string]$Evidence = "docs/release/release-evidence.template.json",
    [string]$OutputDirectory = "",
    [int]$MaximumEvidenceAgeHours = 24,
    [switch]$SkipAutomatedExecution
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$stamp = [DateTimeOffset]::UtcNow.ToString("yyyyMMdd-HHmmss")
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root "artifacts\release-gate\$stamp" }
elseif (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$results = Join-Path $OutputDirectory "test-results"
New-Item -ItemType Directory -Path $results -Force | Out-Null
$evidencePath = if ([IO.Path]::IsPathRooted($Evidence)) { $Evidence } else { Join-Path $root $Evidence }
if (-not (Test-Path $evidencePath)) { throw "Release evidence file does not exist: $evidencePath" }

$commit = (& git rev-parse HEAD).Trim()
$cleanWorktree = -not [bool]((& git status --porcelain) -join "")
$items = [System.Collections.Generic.List[object]]::new()

function Invoke-LoggedDotnet {
    param([string]$Name, [string[]]$Arguments)
    $log = Join-Path $OutputDirectory "$Name.log"
    & dotnet @Arguments 2>&1 | Tee-Object -FilePath $log | Out-Host
    $exitCode = $LASTEXITCODE
    return @{ ExitCode = $exitCode; Artifact = $log }
}

function Read-TrxCounters {
    param([string]$Path)
    if (-not (Test-Path $Path)) { return @{ Total = 0; Passed = 0; Failed = 1; Skipped = 0 } }
    [xml]$trx = Get-Content -Raw $Path
    $counters = $trx.SelectSingleNode("//*[local-name()='ResultSummary']/*[local-name()='Counters']")
    if ($null -eq $counters) { return @{ Total = 0; Passed = 0; Failed = 1; Skipped = 0 } }
    return @{
        Total = [int]$counters.total
        Passed = [int]$counters.passed
        Failed = [int]$counters.failed + [int]$counters.error + [int]$counters.timeout + [int]$counters.aborted
        Skipped = [int]$counters.notExecuted + [int]$counters.inconclusive
    }
}

function Add-TestEvidence {
    param([string]$Name, [string]$TrxPath, [int]$ExitCode)
    $counts = Read-TrxCounters $TrxPath
    $passed = $ExitCode -eq 0 -and $counts.Total -gt 0 -and $counts.Failed -eq 0 -and $counts.Skipped -eq 0 -and $counts.Passed -eq $counts.Total
    $items.Add([ordered]@{
        Name = $Name; Kind = "AutomatedTests"; Status = $(if ($passed) { "Passed" } else { "Failed" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $TrxPath; Details = "dotnet test exit code $ExitCode"
        Total = $counts.Total; Passed = $counts.Passed; Failed = $counts.Failed; Skipped = $counts.Skipped
        VulnerabilityCount = 0; ApprovedBy = $null
    })
}

function Add-QualityEvidenceFromFullTrx {
    param([string]$TrxPath)
    $selected = @()
    if (Test-Path $TrxPath) {
        [xml]$trx = Get-Content -Raw $TrxPath
        $selected = @($trx.SelectNodes("//*[local-name()='UnitTestResult']") | Where-Object {
            $_.testName -like "Surface_*" -or
            $_.testName -like "Mobile_navigation_does_not_hide_main*" -or
            $_.testName -eq "Product_dialog_traps_keyboard_focus_and_restores_trigger_on_escape"
        })
    }
    $passedCount = @($selected | Where-Object outcome -EQ "Passed").Count
    $skippedCount = @($selected | Where-Object { $_.outcome -in @("NotExecuted", "Inconclusive") }).Count
    $failedCount = $selected.Count - $passedCount - $skippedCount
    $allPassed = $selected.Count -gt 0 -and $passedCount -eq $selected.Count
    $items.Add([ordered]@{
        Name = "keyboard-page-quality"; Kind = "AutomatedTests"; Status = $(if ($allPassed) { "Passed" } else { "Failed" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $TrxPath; Details = "selected from complete WebView TRX"
        Total = $selected.Count; Passed = $passedCount; Failed = $failedCount; Skipped = $skippedCount
        VulnerabilityCount = 0; ApprovedBy = $null
    })
}

if (-not $SkipAutomatedExecution) {
    $restore = Invoke-LoggedDotnet "restore-audit" @("restore", "Pos.slnx", "-p:NuGetAudit=true", "-p:NuGetAuditMode=all")
    $build = Invoke-LoggedDotnet "release-build" @("build", "Pos.slnx", "-c", "Release", "--no-restore", "-v:minimal")
    $items.Add([ordered]@{
        Name = "release-build"; Kind = "Build"; Status = $(if ($restore.ExitCode -eq 0 -and $build.ExitCode -eq 0) { "Passed" } else { "Failed" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $build.Artifact; Details = "restore=$($restore.ExitCode); build=$($build.ExitCode)"
        Total = 0; Passed = 0; Failed = 0; Skipped = 0; VulnerabilityCount = 0; ApprovedBy = $null
    })

    $coreTrx = Join-Path $results "core-tests.trx"
    $core = Invoke-LoggedDotnet "core-tests" @("test", "tests/Pos.Core.Tests/Pos.Core.Tests.csproj", "-c", "Release", "--no-restore", "--logger", "trx;LogFileName=core-tests.trx", "--results-directory", $results)
    Add-TestEvidence "core-tests" $coreTrx $core.ExitCode

    $appTrx = Join-Path $results "app-tests.trx"
    $app = Invoke-LoggedDotnet "app-tests" @("test", "tests/Pos.App.Tests/Pos.App.Tests.csproj", "-c", "Release", "--no-restore", "--logger", "trx;LogFileName=app-tests.trx", "--results-directory", $results)
    Add-TestEvidence "app-tests" $appTrx $app.ExitCode

    $migrationTrx = Join-Path $results "migration-restore-tests.trx"
    $migration = Invoke-LoggedDotnet "migration-restore-tests" @("test", "tests/Pos.Core.Tests/Pos.Core.Tests.csproj", "-c", "Release", "--no-build", "--filter", "FullyQualifiedName~CommercialSafetyTests", "--logger", "trx;LogFileName=migration-restore-tests.trx", "--results-directory", $results)
    Add-TestEvidence "migration-restore-tests" $migrationTrx $migration.ExitCode

    # E2E bootstrap is deliberately compiled out of Release. Validate the Release build above,
    # then drive an isolated Debug app; native Release-candidate checks remain signed manual evidence.
    $e2eHarnessBuild = Invoke-LoggedDotnet "e2e-harness-build" @("build", "src/Pos.App/Pos.App.csproj", "-c", "Debug", "--no-restore", "-v:minimal")
    $debugApp = Join-Path $root "src\Pos.App\bin\Debug\net10.0-windows10.0.19041.0\win-x64\Pos.App.exe"
    $env:POS_RUN_WEBVIEW_E2E = "1"
    $env:POS_E2E_APP_PATH = $debugApp
    try {
        $webviewTrx = Join-Path $results "webview-tests.trx"
        $webview = Invoke-LoggedDotnet "webview-tests" @("test", "tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj", "-c", "Release", "--no-build", "--logger", "trx;LogFileName=webview-tests.trx", "--results-directory", $results)
        Add-TestEvidence "webview-tests" $webviewTrx $webview.ExitCode
        Add-QualityEvidenceFromFullTrx $webviewTrx
    }
    finally {
        Remove-Item Env:POS_RUN_WEBVIEW_E2E -ErrorAction SilentlyContinue
        Remove-Item Env:POS_E2E_APP_PATH -ErrorAction SilentlyContinue
        Get-Process Pos.App -ErrorAction SilentlyContinue | Stop-Process -Force
    }

    $previousAudit = $env:NuGetAudit
    $previousMode = $env:NuGetAuditMode
    $env:NuGetAudit = "true"
    $env:NuGetAuditMode = "all"
    try {
        $audit = Invoke-LoggedDotnet "dependency-audit" @("list", "Pos.slnx", "package", "--vulnerable", "--include-transitive", "--format", "json")
    }
    finally {
        $env:NuGetAudit = $previousAudit
        $env:NuGetAuditMode = $previousMode
    }
    $auditText = if (Test-Path $audit.Artifact) { Get-Content -Raw $audit.Artifact } else { "" }
    $vulnerabilityCount = ([regex]::Matches($auditText, '"severity"\s*:')).Count
    $items.Add([ordered]@{
        Name = "dependency-audit"; Kind = "SecurityScan"; Status = $(if ($audit.ExitCode -eq 0 -and $vulnerabilityCount -eq 0) { "Passed" } else { "Failed" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $audit.Artifact; Details = "online NuGet audit exit code $($audit.ExitCode)"
        Total = 0; Passed = 0; Failed = 0; Skipped = 0; VulnerabilityCount = $vulnerabilityCount; ApprovedBy = $null
    })
}

$manual = Get-Content -Raw $evidencePath | ConvertFrom-Json
foreach ($item in $manual.Evidence) {
    if (-not ($items | Where-Object Name -EQ $item.Name)) { $items.Add($item) }
}
$candidate = [ordered]@{
    Commit = $commit
    EvaluatedAt = [DateTimeOffset]::UtcNow.ToString("O")
    MaximumEvidenceAgeHours = $(if ($MaximumEvidenceAgeHours -gt 0) { $MaximumEvidenceAgeHours } else { [int]$manual.MaximumEvidenceAgeHours })
    CleanWorktree = $cleanWorktree
    OpenSeverityOneOrTwoIssues = [int]$manual.OpenSeverityOneOrTwoIssues
    Evidence = $items
}
$candidatePath = Join-Path $OutputDirectory "release-evidence.json"
$candidate | ConvertTo-Json -Depth 8 | Set-Content -Encoding UTF8 $candidatePath

& dotnet run --project tools/Pos.ReleaseGate/Pos.ReleaseGate.csproj -c Release --no-build -- $candidatePath $OutputDirectory
$decisionExitCode = $LASTEXITCODE
Write-Host "Release gate artifacts: $OutputDirectory"
exit $decisionExitCode
