import Foundation

/// Samples established network connections (via `lsof`) and emits a `network_connection` event the
/// first time each (app, remote host, port) appears. METADATA ONLY — which app talked to which host
/// and port; never any traffic content (that would require decrypting HTTPS, which this does not do).
/// Opt-in via Config.collectNetwork.
final class NetworkMonitor {
    private let rec: Recorder
    private var timer: Timer?
    /// Connections seen recently, with last-seen time, so we emit each new one once.
    private var seen: [String: Date] = [:]

    init(recorder: Recorder) { rec = recorder }

    func start() {
        timer = Timer.scheduledTimer(withTimeInterval: Config.networkInterval, repeats: true) { [weak self] _ in
            self?.sample()
        }
    }

    func stop() { timer?.invalidate() }

    private func sample() {
        DispatchQueue.global(qos: .utility).async { [weak self] in
            guard let self, let output = Self.runLsof() else { return }
            let conns = Self.parse(output)
            DispatchQueue.main.async { self.report(conns) }
        }
    }

    private func report(_ conns: [Conn]) {
        let now = Date()
        // Forget connections not seen for a few minutes so they can be reported again later.
        seen = seen.filter { now.timeIntervalSince($0.value) < 300 }
        for c in conns {
            let key = "\(c.app)|\(c.host)|\(c.port)|\(c.proto)"
            let isNew = seen[key] == nil
            seen[key] = now
            guard isNew else { continue }
            rec.emit(AgentEvent(type: "network_connection", app: c.app, title: "\(c.host):\(c.port)",
                                detail: ["host": c.host, "port": c.port, "proto": c.proto,
                                         "service": Self.service(c.port)]))
        }
    }

    private struct Conn { let app: String; let host: String; let port: Int; let proto: String }

    private static func runLsof() -> String? {
        let p = Process()
        p.executableURL = URL(fileURLWithPath: "/usr/sbin/lsof")
        p.arguments = ["-nP", "-i", "-sTCP:ESTABLISHED", "-F", "cn"]  // -F: machine-readable fields
        let pipe = Pipe()
        p.standardOutput = pipe
        p.standardError = FileHandle.nullDevice
        do { try p.run() } catch { return nil }
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        p.waitUntilExit()
        return String(data: data, encoding: .utf8)
    }

    /// `lsof -F cn` prints records: `p<pid>`, `c<command>`, then `n<local->remote>` per connection.
    private static func parse(_ out: String) -> [Conn] {
        var result: [Conn] = []
        var app = ""
        for line in out.split(separator: "\n") {
            guard let tag = line.first else { continue }
            let value = String(line.dropFirst())
            switch tag {
            case "c": app = value
            case "n":
                guard let arrow = value.range(of: "->") else { continue }  // only outbound/established
                let remote = String(value[arrow.upperBound...])
                guard let (host, port) = splitHostPort(remote), !host.isEmpty, host != "*" else { continue }
                result.append(Conn(app: app, host: host, port: port, proto: "tcp"))
            default: break
            }
        }
        return result
    }

    private static func splitHostPort(_ s: String) -> (String, Int)? {
        // IPv6 like [::1]:443, or host:443
        if s.hasPrefix("["), let close = s.firstIndex(of: "]") {
            let host = String(s[s.index(after: s.startIndex)..<close])
            let rest = s[s.index(after: close)...]
            let port = Int(rest.drop(while: { $0 == ":" })) ?? 0
            return (host, port)
        }
        guard let colon = s.lastIndex(of: ":") else { return nil }
        let host = String(s[..<colon])
        let port = Int(s[s.index(after: colon)...]) ?? 0
        return (host, port)
    }

    private static func service(_ port: Int) -> String {
        switch port {
        case 443: return "https"
        case 80: return "http"
        case 53: return "dns"
        case 22: return "ssh"
        case 587, 465, 993, 995, 143, 110, 25: return "mail"
        default: return String(port)
        }
    }
}
