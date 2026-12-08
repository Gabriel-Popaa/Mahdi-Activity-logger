# Activity Logger — records each command you run to a local file (opt-in).
# Installed by the app (Data Sources -> Install Terminal Integration) into your PowerShell profile.
# Remove it from the app, or delete the marked block from your profile.
$global:ActivityLoggerSpool = Join-Path $env:LOCALAPPDATA 'ActivityLogger\terminal-spool.jsonl'
$global:ActivityLoggerLastId = 0

function global:__AL_Record {
  try {
    $h = Get-History -Count 1 -ErrorAction SilentlyContinue
    if (-not $h -or $h.Id -eq $global:ActivityLoggerLastId) { return }
    $global:ActivityLoggerLastId = $h.Id
    $ok = $?
    $dur = 0
    if ($h.EndExecutionTime -and $h.StartExecutionTime) {
      $dur = [int]($h.EndExecutionTime - $h.StartExecutionTime).TotalMilliseconds
    }
    $vscode = 0; if ($env:TERM_PROGRAM -eq 'vscode') { $vscode = 1 }
    $obj = [ordered]@{
      cmd        = [string]$h.CommandLine
      cwd        = $PWD.Path
      exit       = $(if ($ok) { 0 } else { 1 })
      durationMs = $dur
      shell      = 'powershell'
      vscode     = $vscode
      ts         = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    }
    ($obj | ConvertTo-Json -Compress) | Out-File -FilePath $global:ActivityLoggerSpool -Append -Encoding utf8
  } catch { }
}

if (-not $global:ActivityLoggerPromptWrapped) {
  $global:ActivityLoggerOriginalPrompt = $function:prompt
  function global:prompt {
    __AL_Record
    if ($global:ActivityLoggerOriginalPrompt) { & $global:ActivityLoggerOriginalPrompt } else { "PS $($PWD.Path)> " }
  }
  $global:ActivityLoggerPromptWrapped = $true
}
