using System.Text;

namespace ActivityLogger.Agent;

/// <summary>
/// Installs/removes the opt-in PowerShell integration that records terminal commands. It copies a hook
/// script into the data folder and dot-sources it from the user's PowerShell profiles (PowerShell 7 and
/// Windows PowerShell 5.1), inside clearly-marked, reversible blocks. Everything is visible and removable.
/// </summary>
public static class WindowsShellIntegration
{
    private const string Begin = "# >>> Activity Logger shell integration >>>";
    private const string End = "# <<< Activity Logger shell integration <<<";

    private static string ScriptPath => Path.Combine(AgentConfig.DataDirectory, "shell-integration.ps1");

    private static IEnumerable<string> ProfilePaths()
    {
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        yield return Path.Combine(docs, "PowerShell", "profile.ps1");         // PowerShell 7 (all hosts)
        yield return Path.Combine(docs, "WindowsPowerShell", "profile.ps1");  // Windows PowerShell 5.1
    }

    public static bool IsInstalled =>
        File.Exists(ScriptPath) && ProfilePaths().Any(p => File.Exists(p) && File.ReadAllText(p).Contains(Begin));

    public static (bool ok, string message) Install()
    {
        try
        {
            File.WriteAllText(ScriptPath, ScriptContent());
        }
        catch (Exception ex) { return (false, $"Couldn't write the hook script: {ex.Message}"); }

        var block = $"{Begin}\r\nif (Test-Path \"{ScriptPath}\") {{ . \"{ScriptPath}\" }}\r\n{End}\r\n";
        var edited = new List<string>();
        foreach (var profile in ProfilePaths())
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(profile)!);
                var existing = File.Exists(profile) ? File.ReadAllText(profile) : "";
                if (existing.Contains(Begin)) continue;
                File.WriteAllText(profile, existing.Length == 0 ? block : existing + "\r\n" + block);
                edited.Add(Path.GetFileName(Path.GetDirectoryName(profile)!));
            }
            catch (Exception ex) { Log.Write($"profile {profile}: {ex.Message}"); }
        }
        var where = edited.Count == 0 ? "already set up" : "added to " + string.Join(" and ", edited);
        return (true, $"Terminal recording {where}.\n\nOpen a new PowerShell window for it to take effect. " +
                      "Commands are recorded with secrets redacted; turn it off anytime from Data Sources.");
    }

    public static (bool ok, string message) Uninstall()
    {
        foreach (var profile in ProfilePaths())
        {
            try
            {
                if (!File.Exists(profile)) continue;
                var text = File.ReadAllText(profile);
                var start = text.IndexOf(Begin, StringComparison.Ordinal);
                var end = text.IndexOf(End, StringComparison.Ordinal);
                if (start < 0 || end < 0) continue;
                text = text.Remove(start, end - start + End.Length);
                File.WriteAllText(profile, text);
            }
            catch (Exception ex) { Log.Write($"uninstall {profile}: {ex.Message}"); }
        }
        try { File.Delete(ScriptPath); } catch { /* ignore */ }
        return (true, "Terminal recording removed. Open a new PowerShell window for it to take effect.");
    }

    /// <summary>Bundled script next to the agent; falls back to an embedded copy for development.</summary>
    private static string ScriptContent()
    {
        var bundled = Path.Combine(AppContext.BaseDirectory, "shell-integration", "activitylogger.ps1");
        if (File.Exists(bundled)) return File.ReadAllText(bundled);
        return Embedded;
    }

    private const string Embedded = """
        $global:ActivityLoggerSpool = Join-Path $env:LOCALAPPDATA 'ActivityLogger\terminal-spool.jsonl'
        $global:ActivityLoggerLastId = 0
        function global:__AL_Record {
          try {
            $h = Get-History -Count 1 -ErrorAction SilentlyContinue
            if (-not $h -or $h.Id -eq $global:ActivityLoggerLastId) { return }
            $global:ActivityLoggerLastId = $h.Id
            $ok = $?
            $dur = 0
            if ($h.EndExecutionTime -and $h.StartExecutionTime) { $dur = [int]($h.EndExecutionTime - $h.StartExecutionTime).TotalMilliseconds }
            $vscode = 0; if ($env:TERM_PROGRAM -eq 'vscode') { $vscode = 1 }
            $obj = [ordered]@{ cmd = [string]$h.CommandLine; cwd = $PWD.Path; exit = $(if ($ok) { 0 } else { 1 }); durationMs = $dur; shell = 'powershell'; vscode = $vscode; ts = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() }
            ($obj | ConvertTo-Json -Compress) | Out-File -FilePath $global:ActivityLoggerSpool -Append -Encoding utf8
          } catch { }
        }
        if (-not $global:ActivityLoggerPromptWrapped) {
          $global:ActivityLoggerOriginalPrompt = $function:prompt
          function global:prompt { __AL_Record; if ($global:ActivityLoggerOriginalPrompt) { & $global:ActivityLoggerOriginalPrompt } else { "PS $($PWD.Path)> " } }
          $global:ActivityLoggerPromptWrapped = $true
        }
        """;
}
