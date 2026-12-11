param(
    [string]$Filter = "TestCategory=Uno",
    [string]$TargetFramework = "net10.0-desktop",
    [string]$Configuration = "Debug",
    [string]$Logger = "trx;LogFileName=uno-e2e.trx"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$appProject = Join-Path $root "src\Pos.Uno\Pos.Uno.csproj"
$testProject = Join-Path $root "tests\Pos.E2E.Tests\Pos.E2E.Tests.csproj"
$appDll = Join-Path $root "src\Pos.Uno\bin\$Configuration\$TargetFramework\Pos.Uno.dll"

Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" |
    Where-Object { $_.CommandLine -like "*Pos.Uno.dll*" } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }

Write-Host "Building Pos.Uno ($TargetFramework / $Configuration)..."
dotnet build $appProject -f $TargetFramework -c $Configuration --verbosity minimal
if ($LASTEXITCODE -ne 0) {
    throw "Pos.Uno build failed with exit code $LASTEXITCODE."
}

if (-not (Test-Path $appDll)) {
    throw "Expected Pos.Uno output not found at: $appDll"
}

Write-Host "Building Pos.E2E.Tests ($Configuration)..."
dotnet build $testProject -c $Configuration --verbosity minimal
if ($LASTEXITCODE -ne 0) {
    throw "Pos.E2E.Tests build failed with exit code $LASTEXITCODE."
}

$env:POS_RUN_UNO_E2E = "1"
$env:POS_UNO_DLL_PATH = (Resolve-Path $appDll).Path

Write-Host "Running Uno UIAutomation E2E tests (Filter: $Filter)..."
dotnet test $testProject -c $Configuration --no-build --filter $Filter --logger $Logger
if ($LASTEXITCODE -ne 0) {
    throw "Uno E2E tests failed with exit code $LASTEXITCODE."
}
