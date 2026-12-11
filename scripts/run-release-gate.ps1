param(
    [string]$Evidence = "docs/release/release-evidence.template.json",
    [string]$OutputDirectory = "",
    [int]$MaximumEvidenceAgeHours = 24,
    [string]$PackageVersion = "1.0.0",
    [int]$PackageBuild = 1,
    [ValidateSet("Pilot", "Stable")][string]$PackageChannel = "Stable",
    [string]$PackageUri = $env:POS_UPDATE_PACKAGE_URI,
    [string]$OldPackage = $env:POS_OLD_MSIX_PATH,
    [switch]$SkipAutomatedExecution,
    [switch]$ProtectAssemblies
)

$ErrorActionPreference = "Stop"
# Paid subscription cannot be release-approved by the existing Windows-only gate:
# it lacks cross-tier route/store/LAN tests and real portal SMTP/PayOS evidence.
# Keep the pilot off until a dedicated signed-entitlement + commerce gate exists.
if ($env:POS_PORTAL_SUBSCRIPTION_PILOT -eq "1") {
    throw "Subscription pilot is not release-approved: cross-tier authorization, paid-session recovery, portal SMTP/PayOS and independent installation evidence are missing."
}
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

function ConvertTo-OutputRelativePath {
    param([string]$Path)
    $basePath = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $fullPath = [IO.Path]::GetFullPath($Path)
    if (-not $fullPath.StartsWith($basePath, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Release artifact is outside the retained output directory: $fullPath"
    }
    return $fullPath.Substring($basePath.Length)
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
            $_.testName -like "*OperationalShell_NavigatesCoreRoutes_WithoutErrors*" -or
            $_.testName -like "*BackofficeRoutes_AllRenderCleanly_ForAdmin*" -or
            $_.testName -like "*FirstRun_SetupValidation_RejectsEmptyOrMismatchedFields*" -or
            $_.testName -like "*Login_EmptyFields_ShowsFieldValidationErrors*"
        })
    }
    $passedCount = @($selected | Where-Object outcome -EQ "Passed").Count
    $skippedCount = @($selected | Where-Object { $_.outcome -in @("NotExecuted", "Inconclusive") }).Count
    $failedCount = $selected.Count - $passedCount - $skippedCount
    $allPassed = $selected.Count -gt 0 -and $passedCount -eq $selected.Count
    $items.Add([ordered]@{
        Name = "keyboard-page-quality"; Kind = "AutomatedTests"; Status = $(if ($allPassed) { "Passed" } else { "Failed" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $TrxPath; Details = "selected from complete Uno E2E TRX"
        Total = $selected.Count; Passed = $passedCount; Failed = $failedCount; Skipped = $skippedCount
        VulnerabilityCount = 0; ApprovedBy = $null
    })
}

if (-not $SkipAutomatedExecution) {
    $restore = Invoke-LoggedDotnet "restore-audit" @("restore", "Pos.slnx", "-p:Configuration=Release", "-p:NuGetAudit=true", "-p:NuGetAuditMode=all")
    $build = Invoke-LoggedDotnet "release-build" @("build", "Pos.slnx", "-c", "Release", "--no-restore", "-v:minimal")
    $items.Add([ordered]@{
        Name = "release-build"; Kind = "Build"; Status = $(if ($restore.ExitCode -eq 0 -and $build.ExitCode -eq 0) { "Passed" } else { "Failed" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $build.Artifact; Details = "restore=$($restore.ExitCode); build=$($build.ExitCode)"
        Total = 0; Passed = 0; Failed = 0; Skipped = 0; VulnerabilityCount = 0; ApprovedBy = $null
    })

    $documentationOutput = Join-Path $OutputDirectory "documentation-gate"
    $documentation = Invoke-LoggedDotnet "documentation-gate" @("run", "--project", "tools/Pos.DocumentationGate/Pos.DocumentationGate.csproj", "-c", "Release", "--no-build", "--", $root, $documentationOutput)
    $documentationArtifact = Join-Path $documentationOutput "documentation-evidence.json"
    $documentationPayload = if (Test-Path $documentationArtifact) { Get-Content -Raw $documentationArtifact | ConvertFrom-Json } else { $null }
    $documentationTotal = if ($null -ne $documentationPayload) { [int]$documentationPayload.FeatureGuideCount } else { 0 }
    $documentationPassed = $documentation.ExitCode -eq 0 -and $documentationTotal -eq 30 -and $documentationPayload.Status -eq "Passed"
    $items.Add([ordered]@{
        Name = "documentation-gate"; Kind = "AutomatedTests"; Status = $(if ($documentationPassed) { "Passed" } else { "Failed" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $documentationArtifact; Details = "required guides, structure, links, environment catalog and secret checks"
        Total = 30; Passed = $(if ($documentationPassed) { 30 } else { 0 }); Failed = $(if ($documentationPassed) { 0 } else { 1 }); Skipped = 0
        VulnerabilityCount = 0; ApprovedBy = $null
    })

    $packageOutput = Join-Path $OutputDirectory "windows-package"
    $packageLog = Join-Path $OutputDirectory "signed-windows-package.log"
    $packagePassed = $false
    $packageAttempted = [bool]($env:POS_SIGNING_CERTIFICATE_PATH -and $env:POS_SIGNING_CERTIFICATE_PASSWORD)
    if ($packageAttempted) {
        try {
            & "$root\scripts\build-windows-package.ps1" -Version $PackageVersion -Build $PackageBuild -Channel $PackageChannel -OutputDirectory $packageOutput -ProtectAssemblies:$ProtectAssemblies *>&1 | Tee-Object -FilePath $packageLog | Out-Host
            $packagePassed = $LASTEXITCODE -eq 0 -and (Test-Path (Join-Path $packageOutput "package-evidence.json"))
        } catch { $_ | Out-String | Add-Content $packageLog }
    } else { "Signing secrets were not supplied." | Set-Content $packageLog }
    $items.Add([ordered]@{
        Name = "signed-windows-package"; Kind = "Build"; Status = $(if ($packagePassed) { "Passed" } elseif ($packageAttempted) { "Failed" } else { "Missing" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $packageLog; Details = "Fail-closed signed MSIX build and Authenticode verification"
        Total = 0; Passed = 0; Failed = 0; Skipped = 0; VulnerabilityCount = 0; ApprovedBy = $null
    })

    $manifestLog = Join-Path $OutputDirectory "signed-update-manifest.log"
    $manifestAttempted = [bool]($packagePassed -and $PackageUri -and $env:POS_UPDATE_SIGNING_CERTIFICATE_PATH -and $env:POS_UPDATE_SIGNING_CERTIFICATE_PASSWORD -and $env:POS_UPDATE_PUBLIC_KEY_PEM)
    $manifestPassed = $false
    $builtPackage = Get-ChildItem (Join-Path $packageOutput "package") -Recurse -File -ErrorAction SilentlyContinue | Where-Object Extension -In @('.msix', '.msixbundle') | Select-Object -First 1
    if ($manifestAttempted -and $builtPackage) {
        try {
            & "$root\scripts\build-signed-update-manifest.ps1" -Version $PackageVersion -Build $PackageBuild -Channel $PackageChannel `
                -Package $builtPackage.FullName -PackageUri $PackageUri -OutputDirectory $packageOutput *>&1 | Tee-Object -FilePath $manifestLog | Out-Host
            $manifestPassed = $LASTEXITCODE -eq 0 `
                -and (Test-Path (Join-Path $packageOutput "update-$($PackageChannel.ToLowerInvariant()).json")) `
                -and (Test-Path (Join-Path $packageOutput "update-manifest-evidence.json"))
        } catch { $_ | Out-String | Add-Content $manifestLog }
    } else { "Package URI, update-signing secrets, or deployed public verifier key were not supplied." | Set-Content $manifestLog }
    $items.Add([ordered]@{
        Name = "signed-update-manifest"; Kind = "Build"; Status = $(if ($manifestPassed) { "Passed" } elseif ($manifestAttempted) { "Failed" } else { "Missing" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $manifestLog; Details = "ECDSA P-256 signed channel manifest bound to the package checksum"
        Total = 0; Passed = 0; Failed = 0; Skipped = 0; VulnerabilityCount = 0; ApprovedBy = $null
    })

    $upgradeLog = Join-Path $OutputDirectory "install-upgrade-retention.log"
    $upgradePassed = $false
    $newPackage = $builtPackage
    $upgradeAttempted = [bool]($packagePassed -and $OldPackage -and (Test-Path $OldPackage) -and $newPackage)
    if ($upgradeAttempted) {
        try {
            & "$root\scripts\test-windows-upgrade.ps1" -OldPackage $OldPackage -NewPackage $newPackage.FullName `
                -OutputDirectory (Join-Path $OutputDirectory "windows-upgrade") -CandidateCommit $commit *>&1 | Tee-Object -FilePath $upgradeLog | Out-Host
            $upgradeEvidence = Join-Path $OutputDirectory "windows-upgrade\upgrade-evidence.json"
            $upgradePayload = if (Test-Path $upgradeEvidence) { Get-Content -Raw $upgradeEvidence | ConvertFrom-Json } else { $null }
            $upgradePassed = $LASTEXITCODE -eq 0 -and $null -ne $upgradePayload -and $upgradePayload.passed `
                -and $upgradePayload.cleanProfileAtStart -and $upgradePayload.candidateCommit -eq $commit `
                -and $upgradePayload.runtimeReadyAt -and [int]$upgradePayload.databaseSchemaVersion -gt 0 `
                -and $upgradePayload.databaseIntegrity -eq 'ok' -and $upgradePayload.uninstallRetainedData `
                -and $upgradePayload.preMigrationBackupSha256 -match '^[0-9a-f]{64}$'
        } catch { $_ | Out-String | Add-Content $upgradeLog }
    } else { "Old signed package or new signed package was not available." | Set-Content $upgradeLog }
    $items.Add([ordered]@{
        Name = "install-upgrade-retention"; Kind = "AutomatedTests"; Status = $(if ($upgradePassed) { "Passed" } elseif ($upgradeAttempted) { "Failed" } else { "Missing" })
        RecordedAt = [DateTimeOffset]::UtcNow.ToString("O"); Artifact = $(if ($upgradePassed) { $upgradeEvidence } else { $upgradeLog }); Details = "candidate-bound clean-profile install, launch, upgrade, retained data, uninstall retention"
        Total = 1; Passed = $(if ($upgradePassed) { 1 } else { 0 }); Failed = $(if ($upgradePassed) { 0 } else { 1 }); Skipped = 0; VulnerabilityCount = 0; ApprovedBy = $null
    })

    $coreTrx = Join-Path $results "core-tests.trx"
    $core = Invoke-LoggedDotnet "core-tests" @("test", "tests/Pos.Core.Tests/Pos.Core.Tests.csproj", "-c", "Release", "--no-restore", "--logger", "trx;LogFileName=core-tests.trx", "--results-directory", $results)
    Add-TestEvidence "core-tests" $coreTrx $core.ExitCode

    $appTrx = Join-Path $results "app-tests.trx"
    $app = Invoke-LoggedDotnet "app-tests" @("test", "tests/Pos.Uno.Tests/Pos.Uno.Tests.csproj", "-c", "Release", "--no-restore", "--logger", "trx;LogFileName=app-tests.trx", "--results-directory", $results)
    Add-TestEvidence "app-tests" $appTrx $app.ExitCode

    $migrationTrx = Join-Path $results "migration-restore-tests.trx"
    $migration = Invoke-LoggedDotnet "migration-restore-tests" @("test", "tests/Pos.Core.Tests/Pos.Core.Tests.csproj", "-c", "Release", "--no-build", "--filter", "FullyQualifiedName~CommercialSafetyTests", "--logger", "trx;LogFileName=migration-restore-tests.trx", "--results-directory", $results)
    Add-TestEvidence "migration-restore-tests" $migrationTrx $migration.ExitCode

    # E2E bootstrap is deliberately compiled out of Release. Validate the Release build above,
    # then drive an isolated Debug Uno Desktop app; native Release-candidate checks remain signed manual evidence.
    $e2eHarnessBuild = Invoke-LoggedDotnet "e2e-harness-build" @("build", "src/Pos.Uno/Pos.Uno.csproj", "-f", "net10.0-desktop", "-c", "Debug", "-v:minimal")
    $debugApp = Join-Path $root "src\Pos.Uno\bin\Debug\net10.0-desktop\Pos.Uno.dll"
    $env:POS_RUN_UNO_E2E = "1"
    $env:POS_UNO_DLL_PATH = $debugApp
    try {
        $unoE2eTrx = Join-Path $results "uno-e2e-tests.trx"
        $unoE2e = Invoke-LoggedDotnet "webview-tests" @("test", "tests/Pos.E2E.Tests/Pos.E2E.Tests.csproj", "-c", "Release", "--no-build", "--logger", "trx;LogFileName=uno-e2e-tests.trx", "--results-directory", $results)
        Add-TestEvidence "webview-tests" $unoE2eTrx $unoE2e.ExitCode
        Add-QualityEvidenceFromFullTrx $unoE2eTrx
    }
    finally {
        Remove-Item Env:POS_RUN_UNO_E2E -ErrorAction SilentlyContinue
        Remove-Item Env:POS_UNO_DLL_PATH -ErrorAction SilentlyContinue
        Get-Process Pos.Uno -ErrorAction SilentlyContinue | Stop-Process -Force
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

# Bind every generated artifact to the exact candidate and its bytes. A textual path alone is not evidence.
foreach ($item in $items) {
    $item.CandidateCommit = $commit
    if ($item.Artifact -and (Test-Path -LiteralPath $item.Artifact -PathType Leaf)) {
        $artifactFullPath = [IO.Path]::GetFullPath($item.Artifact)
        $item.ArtifactSha256 = (Get-FileHash -LiteralPath $artifactFullPath -Algorithm SHA256).Hash.ToLowerInvariant()
        $item.Artifact = ConvertTo-OutputRelativePath $artifactFullPath
    } else {
        $item.ArtifactSha256 = $null
    }
}

$manual = Get-Content -Raw $evidencePath | ConvertFrom-Json
if ([int]$manual.SchemaVersion -ne 1) { throw "Manual evidence schema must be version 1." }
$manualEvidenceDirectory = Join-Path $OutputDirectory "manual-evidence"
New-Item -ItemType Directory -Path $manualEvidenceDirectory -Force | Out-Null
foreach ($item in $manual.Evidence) {
    if ($items | Where-Object Name -EQ $item.Name) { continue }

    # Passing human evidence must already name this commit and provide a matching digest. Copy it into
    # the retained artifact set so a later report never depends on a mutable external path.
    if ($item.Status -eq "Passed") {
        if ($item.CandidateCommit -ne $commit) { throw "Manual evidence '$($item.Name)' is not bound to candidate $commit." }
        if (-not $item.Artifact) { throw "Manual evidence '$($item.Name)' has no artifact." }
        $sourceArtifact = if ([IO.Path]::IsPathRooted($item.Artifact)) { $item.Artifact } else { Join-Path (Split-Path -Parent $evidencePath) $item.Artifact }
        if (-not (Test-Path -LiteralPath $sourceArtifact -PathType Leaf)) { throw "Manual evidence artifact does not exist: $sourceArtifact" }
        $actualDigest = (Get-FileHash -LiteralPath $sourceArtifact -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actualDigest -ne ([string]$item.ArtifactSha256).ToLowerInvariant()) { throw "Manual evidence '$($item.Name)' SHA-256 does not match." }
        $safeName = ([string]$item.Name -replace '[^a-zA-Z0-9._-]', '_')
        $extension = [IO.Path]::GetExtension($sourceArtifact)
        $retainedArtifact = Join-Path $manualEvidenceDirectory "$safeName$extension"
        Copy-Item -LiteralPath $sourceArtifact -Destination $retainedArtifact -Force
        $item.Artifact = ConvertTo-OutputRelativePath $retainedArtifact
    }
    $items.Add($item)
}
$candidate = [ordered]@{
    SchemaVersion = 1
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
