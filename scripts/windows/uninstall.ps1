#Requires -Version 5.1
<#
.SYNOPSIS
  Removes Activity Logger from this Windows PC. Recorded data is kept unless you pass -Purge.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\windows\uninstall.ps1 -Purge
#>
[CmdletBinding()]
param([switch]$Purge)

$ErrorActionPreference = 'Stop'
$Data   = Join-Path $env:LOCALAPPDATA 'ActivityLogger'
$AppDir = Join-Path $env:LOCALAPPDATA 'Programs\ActivityLogger'

Get-Process -Name 'ActivityLogger', 'ActivityLogger.Api' -ErrorAction SilentlyContinue | Stop-Process -Force
Get-CimInstance Win32_Process -Filter "Name = 'node.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like "*ActivityLogger\web*" } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Start-Sleep -Milliseconds 500

Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'ActivityLogger' -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Activity Logger.lnk') -ErrorAction SilentlyContinue
if (Test-Path $AppDir) { Remove-Item $AppDir -Recurse -Force }
foreach ($sub in 'api', 'web', 'services.json') {
    $p = Join-Path $Data $sub
    if (Test-Path $p) { Remove-Item $p -Recurse -Force }
}

if ($Purge) {
    if (Test-Path $Data) { Remove-Item $Data -Recurse -Force }
    Write-Host 'Uninstalled and recorded data deleted.' -ForegroundColor Green
} else {
    Write-Host "Uninstalled. Your data is still in $Data (run with -Purge to delete it)." -ForegroundColor Green
}
