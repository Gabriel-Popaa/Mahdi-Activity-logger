import Foundation

/// Reads terminal commands the shell integration appends to a spool file (one JSON object per line),
/// and turns them into `terminal_command` events. The shell hook writes the file; this only reads new
/// lines (it never replays old history on startup). Opt-in via Config.collectTerminal.
///
/// Spool line shape: {"cmd","cwd","exit","durationMs","shell","vscode","ts"}
final class TerminalSpoolMonitor {
    private let rec: Recorder
    private let url: URL
    private var offset: UInt64 = 0
    private var buffer = Data()
    private var timer: Timer?

    init(recorder: Recorder, url: URL = Config.terminalSpool) {
        rec = recorder
        self.url = url
    }

    func start() {
        // Start at the current end of file so we don't ingest pre-existing history.
        offset = (try? FileManager.default.attributesOfItem(atPath: url.path)[.size] as? UInt64) ?? 0 ?? 0
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.poll() }
    }

    func stop() { timer?.invalidate() }

    private func poll() {
        guard let handle = try? FileHandle(forReadingFrom: url) else { return }
        defer { try? handle.close() }

        let size = (try? handle.seekToEnd()) ?? 0
        if size < offset { offset = 0; buffer.removeAll() }  // file was rotated/truncated
        guard size > offset else { return }
        try? handle.seek(toOffset: offset)
        let chunk = (try? handle.readToEnd()) ?? Data()
        offset = size
        buffer.append(chunk)

        while let nl = buffer.firstIndex(of: 0x0A) {
            let line = buffer.subdata(in: buffer.startIndex..<nl)
            buffer.removeSubrange(buffer.startIndex...nl)
            handleLine(line)
        }
        if buffer.count > 1_000_000 { buffer.removeAll() }  // runaway guard
    }

    private func handleLine(_ data: Data) {
        guard !data.isEmpty,
              let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              var cmd = (obj["cmd"] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines),
              !cmd.isEmpty else { return }

        if Config.redactTerminal { cmd = Redaction.scrub(cmd) }

        var detail: [String: Any] = [:]
        if let exit = obj["exit"] as? Int ?? (obj["exit"] as? String).flatMap({ Int($0) }) { detail["exit"] = exit }
        if let shell = obj["shell"] as? String { detail["shell"] = shell }
        if let vscode = obj["vscode"] as? Bool, vscode { detail["source"] = "vscode" }
        else if (obj["vscode"] as? Int) == 1 { detail["source"] = "vscode" }

        var durationMs: Int64?
        if let ms = obj["durationMs"] as? Double { durationMs = Int64(ms) }
        else if let ms = obj["durationMs"] as? Int { durationMs = Int64(ms) }

        var ts = Date()
        if let epoch = obj["ts"] as? Double { ts = Date(timeIntervalSince1970: epoch) }
        else if let epoch = obj["ts"] as? Int { ts = Date(timeIntervalSince1970: Double(epoch)) }

        rec.emit(AgentEvent(type: "terminal_command", timestamp: ts,
                            app: (obj["shell"] as? String) ?? "shell",
                            title: cmd,
                            path: obj["cwd"] as? String,
                            durationMs: durationMs,
                            detail: detail.isEmpty ? nil : detail))
    }
}

/// Masks values that look like secrets in a command line, so tokens/passwords are not stored.
enum Redaction {
    private static let patterns: [NSRegularExpression] = {
        let raw = [
            // --password SECRET   -p SECRET   --token=SECRET
            #"(?i)(--?(?:password|passwd|pwd|token|secret|api[-_]?key|access[-_]?key|auth)[ =]+)(\S+)"#,
            // KEY=VALUE where KEY looks sensitive
            #"(?i)\b([A-Z0-9_]*(?:TOKEN|SECRET|PASSWORD|APIKEY|API_KEY|ACCESS_KEY|PRIVATE_KEY)[A-Z0-9_]*=)(\S+)"#,
            // bearer / long opaque tokens
            #"(?i)(bearer )([A-Za-z0-9._\-]{12,})"#,
            #"\b(gh[pousr]_[A-Za-z0-9]{10,})"#,
            #"\b(sk-[A-Za-z0-9]{16,})"#,
        ]
        return raw.compactMap { try? NSRegularExpression(pattern: $0) }
    }()

    static func scrub(_ s: String) -> String {
        var out = s
        for re in patterns {
            let range = NSRange(out.startIndex..<out.endIndex, in: out)
            // Keep the flag/prefix (group 1 if present) and mask the value.
            out = re.stringByReplacingMatches(in: out, range: range, withTemplate: "$1«redacted»")
        }
        return out
    }
}
