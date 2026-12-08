#Requires -Version 5.1
<#
.SYNOPSIS
  Installs Activity Logger on this Windows PC (current user only, no admin rights needed).

.DESCRIPTION
  %LOCALAPPDATA%\Programs\ActivityLogger\ActivityLogger.exe   tray agent (records activity)
  %LOCALAPPDATA%\ActivityLogger\api\                          ASP.NET Core API  (http://localhost:5080)
  %LOCALAPPDATA%\ActivityLogger\web\                          Next.js dashboard (http://localhost:3000)
  %LOCALAPPDATA%\ActivityLogger\services.json                 tells the agent how to start the API + dashboard
  HKCU\...\Run\ActivityLogger                                 starts the agent when you sign in

  The tray agent starts the API and dashboard in the background and keeps them running.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\windows\install.ps1
#>
[CmdletBinding()]
param(
    # Install without launching the agent afterwards.
    [switch]$NoStart
)

$ErrorActionPreference = 'Stop'
$Root   = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Data   = Join-Path $env:LOCALAPPDATA 'ActivityLogger'
$AppDir = Join-Path $env:LOCALAPPDATA 'Programs\ActivityLogger'
$Rid    = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }

function Require([string]$Command, [string]$Hint) {
    $c = Get-Command $Command -ErrorAction SilentlyContinue
    if (-not $c) { throw "'$Command' was not found. $Hint" }
    return $c.Source
}
function Invoke-Checked([string]$What, [scriptblock]$Block) {
    & $Block
    if ($LASTEXITCODE -ne 0) { throw "$What failed (exit code $LASTEXITCODE)." }
}

$dotnet = Require 'dotnet' 'Install the .NET 10 SDK:  winget install Microsoft.DotNet.SDK.10'
$node   = Require 'node'   'Install Node.js 20+:      winget install OpenJS.NodeJS.LTS'
$npm    = Require 'npm.cmd' 'npm comes with Node.js; reopen the terminal after installing Node.'

Write-Host "Installing Activity Logger ($Rid) from $Root" -ForegroundColor Cyan

# 0. Stop a running copy (the agent owns the API/web processes).
Get-Process -Name 'ActivityLogger', 'ActivityLogger.Api' -ErrorAction SilentlyContinue | Stop-Process -Force
Get-CimInstance Win32_Process -Filter "Name = 'node.exe'" -ErrorAction SilentlyContinue |
    Where-Object { $_.CommandLine -like "*ActivityLogger\web*" } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Start-Sleep -Milliseconds 500
New-Item -ItemType Directory -Force -Path $Data, $AppDir, (Join-Path $Data 'logs') | Out-Null

# 1. Tray agent: one self-contained .exe, no .NET runtime needed to run it.
Write-Host '-> Building the Windows agent...'
Invoke-Checked 'Agent build' {
    & $dotnet publish (Join-Path $Root 'apps\agent-windows\ActivityLogger.Agent.Windows.csproj') `
        -c Release -r $Rid --self-contained true `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $AppDir --nologo -v quiet
}

# 2. API (framework-dependent: uses the .NET runtime that ships with the SDK).
Write-Host '-> Publishing the API...'
$apiDir = Join-Path $Data 'api'
if (Test-Path $apiDir) { Remove-Item $apiDir -Recurse -Force }
Invoke-Checked 'API publish' {
    & $dotnet publish (Join-Path $Root 'apps\api\ActivityLogger.Api.csproj') `
        -c Release -r $Rid --self-contained false -o $apiDir --nologo -v quiet
}

# 3. Dashboard (Next.js standalone; in this monorepo the server is under apps\web\).
Write-Host '-> Building the dashboard...'
Push-Location $Root
try {
    Invoke-Checked 'npm ci' { & $npm ci --silent }
    Invoke-Checked 'Dashboard build' { & $npm run build:web --silent }
} finally { Pop-Location }

$webDir = Join-Path $Data 'web'
if (Test-Path $webDir) { Remove-Item $webDir -Recurse -Force }
Copy-Item (Join-Path $Root 'apps\web\.next\standalone') $webDir -Recurse
$webApp = Join-Path $webDir 'apps\web'
Copy-Item (Join-Path $Root 'apps\web\.next\static') (Join-Path $webApp '.next\static') -Recurse
$public = Join-Path $Root 'apps\web\public'
if (Test-Path $public) { Copy-Item $public (Join-Path $webApp 'public') -Recurse }

# 4. Tell the agent how to run the local services.
$services = @{
    services = @(
        @{
            name             = 'api'
            command          = (Join-Path $apiDir 'ActivityLogger.Api.exe')
            args             = @()
            workingDirectory = $apiDir
            healthUrl        = 'http://localhost:5080/api/health'
            env              = @{ ASPNETCORE_ENVIRONMENT = 'Production' }
        },
        @{
            name             = 'web'
            command          = $node
            args             = @('server.js')
            workingDirectory = $webApp
            healthUrl        = 'http://localhost:3000'
            env              = @{ PORT = '3000'; HOSTNAME = '127.0.0.1' }
        }
    )
}
$services | ConvertTo-Json -Depth 6 | Set-Content -Path (Join-Path $Data 'services.json') -Encoding UTF8

# 5. Start Menu shortcut + start at sign-in.
$exe = Join-Path $AppDir 'ActivityLogger.exe'
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut((Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs\Activity Logger.lnk'))
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = $AppDir
$lnk.Description = 'Activity Logger'
$lnk.Save()
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (-not (Test-Path $runKey)) { New-Item -Path $runKey -Force | Out-Null }  # missing on brand-new profiles
Set-ItemProperty -Path $runKey -Name 'ActivityLogger' -Value "`"$exe`""

if (-not $NoStart) { Start-Process $exe }

Write-Host ''
Write-Host 'Installed.' -ForegroundColor Green
Write-Host "  Dashboard : http://localhost:3000   (first start can take ~10 s)"
Write-Host "  API       : http://localhost:5080/api/health"
Write-Host "  Data/logs : $Data"
Write-Host "  Agent     : $exe  (tray icon, bottom-right; it may be under the ^ overflow arrow)"
