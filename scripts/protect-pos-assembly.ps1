param(
    [Parameter(Mandatory = $true)][string]$AssemblyPath,
    [Parameter(Mandatory = $true)][string]$HashPath,
    [string]$ControlFlowCliPath = '',
    [string]$ControlFlowCliSha256 = '',
    [string]$DependencyDirectory = ''
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$assembly = [IO.Path]::GetFullPath($AssemblyPath)
if ([IO.Path]::GetFileName($assembly) -cnotin @('Pos.Core.dll', 'Pos.Data.dll') -or
    -not (Test-Path -LiteralPath $assembly -PathType Leaf)) {
    throw 'Expected exactly one Pos.Core.dll or Pos.Data.dll MSIX payload.'
}
$manifest = Join-Path $root '.config/dotnet-tools.json'
if (-not (Test-Path -LiteralPath $manifest)) { throw 'Pinned Obfuscar tool manifest is missing.' }
if ($ControlFlowCliPath -or $ControlFlowCliSha256) {
    if (-not $ControlFlowCliPath -or $ControlFlowCliSha256 -cnotmatch '^[a-fA-F0-9]{64}$' -or
        -not (Test-Path -LiteralPath $ControlFlowCliPath -PathType Leaf) -or
        [IO.Path]::GetFileName($ControlFlowCliPath) -cne 'Confuser.CLI.dll' -or
        (Get-FileHash -LiteralPath $ControlFlowCliPath -Algorithm SHA256).Hash -ne $ControlFlowCliSha256) {
        throw 'Experimental control-flow CLI path/hash invalid; fail closed.'
    }
    $ControlFlowCliPath = [IO.Path]::GetFullPath($ControlFlowCliPath)
    if (-not (Test-Path -LiteralPath (Join-Path ([IO.Path]::GetDirectoryName($ControlFlowCliPath)) 'Confuser.Runtime.dll'))) {
        throw 'Experimental control-flow runtime dependency is missing.'
    }
}
$inputHash = (Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash
$workspace = Join-Path ([IO.Path]::GetTempPath()) ('pos-protect-' + [guid]::NewGuid().ToString('N'))
$output = Join-Path $workspace 'output'
New-Item -ItemType Directory -Path $workspace, $output -Force | Out-Null
try {
    # Rename public/private metadata only after proving reflection/serialization safety.
    # Both domain and SQLite implementations currently keep names; hide eligible strings.
    $settings = [xml]'<?xml version="1.0"?><Obfuscator />'
    foreach ($entry in @(
        @('InPath', [IO.Path]::GetDirectoryName($assembly)),
        @('OutPath', $output),
        @('KeepPublicApi', 'true'),
        @('HidePrivateApi', 'false'),
        @('HideStrings', 'true'),
        @('UseUnicodeNames', 'false'),
        @('ReuseNames', 'false')
    )) {
        $var = $settings.CreateElement('Var')
        $var.SetAttribute('name', $entry[0]); $var.SetAttribute('value', $entry[1])
        [void]$settings.DocumentElement.AppendChild($var)
    }
    $module = $settings.CreateElement('Module')
    $module.SetAttribute('file', $assembly)
    [void]$settings.DocumentElement.AppendChild($module)
    $config = Join-Path $workspace 'obfuscar.xml'
    $settings.Save($config)
    Push-Location $root
    try { & dotnet tool run obfuscar.console $config }
    finally { Pop-Location }
    if ($LASTEXITCODE -ne 0) { throw "Obfuscar failed with exit code $LASTEXITCODE (disable ReadyToRun for protected builds)." }
    $protected = Join-Path $output ([IO.Path]::GetFileName($assembly))
    if (-not (Test-Path -LiteralPath $protected -PathType Leaf)) { throw 'Obfuscar did not emit the requested assembly.' }
    $protectedHash = (Get-FileHash -LiteralPath $protected -Algorithm SHA256).Hash
    if ($protectedHash -eq $inputHash) { throw 'Protection did not change the assembly; refusing an unprotected package.' }
    Copy-Item -LiteralPath $protected -Destination $assembly -Force
    if ($ControlFlowCliPath) {
        # Lab-only: no renaming, anti-debug, anti-dump or JIT-hook anti-tamper.
        # Apply switch-based flow transformation after Obfuscar string hiding.
        $flowOutput = Join-Path $workspace 'flow'
        $project = [xml]'<?xml version="1.0"?><project />'
        $project.DocumentElement.SetAttribute('baseDir', [IO.Path]::GetDirectoryName($assembly))
        $project.DocumentElement.SetAttribute('outputDir', $flowOutput)
        $rule = $project.CreateElement('rule')
        $rule.SetAttribute('preset', 'none'); $rule.SetAttribute('pattern', 'true')
        $flow = $project.CreateElement('protection'); $flow.SetAttribute('id', 'ctrl flow')
        $argument = $project.CreateElement('argument'); $argument.SetAttribute('name', 'intensity'); $argument.SetAttribute('value', '5')
        [void]$flow.AppendChild($argument); [void]$rule.AppendChild($flow)
        [void]$project.DocumentElement.AppendChild($rule)
        $flowModule = $project.CreateElement('module'); $flowModule.SetAttribute('path', [IO.Path]::GetFileName($assembly))
        [void]$project.DocumentElement.AppendChild($flowModule)
        if ($DependencyDirectory) {
            if (-not (Test-Path -LiteralPath $DependencyDirectory -PathType Container)) { throw 'Control-flow dependency directory is missing.' }
            $probe = $project.CreateElement('probePath')
            $probe.InnerText = [IO.Path]::GetFullPath($DependencyDirectory)
            [void]$project.DocumentElement.AppendChild($probe)
        }
        $flowConfig = Join-Path $workspace 'control-flow.crproj'
        $project.Save($flowConfig)
        Push-Location ([IO.Path]::GetDirectoryName($ControlFlowCliPath))
        try { & dotnet $ControlFlowCliPath $flowConfig -n }
        finally { Pop-Location }
        if ($LASTEXITCODE -ne 0) { throw 'Experimental control-flow transformation failed.' }
        $flowAssembly = Join-Path $flowOutput ([IO.Path]::GetFileName($assembly))
        if (-not (Test-Path -LiteralPath $flowAssembly -PathType Leaf)) { throw 'Control-flow output missing.' }
        $flowHash = (Get-FileHash -LiteralPath $flowAssembly -Algorithm SHA256).Hash
        if ($flowHash -eq $protectedHash) { throw 'Control-flow transformation did not change the assembly.' }
        Copy-Item -LiteralPath $flowAssembly -Destination $assembly -Force
        $protectedHash = $flowHash
    }
    if ((Get-FileHash -LiteralPath $assembly -Algorithm SHA256).Hash -ne $protectedHash) { throw 'Protected payload hash changed during copy.' }
    $hashFile = [IO.Path]::GetFullPath($HashPath)
    New-Item -ItemType Directory -Path ([IO.Path]::GetDirectoryName($hashFile)) -Force | Out-Null
    [IO.File]::WriteAllText($hashFile, $protectedHash.ToLowerInvariant())
    Write-Host "Protected $([IO.Path]::GetFileName($assembly)) payload SHA-256: $($protectedHash.ToLowerInvariant())"
}
finally {
    Remove-Item -LiteralPath $workspace -Recurse -Force -ErrorAction SilentlyContinue
}
