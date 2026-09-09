param(
    [Parameter(Mandatory = $true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory = $true)][ValidateRange(1, 65535)][int]$Build,
    [Parameter(Mandatory = $true)][ValidateSet('Pilot', 'Stable')][string]$Channel,
    [Parameter(Mandatory = $true)][string]$Package,
    [Parameter(Mandatory = $true)][ValidatePattern('^https://')][string]$PackageUri,
    [ValidateRange(1, 65535)][int]$MinimumSchemaVersion = 1,
    [ValidateRange(1, 720)][int]$ValidityHours = 168,
    [string]$ReleaseNotes = '',
    [string]$SigningCertificatePath = $env:POS_UPDATE_SIGNING_CERTIFICATE_PATH,
    [string]$SigningCertificatePassword = $env:POS_UPDATE_SIGNING_CERTIFICATE_PASSWORD,
    [string]$ExpectedPublicKeyPem = $env:POS_UPDATE_PUBLIC_KEY_PEM,
    [string]$OutputDirectory = 'artifacts/windows-package'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root
if (-not (Test-Path $Package)) { throw "Package does not exist: $Package" }
if (-not $SigningCertificatePath -or -not (Test-Path $SigningCertificatePath)) { throw 'POS_UPDATE_SIGNING_CERTIFICATE_PATH must reference an ECDSA PFX.' }
if (-not $SigningCertificatePassword) { throw 'POS_UPDATE_SIGNING_CERTIFICATE_PASSWORD is required.' }
if (-not $ExpectedPublicKeyPem) { throw 'POS_UPDATE_PUBLIC_KEY_PEM is required to bind the release artifact to the deployed verifier.' }
if (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$secure = ConvertTo-SecureString $SigningCertificatePassword -AsPlainText -Force
$flags = [Security.Cryptography.X509Certificates.X509KeyStorageFlags]::EphemeralKeySet
$certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($SigningCertificatePath, $secure, $flags)
if ($certificate.NotBefore.ToUniversalTime() -gt [DateTime]::UtcNow -or $certificate.NotAfter.ToUniversalTime() -le [DateTime]::UtcNow) {
    throw 'Update signing certificate is outside its validity window.'
}
$key = [Security.Cryptography.X509Certificates.ECDsaCertificateExtensions]::GetECDsaPrivateKey($certificate)
if ($null -eq $key -or $key.KeySize -ne 256) { throw 'Update signing certificate must contain an ECDSA P-256 private key.' }
$normalizePem = { param([string]$value) (($value -replace '\\n', "`n") -replace '\s', '') }
if ($ExpectedPublicKeyPem -notmatch 'BEGIN CERTIFICATE') {
    throw 'POS_UPDATE_PUBLIC_KEY_PEM must contain the public verifier certificate PEM on the release runner.'
}
$certificateBase64 = [Convert]::ToBase64String($certificate.RawData)
$actualVerifierPem = "-----BEGIN CERTIFICATE-----`n" + (($certificateBase64 -split '(.{64})' | Where-Object { $_ }) -join "`n") + "`n-----END CERTIFICATE-----"
if ((& $normalizePem $actualVerifierPem) -cne (& $normalizePem $ExpectedPublicKeyPem)) {
    throw 'Update signing certificate does not match POS_UPDATE_PUBLIC_KEY_PEM.'
}
try {
    $publishedAt = [DateTimeOffset]::UtcNow
    $manifest = [ordered]@{
        Version = $Version
        Build = $Build
        Channel = $(if ($Channel -eq 'Pilot') { 0 } else { 1 })
        MinimumSchemaVersion = $MinimumSchemaVersion
        PackageUri = $PackageUri
        PackageSha256 = (Get-FileHash $Package -Algorithm SHA256).Hash.ToLowerInvariant()
        PublishedAt = $publishedAt.ToString('O')
        ExpiresAt = $publishedAt.AddHours($ValidityHours).ToString('O')
        ReleaseNotes = $ReleaseNotes
    }
    $payloadBytes = [Text.Encoding]::UTF8.GetBytes(($manifest | ConvertTo-Json -Depth 4 -Compress))
    $signature = $key.SignData($payloadBytes, [Security.Cryptography.HashAlgorithmName]::SHA256)
    if (-not $key.VerifyData($payloadBytes, $signature, [Security.Cryptography.HashAlgorithmName]::SHA256)) {
        throw 'Generated update signature did not verify.'
    }
    $envelope = [ordered]@{
        Payload = [Convert]::ToBase64String($payloadBytes)
        Signature = [Convert]::ToBase64String($signature)
        Algorithm = 'ECDSA-P256-SHA256'
    }
    $path = Join-Path $OutputDirectory "update-$($Channel.ToLowerInvariant()).json"
    $envelope | ConvertTo-Json -Depth 4 | Set-Content -Encoding UTF8 $path
    [ordered]@{
        channel = $Channel
        version = $Version
        build = $Build
        packageSha256 = $manifest.PackageSha256
        signerThumbprint = $certificate.Thumbprint
        verifierCertificateSha256 = ([BitConverter]::ToString(([Security.Cryptography.SHA256]::Create()).ComputeHash($certificate.RawData)) -replace '-', '').ToLowerInvariant()
        generatedAt = [DateTimeOffset]::UtcNow.ToString('O')
    } | ConvertTo-Json | Set-Content -Encoding UTF8 (Join-Path $OutputDirectory 'update-manifest-evidence.json')
    Write-Host "Signed update manifest: $path"
}
finally {
    if ($null -ne $key) { $key.Dispose() }
    $certificate.Dispose()
}
