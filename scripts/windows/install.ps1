#Requires -Version 5.1
<#
.SYNOPSIS
  Builds the installer from source and runs it silently (for developers).
  Most people should download ActivityLogger-Setup-x64.exe from the GitHub Releases page instead.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\windows\install.ps1
#>
[CmdletBinding()]
param(
    # Install without launching the agent afterwards.
    [switch]$NoStart
)
$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Arch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }

& (Join-Path $PSScriptRoot 'build-installer.ps1') -Arch $Arch
$setup = Join-Path $Root "dist\ActivityLogger-Setup-$Arch.exe"

# Older source installs ran the API + a Node dashboard from %LOCALAPPDATA%\ActivityLogger\{api,web}.
$data = Join-Path $env:LOCALAPPDATA 'ActivityLogger'
Get-CimInstance Win32_Process -Filter "Name = 'node.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like "*ActivityLogger\web*" } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
foreach ($old in 'api', 'web', 'services.json') {
    $p = Join-Path $data $old
    if (Test-Path $p) { Remove-Item $p -Recurse -Force -ErrorAction SilentlyContinue }
}

Write-Host "-> Running $setup (silent)" -ForegroundColor Cyan
$p = Start-Process $setup -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/TASKS=autostart' -Wait -PassThru
if ($p.ExitCode -ne 0) { throw "Installer failed (exit code $($p.ExitCode))." }

$exe = Join-Path $env:LOCALAPPDATA 'Programs\ActivityLogger\ActivityLogger.exe'
if (-not $NoStart) { Start-Process $exe }
Write-Host "Installed. Dashboard: http://localhost:5080  (tray icon bottom-right)" -ForegroundColor Green
