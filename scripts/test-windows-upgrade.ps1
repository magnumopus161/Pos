param(
    [Parameter(Mandatory = $true)][string]$OldPackage,
    [Parameter(Mandatory = $true)][string]$NewPackage,
    [string]$OutputDirectory = 'artifacts/windows-upgrade',
    [ValidatePattern('^[0-9a-fA-F]{40}$|^[0-9a-fA-F]{64}$')][string]$CandidateCommit = '',
    [switch]$AllowDestructiveReset,
    [switch]$PreflightOnly
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
$OldPackage = [IO.Path]::GetFullPath($OldPackage)
$NewPackage = [IO.Path]::GetFullPath($NewPackage)
$packageSignatures = @{}
foreach ($path in @($OldPackage, $NewPackage)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Package does not exist: $path" }
    $signature = Get-AuthenticodeSignature -LiteralPath $path
    if ($signature.Status -ne 'Valid') { throw "Package signature is not valid: $path ($($signature.Status))" }
    if ($signature.SignerCertificate.Subject -ne 'CN=Beans and Bills') { throw "Package publisher is not Beans & Bills: $path" }
    # Add-AppxPackage validates trust in machine context, unlike Get-AuthenticodeSignature.
    # CurrentUser-only trust can report Valid above yet fail installation after data reset.
    $machineChain = [Security.Cryptography.X509Certificates.X509Chain]::new($true)
    $machineChain.ChainPolicy.RevocationMode = [Security.Cryptography.X509Certificates.X509RevocationMode]::NoCheck
    try {
        if (-not $machineChain.Build($signature.SignerCertificate)) {
            $status = ($machineChain.ChainStatus | ForEach-Object { $_.Status }) -join ', '
            throw "Package signing chain is not trusted in machine context: $path ($status). No app or data has been removed."
        }
    }
    finally { $machineChain.Dispose() }
    $packageSignatures[$path] = $signature
}
if ((Get-FileHash -LiteralPath $OldPackage -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $NewPackage -Algorithm SHA256).Hash) {
    throw 'Old and new packages are byte-identical; no upgrade can be rehearsed.'
}
$currentCommit = (& git rev-parse HEAD).Trim()
if (-not $CandidateCommit) { $CandidateCommit = $currentCommit }
if ($CandidateCommit -notmatch '^[0-9a-fA-F]{40}$|^[0-9a-fA-F]{64}$') { throw 'CandidateCommit must be a full Git commit hash.' }
if ($CandidateCommit -ne $currentCommit) { throw "CandidateCommit $CandidateCommit does not match checked-out commit $currentCommit." }
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
$dataDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'BeansAndBills\POS'
$existing = Get-AppxPackage -Name 'BeansAndBills.POS' -ErrorAction SilentlyContinue
$cleanProfileAtStart = -not $existing -and -not (Test-Path $dataDirectory)
if ($PreflightOnly) {
    Write-Host 'Package signatures, machine-context trust, hashes and candidate commit passed preflight. No app or data was changed.'
    return
}
if (-not $cleanProfileAtStart -and -not $AllowDestructiveReset) {
    throw 'Upgrade smoke requires a dedicated clean runner. Re-run with -AllowDestructiveReset only after confirming its BeansAndBills.POS data may be deleted.'
}
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
if ($existing) { $existing | Remove-AppxPackage }
if (Test-Path $dataDirectory) { Remove-Item $dataDirectory -Recurse -Force }

function Start-And-StopPos {
    param([string]$FamilyName, [string]$ReadinessMarker = '')
    Start-Process explorer.exe "shell:AppsFolder\$FamilyName!App"
    $deadline = [DateTimeOffset]::UtcNow.AddSeconds(45)
    $process = $null
    $processSeenAt = $null
    do {
        Start-Sleep -Milliseconds 500
        $process = Get-Process 'Pos.App' -ErrorAction SilentlyContinue
        if ($process -and -not $processSeenAt) { $processSeenAt = [DateTimeOffset]::UtcNow }
        $ready = $ReadinessMarker -and (Test-Path -LiteralPath $ReadinessMarker -PathType Leaf)
        $legacyStartupElapsed = -not $ReadinessMarker -and $processSeenAt -and ([DateTimeOffset]::UtcNow - $processSeenAt).TotalSeconds -ge 8
        if ($process -and ($ready -or $legacyStartupElapsed)) { break }
    } while ([DateTimeOffset]::UtcNow -lt $deadline)
    if (-not $process) { throw 'Packaged app did not start.' }
    if ($ReadinessMarker -and -not (Test-Path -LiteralPath $ReadinessMarker -PathType Leaf)) {
        throw 'Candidate process started but did not report database-and-routing readiness within 45 seconds.'
    }
    $process | Stop-Process -Force
    Start-Sleep -Seconds 2
}

$windowsIdentity = [Security.Principal.WindowsIdentity]::GetCurrent()
$evidence = [ordered]@{
    schemaVersion = 1
    candidateCommit = $CandidateCommit.ToLowerInvariant()
    startedAt = [DateTimeOffset]::UtcNow.ToString('O')
    machine = $env:COMPUTERNAME
    userSid = $windowsIdentity.User.Value
    osVersion = [Environment]::OSVersion.VersionString
    cleanProfileAtStart = $cleanProfileAtStart
    dataDirectory = $dataDirectory
    oldPackage = [ordered]@{
        path = $OldPackage
        sha256 = (Get-FileHash -LiteralPath $OldPackage -Algorithm SHA256).Hash.ToLowerInvariant()
        signerSubject = ($packageSignatures[$OldPackage]).SignerCertificate.Subject
        signerThumbprint = ($packageSignatures[$OldPackage]).SignerCertificate.Thumbprint
    }
    newPackage = [ordered]@{
        path = $NewPackage
        sha256 = (Get-FileHash -LiteralPath $NewPackage -Algorithm SHA256).Hash.ToLowerInvariant()
        signerSubject = ($packageSignatures[$NewPackage]).SignerCertificate.Subject
        signerThumbprint = ($packageSignatures[$NewPackage]).SignerCertificate.Thumbprint
    }
    passed = $false
}
try {
    Add-AppxPackage -Path $OldPackage
    $old = Get-AppxPackage -Name 'BeansAndBills.POS' -ErrorAction Stop
    Start-And-StopPos $old.PackageFamilyName
    & dotnet run --project tools/Pos.UpgradeProbe/Pos.UpgradeProbe.csproj -c Release -- seed $dataDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Could not seed the database initialized by the installed prior application.' }

    $readinessMarker = Join-Path $dataDirectory 'runtime-ready.json'
    Remove-Item -LiteralPath $readinessMarker -Force -ErrorAction SilentlyContinue
    Get-ChildItem -LiteralPath $dataDirectory -Filter '.schema-*-prepared' -File -ErrorAction SilentlyContinue | Remove-Item -Force
    Add-AppxPackage -Path $NewPackage -ForceApplicationShutdown
    $new = Get-AppxPackage -Name 'BeansAndBills.POS' -ErrorAction Stop
    if ($new.Version -le $old.Version) { throw "New package version $($new.Version) is not greater than $($old.Version)." }
    if ($new.PublisherId -ne $old.PublisherId -or $new.PackageFamilyName -ne $old.PackageFamilyName) { throw 'Package identity or publisher changed across upgrade.' }
    Start-And-StopPos $new.PackageFamilyName $readinessMarker
    $ready = Get-Content -Raw -LiteralPath $readinessMarker | ConvertFrom-Json
    if ("$($ready.applicationVersion).$($ready.build)" -ne $new.Version.ToString()) {
        throw 'Runtime readiness marker does not match the installed candidate version.'
    }
    $startupSafety = Get-Content -Raw -LiteralPath (Join-Path $dataDirectory 'startup-safety.json') | ConvertFrom-Json
    if ($startupSafety.State -ne 0 -or -not $startupSafety.BackupPath -or -not (Test-Path -LiteralPath $startupSafety.BackupPath -PathType Leaf)) {
        throw 'Candidate did not produce a verified pre-migration backup.'
    }
    & dotnet run --project tools/Pos.UpgradeProbe/Pos.UpgradeProbe.csproj -c Release -- verify-backup $startupSafety.BackupPath
    if ($LASTEXITCODE -ne 0) { throw 'Pre-migration backup did not retain prior-version data.' }
    & dotnet run --project tools/Pos.UpgradeProbe/Pos.UpgradeProbe.csproj -c Release -- verify $dataDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Upgraded data verification failed.' }

    $evidence.runtimeReadyAt = $ready.readyAt
    $evidence.databaseSchemaVersion = $ready.databaseSchemaVersion
    $evidence.preMigrationBackup = $startupSafety.BackupPath
    $evidence.preMigrationBackupSha256 = (Get-FileHash -LiteralPath $startupSafety.BackupPath -Algorithm SHA256).Hash.ToLowerInvariant()
    $new | Remove-AppxPackage
    & dotnet run --project tools/Pos.UpgradeProbe/Pos.UpgradeProbe.csproj -c Release -- verify $dataDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Default uninstall did not retain shop data.' }
    $evidence.oldVersion = $old.Version.ToString(); $evidence.newVersion = $new.Version.ToString()
    $evidence.identity = $new.Name; $evidence.publisherId = $new.PublisherId
    $evidence.uninstallRetainedData = $true
    $evidence.databaseIntegrity = 'ok'
    $evidence.passed = $true
}
catch {
    $evidence.error = $_.Exception.Message
    throw
}
finally {
    Get-Process 'Pos.App' -ErrorAction SilentlyContinue | Stop-Process -Force
    $evidence.completedAt = [DateTimeOffset]::UtcNow.ToString('O')
    $evidence | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'upgrade-evidence.json')
}
Write-Host "Upgrade evidence: $(Join-Path $OutputDirectory 'upgrade-evidence.json')"
