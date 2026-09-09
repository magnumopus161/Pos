param(
    [string]$RepositoryRoot = "",
    [string]$OutputDirectory = ""
)

$ErrorActionPreference = "Stop"
$root = if ($RepositoryRoot) { [IO.Path]::GetFullPath($RepositoryRoot) } else { Split-Path -Parent $PSScriptRoot }
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $root "artifacts\documentation-gate" }
elseif (-not [IO.Path]::IsPathRooted($OutputDirectory)) { $OutputDirectory = Join-Path $root $OutputDirectory }

& dotnet run --project (Join-Path $root "tools\Pos.DocumentationGate\Pos.DocumentationGate.csproj") -c Release -- $root $OutputDirectory
exit $LASTEXITCODE
