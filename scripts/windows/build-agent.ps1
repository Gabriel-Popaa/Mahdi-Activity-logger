#Requires -Version 5.1
<#
.SYNOPSIS
  Builds the Windows tray agent into apps\agent-windows\publish\ActivityLogger.exe (single self-contained file).
  Run it directly to try the agent without installing:  .\apps\agent-windows\publish\ActivityLogger.exe
#>
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Rid  = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }
$Out  = Join-Path $Root 'apps\agent-windows\publish'

dotnet publish (Join-Path $Root 'apps\agent-windows\ActivityLogger.Agent.Windows.csproj') `
    -c Release -r $Rid --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $Out --nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit code $LASTEXITCODE)." }
Write-Host "Built: $(Join-Path $Out 'ActivityLogger.exe')" -ForegroundColor Green
