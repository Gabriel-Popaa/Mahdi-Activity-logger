import Foundation

/// Installs/removes the opt-in shell integration that records terminal commands.
/// It writes a hook script into the data folder and sources it from ~/.zshrc and ~/.bashrc,
/// inside clearly-marked, reversible blocks. The hook appends one JSON line per command to the
/// spool file that TerminalSpoolMonitor reads. Everything is visible and user-removable.
enum ShellIntegration {
    private static let beginMarker = "# >>> Activity Logger shell integration >>>"
    private static let endMarker = "# <<< Activity Logger shell integration <<<"

    private static var scriptURL: URL { Config.dataDirectory.appendingPathComponent("shell-integration.sh") }
    private static var rcFiles: [URL] {
        let home = FileManager.default.homeDirectoryForCurrentUser
        return [home.appendingPathComponent(".zshrc"), home.appendingPathComponent(".bashrc")]
    }

    static var isInstalled: Bool {
        FileManager.default.fileExists(atPath: scriptURL.path) &&
            rcFiles.contains { (try? String(contentsOf: $0, encoding: .utf8))?.contains(beginMarker) == true }
    }

    /// The packaged script from the app bundle (single source of truth); falls back to the embedded
    /// copy when running from a plain `swift build` in development.
    private static var scriptContent: String {
        if let url = Bundle.main.resourceURL?.appendingPathComponent("shell-integration/activitylogger.sh"),
           let text = try? String(contentsOf: url, encoding: .utf8) {
            return text
        }
        return embeddedScript
    }

    static func install() -> (ok: Bool, message: String) {
        do {
            try scriptContent.write(to: scriptURL, atomically: true, encoding: .utf8)
        } catch {
            return (false, "Couldn't write the hook script: \(error.localizedDescription)")
        }

        let sourceLine = "\(beginMarker)\n[ -f \"\(scriptURL.path)\" ] && . \"\(scriptURL.path)\"\n\(endMarker)\n"
        var edited: [String] = []
        for rc in rcFiles {
            let existing = (try? String(contentsOf: rc, encoding: .utf8)) ?? ""
            if existing.contains(beginMarker) { continue }
            let updated = existing.isEmpty ? sourceLine : existing + "\n" + sourceLine
            if (try? updated.write(to: rc, atomically: true, encoding: .utf8)) != nil {
                edited.append(rc.lastPathComponent)
            }
        }
        let where_ = edited.isEmpty ? "already set up" : "added to " + edited.joined(separator: " and ")
        return (true, "Terminal recording \(where_).\n\nOpen a new terminal window (or run `source ~/.zshrc`) for it to take effect. Commands are recorded with secrets redacted; turn it off anytime from Data Sources.")
    }

    @discardableResult
    static func uninstall() -> (ok: Bool, message: String) {
        for rc in rcFiles {
            guard var text = try? String(contentsOf: rc, encoding: .utf8), text.contains(beginMarker) else { continue }
            text = removeBlock(from: text)
            try? text.write(to: rc, atomically: true, encoding: .utf8)
        }
        try? FileManager.default.removeItem(at: scriptURL)
        return (true, "Terminal recording removed. Open a new terminal for it to take effect.")
    }

    private static func removeBlock(from text: String) -> String {
        guard let start = text.range(of: beginMarker), let end = text.range(of: endMarker) else { return text }
        var result = text
        let blockRange = start.lowerBound..<end.upperBound
        result.removeSubrange(blockRange)
        return result.replacingOccurrences(of: "\n\n\n", with: "\n\n")
    }

    /// Embedded fallback for development (the packaged app uses the bundled script file).
    private static let embeddedScript = """
    # Activity Logger — records each command you run to a local file (opt-in). Remove from Data Sources.
    ACTIVITYLOGGER_SPOOL="$HOME/Library/Application Support/ActivityLogger/terminal-spool.jsonl"

    _al_json_escape() {
      local s=$1
      s=${s//\\\\/\\\\\\\\}
      s=${s//\\"/\\\\\\"}
      s=${s//$'\\n'/\\\\n}
      s=${s//$'\\t'/\\\\t}
      s=${s//$'\\r'/}
      printf '%s' "$s"
    }

    _al_emit() {
      local cmd=$1 exitcode=$2 dur=$3 shell=$4
      [ -z "$cmd" ] && return
      local vscode=0; [ "$TERM_PROGRAM" = "vscode" ] && vscode=1
      printf '{"cmd":"%s","cwd":"%s","exit":%d,"durationMs":%d,"shell":"%s","vscode":%d,"ts":%d}\\n' \\
        "$(_al_json_escape "$cmd")" "$(_al_json_escape "$PWD")" "${exitcode:-0}" "${dur:-0}" "$shell" "$vscode" "$(date +%s)" \\
        >> "$ACTIVITYLOGGER_SPOOL" 2>/dev/null
    }

    if [ -n "$ZSH_VERSION" ]; then
      _al_preexec() { _AL_CMD=$1; _AL_START=$SECONDS; }
      _al_precmd()  { local e=$?; local d=$(( (SECONDS - ${_AL_START:-$SECONDS}) * 1000 )); _al_emit "$_AL_CMD" "$e" "$d" zsh; _AL_CMD=""; }
      autoload -Uz add-zsh-hook 2>/dev/null && { add-zsh-hook preexec _al_preexec; add-zsh-hook precmd _al_precmd; }
    elif [ -n "$BASH_VERSION" ]; then
      _al_preexec() { [ -n "$COMP_LINE" ] && return; case "$BASH_COMMAND" in _al_*|"$PROMPT_COMMAND") ;; *) _AL_CMD=$BASH_COMMAND; _AL_START=$SECONDS;; esac; }
      _al_precmd()  { local e=$?; local d=$(( (SECONDS - ${_AL_START:-$SECONDS}) * 1000 )); _al_emit "$_AL_CMD" "$e" "$d" bash; _AL_CMD=""; }
      trap '_al_preexec' DEBUG
      case "$PROMPT_COMMAND" in *_al_precmd*) ;; *) PROMPT_COMMAND="_al_precmd${PROMPT_COMMAND:+; $PROMPT_COMMAND}";; esac
    fi
    """
}
