import Foundation

/// The packaged app ships the API (with the dashboard) inside the bundle at
/// Contents/Resources/api/ActivityLogger.Api. This keeps it running while the agent runs.
/// If something already answers on the API port (dev server, older install), it is left alone.
final class ApiSupervisor {
    private let executable: URL?
    private var process: Process?
    private var timer: Timer?
    private var stopping = false
    private var checking = false

    init() {
        let url = Bundle.main.resourceURL?.appendingPathComponent("api/ActivityLogger.Api")
        executable = url.flatMap { FileManager.default.isExecutableFile(atPath: $0.path) ? $0 : nil }
    }

    /// Only supervise when the agent talks to a local API (not a remote production server).
    private var shouldManage: Bool {
        guard executable != nil, let host = Config.apiURL.host else { return false }
        return host == "localhost" || host == "127.0.0.1"
    }

    func start() {
        guard shouldManage else { return }
        check()
        timer = Timer.scheduledTimer(withTimeInterval: 10, repeats: true) { [weak self] _ in self?.check() }
    }

    func stop() {
        stopping = true
        timer?.invalidate()
        guard let p = process, p.isRunning else { return }
        p.terminate()
        let deadline = Date().addingTimeInterval(3)
        while p.isRunning && Date() < deadline { usleep(50_000) }
    }

    private func check() {
        if process?.isRunning == true || checking || stopping { return }
        checking = true
        var req = URLRequest(url: Config.apiURL.appendingPathComponent("api/health"))
        req.timeoutInterval = 2
        URLSession.shared.dataTask(with: req) { [weak self] _, response, _ in
            let healthy = (response as? HTTPURLResponse)?.statusCode == 200
            DispatchQueue.main.async {
                guard let self else { return }
                self.checking = false
                if !healthy { self.launch() }
            }
        }.resume()
    }

    private func launch() {
        guard !stopping, let exe = executable, process?.isRunning != true else { return }
        let p = Process()
        p.executableURL = exe
        p.currentDirectoryURL = exe.deletingLastPathComponent()
        var env = ProcessInfo.processInfo.environment
        env["ASPNETCORE_ENVIRONMENT"] = "Production"
        env["DOTNET_NOLOGO"] = "1"
        env["Urls"] = "http://localhost:\(Config.apiURL.port ?? 5080)"
        p.environment = env
        if let log = Self.logHandle() {
            p.standardOutput = log
            p.standardError = log
        }
        p.terminationHandler = { [weak self] proc in
            NSLog("[ActivityAgent] API exited (%d)", proc.terminationStatus)
            DispatchQueue.main.async { self?.process = nil }
        }
        do {
            try p.run()
            process = p
            NSLog("[ActivityAgent] Started bundled API (pid %d)", p.processIdentifier)
        } catch {
            NSLog("[ActivityAgent] Could not start API: %@", error.localizedDescription)
        }
    }

    private static func logHandle() -> FileHandle? {
        let dir = FileManager.default.homeDirectoryForCurrentUser.appendingPathComponent("Library/Logs/ActivityLogger")
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        let file = dir.appendingPathComponent("api.log")
        if !FileManager.default.fileExists(atPath: file.path) {
            FileManager.default.createFile(atPath: file.path, contents: nil)
        }
        let handle = FileHandle(forWritingAtPath: file.path)
        handle?.seekToEndOfFile()
        return handle
    }
}
