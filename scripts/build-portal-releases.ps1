param(
    [string[]]$Roles = @('Local', 'LanServer', 'LanClient'),
    [string]$Version = '1.0.0',
    [int]$Build = 1,
    [string]$OutputDirectory = 'artifacts/portal-releases',
    [string]$PortalUrl = '',
    [string]$AdminToken = $env:POS_PORTAL_ADMIN_TOKEN,
    [string]$ReleaseNotes = '',
    [switch]$IncludeAndroid,
    [switch]$SkipWindows,
    [switch]$Publish
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$Roles = @($Roles | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($r in $Roles) {
    if ($r -notin @('Local', 'LanServer', 'LanClient')) {
        throw "Invalid role '$r'. Expected Local, LanServer or LanClient."
    }
}

if (-not [IO.Path]::IsPathRooted($OutputDirectory)) {
    $OutputDirectory = Join-Path $root $OutputDirectory
}
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null

$feedUrl = ''
if (-not [string]::IsNullOrWhiteSpace($PortalUrl)) {
    $feedUrl = $PortalUrl.TrimEnd('/') + '/releases/latest.json'
}

foreach ($role in $Roles) {
    $roleSlug = switch ($role) {
        'Local' { 'local' }
        'LanServer' { 'lan-server' }
        'LanClient' { 'lan-client' }
    }

    if (-not $SkipWindows) {
        $winPublishDir = Join-Path $OutputDirectory "win-$roleSlug-publish"
        Remove-Item -LiteralPath $winPublishDir -Recurse -Force -ErrorAction SilentlyContinue

        Write-Host "=== Publishing Windows ($role) v$Version.$Build ==="
        $winArgs = @(
            'publish', 'src/Pos.Uno/Pos.Uno.csproj',
            '-c', 'Release',
            '-f', 'net10.0-windows10.0.19041.0',
            "-p:PosDeploymentRole=$role",
            "-p:ApplicationDisplayVersion=$Version",
            "-p:ApplicationVersion=$Build",
            '-o', $winPublishDir
        )
        if (-not [string]::IsNullOrWhiteSpace($feedUrl)) {
            $winArgs += "-p:PosUpdateFeedUrl=$feedUrl"
        }
        & dotnet @winArgs
        if ($LASTEXITCODE -ne 0) { throw "Windows publish failed for role $role." }

        if (-not [string]::IsNullOrWhiteSpace($feedUrl)) {
            $feedJson = @{ updateFeedUri = $feedUrl } | ConvertTo-Json -Compress
            Set-Content -Encoding utf8 -Path (Join-Path $winPublishDir 'pos-update-feed.json') -Value $feedJson
        }

        $zipPath = Join-Path $OutputDirectory "orkoi-pos-windows-$roleSlug-$Version.$Build.zip"
        Remove-Item -LiteralPath $zipPath -Force -ErrorAction SilentlyContinue
        Compress-Archive -Path (Join-Path $winPublishDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

        $setupOutDir = Join-Path $OutputDirectory "setup-$roleSlug"
        Remove-Item -LiteralPath $setupOutDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "=== Building 1-click Windows .exe installer ($role) ==="
        $setupArgs = @(
            'publish', 'tools/Pos.WindowsSetup/Pos.WindowsSetup.csproj',
            '-c', 'Release',
            "-p:PayloadZipPath=$zipPath",
            "-p:AppRole=$role",
            "-p:AppDisplayVersion=$Version",
            "-p:AppBuildNumber=$Build",
            "-p:AppUpdateFeedUrl=$feedUrl",
            '-o', $setupOutDir
        )
        & dotnet @setupArgs
        if ($LASTEXITCODE -ne 0) { throw "Windows setup build failed for role $role." }

        $builtExe = Join-Path $setupOutDir 'Pos.WindowsSetup.exe'
        if (-not (Test-Path -LiteralPath $builtExe)) { throw "Expected $builtExe was not produced." }
        $finalExe = Join-Path $OutputDirectory "orkoi-pos-windows-$roleSlug-$Version.$Build-setup.exe"
        Move-Item -LiteralPath $builtExe -Destination $finalExe -Force
        Remove-Item -LiteralPath $winPublishDir -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $setupOutDir -Recurse -Force -ErrorAction SilentlyContinue

        Write-Host "Built Windows installer: $finalExe"
        Write-Host "Built Windows update zip: $zipPath"

        if ($Publish) {
            if ([string]::IsNullOrWhiteSpace($PortalUrl)) { throw 'PortalUrl is required when -Publish is specified.' }
            & "$PSScriptRoot/publish-portal-release.ps1" -PortalUrl $PortalUrl -Platform windows -Role $roleSlug -Version $Version -Build $Build -FilePath $finalExe -AdminToken $AdminToken -ReleaseNotes $ReleaseNotes -Kind installer
            & "$PSScriptRoot/publish-portal-release.ps1" -PortalUrl $PortalUrl -Platform windows -Role $roleSlug -Version $Version -Build $Build -FilePath $zipPath -AdminToken $AdminToken -ReleaseNotes $ReleaseNotes -Kind update
        }
    }

    if ($IncludeAndroid) {
        $androidSdk = $env:ANDROID_HOME
        if ([string]::IsNullOrWhiteSpace($androidSdk)) { $androidSdk = $env:ANDROID_SDK_ROOT }
        if ([string]::IsNullOrWhiteSpace($androidSdk) -or -not (Test-Path (Join-Path $androidSdk 'platforms'))) {
            foreach ($candidate in @('C:\Program Files (x86)\Android\android-sdk', (Join-Path $env:LOCALAPPDATA 'Android\Sdk'))) {
                if (Test-Path (Join-Path $candidate 'platforms')) {
                    $androidSdk = $candidate
                    break
                }
            }
        }
        $roleDigit = switch ($role) { 'Local' { 0 } 'LanServer' { 1 } 'LanClient' { 2 } }
        $androidCode = [int]("$Build$roleDigit")
        $androidPublishDir = Join-Path $OutputDirectory "android-$roleSlug-publish"
        Remove-Item -LiteralPath $androidPublishDir -Recurse -Force -ErrorAction SilentlyContinue

        Write-Host "=== Publishing Android ($role) v$Version (code $androidCode) ==="
        $androidArgs = @(
            'publish', 'src/Pos.Uno/Pos.Uno.csproj',
            '-c', 'Debug',
            '-f', 'net10.0-android',
            '-p:EnablePosAndroid=true',
            "-p:PosDeploymentRole=$role",
            '-p:EmbedAssembliesIntoApk=true',
            '-p:AndroidPackageFormat=apk',
            "-p:ApplicationDisplayVersion=$Version",
            "-p:ApplicationVersion=$androidCode",
            '-m:1',
            '-o', $androidPublishDir
        )
        if (-not [string]::IsNullOrWhiteSpace($androidSdk)) {
            $androidArgs += "-p:AndroidSdkDirectory=$androidSdk"
        }
        if (-not [string]::IsNullOrWhiteSpace($feedUrl)) {
            $androidArgs += "-p:PosUpdateFeedUrl=$feedUrl"
        }
        if (-not [string]::IsNullOrWhiteSpace($env:POS_ANDROID_KEYSTORE_PATH)) {
            $androidArgs += @(
                '-p:AndroidKeyStore=true',
                "-p:AndroidSigningKeyStore=$($env:POS_ANDROID_KEYSTORE_PATH)",
                "-p:AndroidSigningKeyAlias=$($env:POS_ANDROID_KEY_ALIAS)",
                '-p:AndroidSigningKeyPass=env:POS_ANDROID_KEY_PASSWORD',
                '-p:AndroidSigningStorePass=env:POS_ANDROID_KEYSTORE_PASSWORD'
            )
        }
        & dotnet @androidArgs
        if ($LASTEXITCODE -ne 0) { throw "Android publish failed for role $role." }

        $apk = Get-ChildItem -Path $androidPublishDir -Filter '*-Signed.apk' | Select-Object -First 1
        if (-not $apk) { throw "Signed APK not found in $androidPublishDir." }
        $finalApk = Join-Path $OutputDirectory "orkoi-pos-android-$roleSlug-$Version.$androidCode.apk"
        Move-Item -LiteralPath $apk.FullName -Destination $finalApk -Force
        Remove-Item -LiteralPath $androidPublishDir -Recurse -Force -ErrorAction SilentlyContinue
        Write-Host "Built Android APK: $finalApk"

        if ($Publish) {
            & "$PSScriptRoot/publish-portal-release.ps1" -PortalUrl $PortalUrl -Platform android -Role $roleSlug -Version $Version -Build $androidCode -FilePath $finalApk -AdminToken $AdminToken -ReleaseNotes $ReleaseNotes -Kind installer
        }
    }
}
