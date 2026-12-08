#Requires -Version 5.1
<#
.SYNOPSIS
  Uninstalls Activity Logger (same as Settings > Apps > Activity Logger > Uninstall).
  Recorded data is kept unless you pass -Purge.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\windows\uninstall.ps1 -Purge
#>
[CmdletBinding()]
param([switch]$Purge)

$ErrorActionPreference = 'Stop'
$Data   = Join-Path $env:LOCALAPPDATA 'ActivityLogger'
$AppDir = Join-Path $env:LOCALAPPDATA 'Programs\ActivityLogger'
$uninstaller = Get-ChildItem $AppDir -Filter 'unins*.exe' -ErrorAction SilentlyContinue | Select-Object -First 1

if ($uninstaller) {
    $p = Start-Process $uninstaller.FullName -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru
    if ($p.ExitCode -ne 0) { throw "Uninstaller failed (exit code $($p.ExitCode))." }
} else {
    # Older source installs had no uninstaller.
    Get-Process -Name 'ActivityLogger', 'ActivityLogger.Api' -ErrorAction SilentlyContinue | Stop-Process -Force
    Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'ActivityLogger' -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Activity Logger.lnk') -ErrorAction SilentlyContinue
    if (Test-Path $AppDir) { Remove-Item $AppDir -Recurse -Force }
}
foreach ($old in 'api', 'web', 'services.json') {
    $p = Join-Path $Data $old
    if (Test-Path $p) { Remove-Item $p -Recurse -Force }
}

if ($Purge -and (Test-Path $Data)) {
    Remove-Item $Data -Recurse -Force
    Write-Host 'Uninstalled and recorded data deleted.' -ForegroundColor Green
} else {
    Write-Host "Uninstalled. Your data is still in $Data (run with -Purge to delete it)." -ForegroundColor Green
}
