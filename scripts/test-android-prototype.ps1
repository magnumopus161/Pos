# Prototype-only Android APK gate. Runtime mode replaces the emulator's existing POS APK,
# preserving its data; use a disposable emulator profile. Never targets physical devices.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ApkPath,
    [string]$AdbPath = 'adb',
    [string]$DeviceSerial,
    [switch]$RunOnEmulator
)

$ErrorActionPreference = 'Stop'
$apk = (Resolve-Path -LiteralPath $ApkPath).Path
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = [System.IO.Compression.ZipFile]::OpenRead($apk)
try {
    $names = @($zip.Entries | ForEach-Object FullName)
    # .NET for Android embeds managed assemblies as lib_<name>.dll.so, not assemblies/*.dll.
    foreach ($assembly in @('Pos.App', 'Pos.Core', 'Pos.Data')) {
        if ($names -notcontains "lib/x86_64/lib_$assembly.dll.so") {
            throw "APK lacks embedded $assembly for x86_64. Disable Fast Deployment and set EmbedAssembliesIntoApk=true."
        }
    }
    if ($names -notcontains 'lib/x86_64/libe_sqlite3.so') { throw 'APK lacks x86_64 SQLite native library.' }
    if ($names -contains 'lib/x86_64/lib_Microsoft.AspNetCore.App.dll.so') {
        throw 'Android prototype must not include ASP.NET Core server runtime.'
    }
    Write-Host 'PASS: APK embeds Pos.App/Core/Data and SQLite for emulator x86_64.'
}
finally { $zip.Dispose() }

if (-not $RunOnEmulator) { return }
if (-not $DeviceSerial) { throw 'Supply -DeviceSerial for an explicitly selected emulator.' }
if (-not $DeviceSerial.StartsWith('emulator-', [StringComparison]::Ordinal)) {
    throw 'Prototype gate only installs on an explicitly selected emulator, not a physical device.'
}
Write-Warning 'This will replace the POS APK on the selected emulator (without clearing data). Use a disposable AVD.'
$adb = (Get-Command $AdbPath -ErrorAction Stop).Source
function Invoke-Adb([string[]]$Arguments) {
    # adb/monkey writes diagnostics to stderr even on success; PowerShell 5 turns
    # redirected native stderr into ErrorRecords under Stop. Check the exit code instead.
    $previousPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $output = & $adb -s $DeviceSerial @Arguments 2>&1
        $exitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $previousPreference }
    if ($exitCode -ne 0) { throw "adb $($Arguments[0]) failed ($exitCode): $output" }
    return $output
}
$boot = (Invoke-Adb -Arguments @('shell', 'getprop', 'sys.boot_completed') | Out-String).Trim()
if ($boot -ne '1') { throw 'Emulator must be fully booted before attempting install.' }
$install = Invoke-Adb -Arguments @('install', '--no-incremental', '-r', $apk)
if (($install | Out-String) -notmatch 'Success') { throw "APK install was not confirmed: $install" }
Invoke-Adb -Arguments @('shell', 'am', 'force-stop', 'com.beansandbills.pos') | Out-Null
Invoke-Adb -Arguments @('logcat', '-c') | Out-Null
# Use monkey instead of a hard-coded MAUI MainActivity hash (which may change with build).
$launch = Invoke-Adb -Arguments @('shell', 'monkey', '-p', 'com.beansandbills.pos', '-c', 'android.intent.category.LAUNCHER', '1')
if (($launch | Out-String) -match 'aborted|No activities found') { throw "Launch failed: $launch" }
$appPid = ''
for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep -Seconds 1
    $appPid = ( & $adb -s $DeviceSerial shell pidof com.beansandbills.pos 2>$null | Out-String).Trim()
    if ($appPid) { break }
}
if (-not $appPid) { throw 'POS process did not start.' }
Start-Sleep -Seconds 20
$crashLog = (Invoke-Adb -Arguments @('logcat', '-d', '-s', 'AndroidRuntime:E', 'MonoDroid:E') | Out-String)
if ($crashLog -match 'FATAL EXCEPTION|UNHANDLED EXCEPTION' -and $crashLog -match 'com.beansandbills.pos|Pos.App') {
    throw "POS emitted a fatal startup exception: $($crashLog.Substring(0, [Math]::Min($crashLog.Length, 1400)))"
}
$stillRunning = (& $adb -s $DeviceSerial shell pidof com.beansandbills.pos 2>$null | Out-String).Trim()
if ($stillRunning -ne $appPid) { throw 'POS crashed or restarted during initial smoke.' }
$activities = (Invoke-Adb -Arguments @('shell', 'dumpsys', 'activity', 'activities') | Out-String)
if ($activities -notmatch 'mResumedActivity[^\r\n]*com\.beansandbills\.pos|topResumedActivity[^\r\n]*com\.beansandbills\.pos') {
    throw 'POS process is alive but its activity is not resumed in the foreground.'
}
Write-Host "PASS: emulator foreground process $appPid survived startup without a fatal exception. UI interaction and LAN behavior NOT verified."
