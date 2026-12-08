#Requires -Version 5.1
<#
.SYNOPSIS
  Builds the Windows installer: dist\ActivityLogger-Setup-<arch>.exe

.DESCRIPTION
  1. Dashboard  -> static export (apps\web\out)
  2. API        -> self-contained (no .NET needed on the user's PC), dashboard copied into api\wwwroot
  3. Agent      -> single self-contained ActivityLogger.exe
  4. Inno Setup -> one installer .exe with a wizard and progress bar

  Requires: .NET 10 SDK, Node.js 20+, Inno Setup 6  (winget install JRSoftware.InnoSetup)

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\windows\build-installer.ps1 -Version 1.2.3
#>
[CmdletBinding()]
param(
    [string]$Version = '0.3.0',
    [ValidateSet('x64', 'arm64')]
    [string]$Arch = $(if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }),
    [switch]$SkipWebBuild
)

$ErrorActionPreference = 'Stop'
$Root  = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Rid   = "win-$Arch"
$Dist  = Join-Path $Root 'dist'
$Stage = Join-Path $Dist "windows-$Arch\stage"

function Invoke-Checked([string]$What, [scriptblock]$Block) {
    & $Block
    if ($LASTEXITCODE -ne 0) { throw "$What failed (exit code $LASTEXITCODE)." }
}

function Find-Iscc {
    $cmd = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    foreach ($dir in @("${env:ProgramFiles(x86)}\Inno Setup 6", "$env:ProgramFiles\Inno Setup 6", "$env:LOCALAPPDATA\Programs\Inno Setup 6")) {
        $p = Join-Path $dir 'ISCC.exe'
        if (Test-Path $p) { return $p }
    }
    throw "Inno Setup 6 was not found. Install it:  winget install JRSoftware.InnoSetup"
}

$iscc = Find-Iscc
if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $Stage | Out-Null

Write-Host "-> [1/4] Dashboard (static export)" -ForegroundColor Cyan
if (-not $SkipWebBuild) {
    Push-Location $Root
    try {
        Invoke-Checked 'npm ci' { & npm.cmd ci --silent }
        Invoke-Checked 'Dashboard build' { & npm.cmd run build:web --silent }
    } finally { Pop-Location }
}
$webOut = Join-Path $Root 'apps\web\out'
if (-not (Test-Path (Join-Path $webOut 'index.html'))) { throw "apps\web\out is missing." }

Write-Host "-> [2/4] API ($Rid, self-contained)" -ForegroundColor Cyan
$apiOut = Join-Path $Stage 'api'
Invoke-Checked 'API publish' {
    & dotnet publish (Join-Path $Root 'apps\api\ActivityLogger.Api.csproj') -c Release -r $Rid --self-contained true `
        -p:Version=$Version -p:DebugType=none -o $apiOut --nologo -v quiet
}
Copy-Item $webOut (Join-Path $apiOut 'wwwroot') -Recurse

Write-Host "-> [3/4] Agent ($Rid, single file)" -ForegroundColor Cyan
Invoke-Checked 'Agent publish' {
    & dotnet publish (Join-Path $Root 'apps\agent-windows\ActivityLogger.Agent.Windows.csproj') -c Release -r $Rid `
        --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:Version=$Version -p:DebugType=none -o $Stage --nologo -v quiet
}

# Shell integration scripts, bundled next to the agent (used by "Install Terminal Integration").
Copy-Item (Join-Path $Root 'scripts\shell-integration') (Join-Path $Stage 'shell-integration') -Recurse -Force

Write-Host "-> [4/4] Installer (Inno Setup)" -ForegroundColor Cyan
Invoke-Checked 'Inno Setup' {
    $numeric = ($Version -split '[-+]')[0]
    & $iscc /Qp "/DAppVersion=$Version" "/DNumericVersion=$numeric" "/DArch=$Arch" "/DStageDir=$Stage" "/DOutputDir=$Dist" `
        (Join-Path $Root 'installer\windows\ActivityLogger.iss')
}

$setup = Join-Path $Dist "ActivityLogger-Setup-$Arch.exe"
$sizeMb = [math]::Round((Get-Item $setup).Length / 1MB, 1)
Write-Host "Built $setup ($sizeMb MB)" -ForegroundColor Green
