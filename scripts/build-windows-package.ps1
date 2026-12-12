param(
    [Parameter(Mandatory = $true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory = $true)][ValidateRange(1, 65535)][int]$Build,
    [ValidateSet('Pilot', 'Stable')][string]$Channel = 'Stable',
    [string]$CertificatePath = $env:POS_SIGNING_CERTIFICATE_PATH,
    [string]$CertificatePassword = $env:POS_SIGNING_CERTIFICATE_PASSWORD,
    [string]$OutputDirectory = 'artifacts/windows-package',
    [switch]$ProtectAssemblies
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
if (-not $CertificatePath -or -not (Test-Path $CertificatePath)) { throw 'POS_SIGNING_CERTIFICATE_PATH must reference a PFX signing certificate.' }
if (-not $CertificatePassword) { throw 'POS_SIGNING_CERTIFICATE_PASSWORD is required and must come from the release secret store.' }
if (-not [IO.Path]::IsPathRooted($CertificatePath)) { $CertificatePath = Join-Path $root $CertificatePath }
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$secure = ConvertTo-SecureString $CertificatePassword -AsPlainText -Force
$storageFlags = [Security.Cryptography.X509Certificates.X509KeyStorageFlags]::UserKeySet -bor [Security.Cryptography.X509Certificates.X509KeyStorageFlags]::PersistKeySet
$certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($CertificatePath, $secure, $storageFlags)
if ($certificate.NotBefore.ToUniversalTime() -gt [DateTime]::UtcNow) { throw 'Signing certificate is not valid yet.' }
if ($certificate.NotAfter.ToUniversalTime() -le [DateTime]::UtcNow) { throw 'Signing certificate is expired.' }
if (-not $certificate.HasPrivateKey) { throw 'Signing certificate does not contain a private key.' }
if ($certificate.Subject -ne 'CN=Beans and Bills') { throw "Signing certificate subject '$($certificate.Subject)' does not match the stable package publisher 'CN=Beans and Bills'." }
$codeSigningOid = '1.3.6.1.5.5.7.3.3'
$eku = @($certificate.Extensions | Where-Object { $_.Oid.Value -eq '2.5.29.37' } | ForEach-Object { $_.EnhancedKeyUsages.Value })
if ($eku.Count -eq 0 -or $codeSigningOid -notin $eku) { throw 'Signing certificate is not valid for code signing.' }

$packageDir = Join-Path $OutputDirectory 'package'
Remove-Item $packageDir -Recurse -Force -ErrorAction SilentlyContinue
$protectedHashPaths = @{
    'Pos.Core.dll' = Join-Path $root 'src/Pos.Uno/obj/protected-core.sha256'
    'Pos.Data.dll' = Join-Path $root 'src/Pos.Uno/obj/protected-data.sha256'
}
foreach ($receipt in $protectedHashPaths.Values) { Remove-Item -LiteralPath $receipt -Force -ErrorAction SilentlyContinue }
if ($ProtectAssemblies) {
    & dotnet tool restore --tool-manifest (Join-Path $root '.config/dotnet-tools.json')
    if ($LASTEXITCODE -ne 0) { throw 'Pinned Obfuscar tool restore failed.' }
}
$store = [Security.Cryptography.X509Certificates.X509Store]::new('My', 'CurrentUser')
$store.Open('ReadWrite')
$alreadyInstalled = @($store.Certificates.Find('FindByThumbprint', $certificate.Thumbprint, $false)).Count -gt 0
if (-not $alreadyInstalled) { $store.Add($certificate) }
$store.Close()
try {
    # Package version is cached in generated manifests; clean first so consecutive channel builds cannot reuse it.
    & dotnet clean src/Pos.Uno/Pos.Uno.csproj -c Release -f net11.0-windows10.0.19041.0 --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw "MSIX clean failed with exit code $LASTEXITCODE." }
    # MSBuild signs by certificate thumbprint, so the PFX password never enters process arguments or logs.
    $protectionProperties = @()
    if ($ProtectAssemblies) { $protectionProperties = @('-p:PosProtectAssemblies=true', '-p:PublishReadyToRun=false') }
    & dotnet publish src/Pos.Uno/Pos.Uno.csproj -c Release -f net11.0-windows10.0.19041.0 `
        -p:WindowsPackageType=MSIX -p:GenerateAppxPackageOnBuild=true -p:AppxPackageSigningEnabled=true `
        -p:PackageCertificateThumbprint=$($certificate.Thumbprint) `
        -p:ApplicationDisplayVersion=$Version -p:ApplicationVersion=$Build -p:AppxPackageVersion="$Version.$Build" `
        -p:AppxPackageDir="$packageDir\" -p:ContinuousIntegrationBuild=true -p:Deterministic=true `
        -p:PosControlFlowCliPath= -p:PosControlFlowCliSha256= `
        $protectionProperties
    if ($LASTEXITCODE -ne 0) { throw "MSIX publish failed with exit code $LASTEXITCODE." }
}
finally {
    if (-not $alreadyInstalled) {
        $store.Open('ReadWrite'); $store.Remove($certificate); $store.Close()
    }
}

$package = Get-ChildItem $packageDir -Recurse -File | Where-Object Extension -In @('.msix', '.msixbundle') | Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (-not $package) { throw 'MSIX output was not produced.' }
$signature = Get-AuthenticodeSignature $package.FullName
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $certificate.Thumbprint) { throw "Package signature verification failed: $($signature.Status)." }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($package.FullName)
try {
    # This is packaging hygiene, not obfuscation: the app's IL and XAML/Skia assets remain
    # inspectable. Never ship symbols, a private key or a local environment file.
    $forbidden = @($archive.Entries | Where-Object {
        $_.FullName -match '(?i)(^|/)(\.env($|\.)|[^/]+\.(pdb|pfx|snk|key|pem)$)'
    })
    if ($forbidden.Count -gt 0) {
        throw "Package contains forbidden diagnostic/secret files: $($forbidden.FullName -join ', ')"
    }
    if ($ProtectAssemblies) {
        $protectedHashes = @{}
        foreach ($name in $protectedHashPaths.Keys) {
            $receipt = $protectedHashPaths[$name]
            if (-not (Test-Path -LiteralPath $receipt)) { throw "Protection receipt for $name was not produced." }
            $expected = ([IO.File]::ReadAllText($receipt)).Trim()
            if ($expected -cnotmatch '^[0-9a-f]{64}$') { throw "Invalid protection receipt for $name." }
            $entry = $archive.GetEntry($name)
            if (-not $entry) { throw "Protected $name is absent from signed MSIX." }
            $sha = [Security.Cryptography.SHA256]::Create()
            $stream = $entry.Open()
            try { $actual = ([BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
            finally { $stream.Dispose(); $sha.Dispose() }
            if ($actual -ne $expected) { throw "Signed MSIX does not contain the protected $name." }
            $protectedHashes[$name] = $actual
        }
    }
    $manifestEntry = $archive.GetEntry('AppxManifest.xml')
    if (-not $manifestEntry) { throw 'Signed package does not contain AppxManifest.xml.' }
    $reader = [IO.StreamReader]::new($manifestEntry.Open())
    try { [xml]$manifestXml = $reader.ReadToEnd() } finally { $reader.Dispose() }
} finally { $archive.Dispose() }
$identity = $manifestXml.Package.Identity
$expectedPackageVersion = "$Version.$Build"
if ($identity.Name -ne 'BeansAndBills.POS' -or $identity.Publisher -ne 'CN=Beans and Bills' -or $identity.Version -ne $expectedPackageVersion) {
    throw "Package manifest identity/version mismatch: $($identity.Name), $($identity.Publisher), $($identity.Version)."
}
$hash = (Get-FileHash $package.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$evidence = [ordered]@{
    product = 'Beans & Bills POS'; identity = 'BeansAndBills.POS'; publisher = 'CN=Beans and Bills'
    version = $Version; build = $Build; packageVersion = $expectedPackageVersion; channel = $Channel; commit = (& git rev-parse HEAD).Trim()
    package = $package.FullName; sha256 = $hash; size = $package.Length
    signatureStatus = $signature.Status.ToString(); signerThumbprint = $certificate.Thumbprint
    protection = $(if ($ProtectAssemblies) { 'obfuscar-core-data-2.2.50-string-hiding' } else { 'none' })
    protectedCoreSha256 = $(if ($ProtectAssemblies) { $protectedHashes['Pos.Core.dll'] } else { $null })
    protectedDataSha256 = $(if ($ProtectAssemblies) { $protectedHashes['Pos.Data.dll'] } else { $null })
    certificateNotAfter = $certificate.NotAfter.ToUniversalTime().ToString('O'); builtAt = [DateTimeOffset]::UtcNow.ToString('O')
}
$evidencePath = Join-Path $OutputDirectory 'package-evidence.json'
$evidence | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 $evidencePath
"$hash  $($package.Name)" | Set-Content -Encoding ASCII (Join-Path $OutputDirectory 'SHA256SUMS.txt')
Write-Host "Signed package: $($package.FullName)"
Write-Host "Evidence: $evidencePath"
