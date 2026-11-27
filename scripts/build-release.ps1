param(
    [switch]$SelfContained = $true
)

$ErrorActionPreference = "Stop"
$env:PATH = "$env:USERPROFILE\.dotnet;$env:PATH"
$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root "publish\win-x64"

Write-Host "=== Publishing ZynOps Revive (Release win-x64) ===" -ForegroundColor Cyan
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }

$scFlag = if ($SelfContained) { "true" } else { "false" }

dotnet publish (Join-Path $root "src\ZynOps.Revive.App\ZynOps.Revive.App.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained $scFlag `
    -p:PublishReadyToRun=true `
    -o $publishDir

if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed!" }

$isccCandidates = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe"
)
$iscc = $isccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1

if ($iscc) {
    Write-Host "=== Building Windows Installer via Inno Setup ($iscc) ===" -ForegroundColor Cyan
    & $iscc (Join-Path $root "installer\ZynOpsRevive.iss")
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed!" }
    Write-Host "=== Installer created in installer\Output\ ===" -ForegroundColor Green
} else {
    Write-Warning "Inno Setup (ISCC.exe) not found. Published binaries are ready at: $publishDir"
}
