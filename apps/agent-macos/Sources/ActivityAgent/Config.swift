import Foundation

/// Settings. Override any of them with `defaults write com.activitylogger.agent <key> <value>`.
enum Config {
    static var agentVersion: String {
        Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "dev"
    }
    private static let defaults = UserDefaults.standard

    static var apiURL: URL {
        let raw = defaults.string(forKey: "apiURL")
            ?? ProcessInfo.processInfo.environment["ACTIVITY_API_URL"]
            ?? "http://localhost:5080"
        return URL(string: raw) ?? URL(string: "http://localhost:5080")!
    }

    static var apiKey: String {
        defaults.string(forKey: "apiKey")
            ?? ProcessInfo.processInfo.environment["ACTIVITY_API_KEY"]
            ?? "local-dev-key"
    }

    static var dashboardURL: URL {
        // The bundled API serves the dashboard.
        URL(string: defaults.string(forKey: "dashboardURL") ?? "http://localhost:5080")!
    }

    /// Seconds without keyboard/mouse input before the user counts as idle.
    static var idleThreshold: TimeInterval {
        let v = defaults.double(forKey: "idleThresholdSeconds")
        return v > 0 ? v : 120
    }

    static var watchedFolders: [String] {
        if let custom = defaults.stringArray(forKey: "watchedFolders"), !custom.isEmpty { return custom }
        let home = FileManager.default.homeDirectoryForCurrentUser
        return ["Desktop", "Documents", "Downloads"].map { home.appendingPathComponent($0).path }
    }

    /// Apps whose window titles are never recorded (password managers etc.).
    static let titleExcludedBundleIds: Set<String> = [
        "com.apple.keychainaccess",
        "com.apple.Passwords",
        "com.1password.1password",
        "com.agilebits.onepassword7",
        "com.bitwarden.desktop",
    ]

    // MARK: Optional data sources (toggle with `defaults write com.activitylogger.agent <key> -bool true/false`)

    private static func flag(_ key: String, default def: Bool) -> Bool {
        defaults.object(forKey: key) == nil ? def : defaults.bool(forKey: key)
    }

    /// System hardware stats (CPU/RAM/disk/GPU/temp/network). On by default — no privacy concern.
    static var collectSystemMetrics: Bool { flag("collectSystemMetrics", default: true) }
    static var metricsInterval: TimeInterval {
        let v = defaults.double(forKey: "metricsIntervalSeconds"); return v > 0 ? v : 10
    }

    /// Terminal commands via shell integration (reads the spool file the shell hook writes). Opt-in.
    static var collectTerminal: Bool { flag("collectTerminal", default: false) }
    /// Redact values that look like secrets (tokens, passwords) from recorded commands.
    static var redactTerminal: Bool { flag("redactTerminal", default: true) }
    static var terminalSpool: URL { dataDirectory.appendingPathComponent("terminal-spool.jsonl") }

    /// Network connection metadata (which host/app; never content). Opt-in.
    static var collectNetwork: Bool { flag("collectNetwork", default: false) }
    static var networkInterval: TimeInterval {
        let v = defaults.double(forKey: "networkIntervalSeconds"); return v > 0 ? v : 30
    }

    /// Accept events from the browser / VS Code extensions (served by the local API). On by default,
    /// but inert unless you install an extension.
    static var collectExtensions: Bool { flag("collectExtensions", default: true) }

    static var deviceId: String {
        if let id = defaults.string(forKey: "deviceId") { return id }
        let id = UUID().uuidString
        defaults.set(id, forKey: "deviceId")
        return id
    }

    static var dataDirectory: URL {
        let dir = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
            .appendingPathComponent("ActivityLogger", isDirectory: true)
        try? FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        return dir
    }
}

let isoFormatter: ISO8601DateFormatter = {
    let f = ISO8601DateFormatter()
    f.formatOptions = [.withInternetDateTime, .withFractionalSeconds]
    return f
}()
