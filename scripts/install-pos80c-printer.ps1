# Installs the POS-80C (80mm ESC/POS, USB print class) queue on Windows.
# MUST run as Administrator:  powershell -ExecutionPolicy Bypass -File scripts\install-pos80c-printer.ps1
# Raw ESC/POS needs a text/raw driver; the IPP "Universal Print Class" driver re-renders and breaks the receipt.

[CmdletBinding()]
param(
    [string]$QueueName = 'POS-80C',
    [string]$PortName  = 'USB001',
    [string]$DriverName = 'Generic / Text Only',
    [switch]$SkipTestPage
)

$ErrorActionPreference = 'Stop'

function Assert-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'Run this script from an elevated PowerShell (Run as Administrator).'
    }
}

Assert-Administrator

Write-Host "Checking the print class device..." -ForegroundColor Cyan
$device = Get-PnpDevice -Class Printer -ErrorAction SilentlyContinue |
    Where-Object { $_.FriendlyName -match 'POS-80' } | Select-Object -First 1
if (-not $device) {
    $device = Get-PnpDevice -ErrorAction SilentlyContinue |
        Where-Object { $_.FriendlyName -match 'POS-80' } | Select-Object -First 1
}
if ($device) {
    Write-Host ("Found device: {0} [{1}]" -f $device.FriendlyName, $device.Status)
} else {
    Write-Warning 'No POS-80* device found. Check the USB cable and that the printer is powered on.'
}

if (-not (Get-PrinterPort -Name $PortName -ErrorAction SilentlyContinue)) {
    Write-Host "Creating port $PortName ..."
    Add-PrinterPort -Name $PortName
}

if (-not (Get-PrinterDriver -Name $DriverName -ErrorAction SilentlyContinue)) {
    Write-Host "Installing printer driver '$DriverName' ..."
    Add-PrinterDriver -Name $DriverName
}

$existing = Get-Printer -Name $QueueName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "Queue '$QueueName' already exists on port $($existing.PortName)."
} else {
    Write-Host "Creating queue '$QueueName' on $PortName ..."
    Add-Printer -Name $QueueName -DriverName $DriverName -PortName $PortName
}

if (-not $SkipTestPage) {
    Write-Host 'Sending an ESC/POS test page (init + text + cut) ...' -ForegroundColor Cyan
    $esc = [char]27
    $gs  = [char]29
    $payload = "$esc@" +
               "$esc" + 'a' + [char]1 +
               "BEANS & BILLS - TEST PRINT`r`n" +
               "80mm / codepage 1258`r`n" +
               "--------------------------------`r`n" +
               "Neu ban doc duoc dong nay,`r`n" +
               "may in da san sang.`r`n`r`n`r`n" +
               "$gs" + 'V' + [char]66 + [char]0
    $temp = Join-Path $env:TEMP ("pos80c-test-{0}.bin" -f ([guid]::NewGuid().ToString('N')))
    [IO.File]::WriteAllBytes($temp, [Text.Encoding]::GetEncoding(1258).GetBytes($payload))
    try {
        Get-Content -Path $temp -Encoding Byte -ReadCount 0 |
            Out-Printer -Name $QueueName
        Write-Host 'Test page submitted. Check the paper.' -ForegroundColor Green
    } catch {
        Write-Warning ("Raw test page failed: {0}. Use the POS app's 'In ban thu' with adapter WindowsRaw instead." -f $_.Exception.Message)
    } finally {
        Remove-Item $temp -ErrorAction SilentlyContinue
    }
}

Write-Host ''
Write-Host 'Next: POS → Cai dat → May in & HDĐT:' -ForegroundColor Cyan
Write-Host "  Adapter      : WindowsRaw"
Write-Host "  Queue name   : $QueueName"
Write-Host '  Paper width  : 80 mm'
Write-Host '  Codepage     : 1258'
