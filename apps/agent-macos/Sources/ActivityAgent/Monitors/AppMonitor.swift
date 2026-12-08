import AppKit
import ApplicationServices

/// Tracks which app is in front, how long it stays there (`app_session`),
/// launches/quits, and the focused window title (needs Accessibility permission).
final class AppMonitor {
    private let rec: Recorder
    private var session: (app: String, bundleId: String?, start: Date)?
    private var suspendReasons: Set<String> = []
    private var titleTimer: Timer?
    private var lastTitle: String?
    private var pendingTitle: (title: String, since: Date)?

    var currentApp: String? { session?.app }

    init(recorder: Recorder) { rec = recorder }

    func start() {
        let nc = NSWorkspace.shared.notificationCenter
        nc.addObserver(forName: NSWorkspace.didActivateApplicationNotification, object: nil, queue: .main) { [weak self] n in
            if let app = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication { self?.activated(app) }
        }
        nc.addObserver(forName: NSWorkspace.didLaunchApplicationNotification, object: nil, queue: .main) { [weak self] n in
            if let app = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication {
                self?.rec.emit(AgentEvent(type: "app_launched", app: app.localizedName, bundleId: app.bundleIdentifier,
                                          detail: ["pid": Int(app.processIdentifier)]))
            }
        }
        nc.addObserver(forName: NSWorkspace.didTerminateApplicationNotification, object: nil, queue: .main) { [weak self] n in
            if let app = n.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication {
                self?.rec.emit(AgentEvent(type: "app_terminated", app: app.localizedName, bundleId: app.bundleIdentifier,
                                          detail: ["pid": Int(app.processIdentifier)]))
            }
        }

        if let front = NSWorkspace.shared.frontmostApplication { openSession(front, at: Date()) }
        titleTimer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.pollTitle() }
    }

    /// Ends the running app session (idle, locked, asleep, paused...). Sessions resume when all reasons clear.
    func suspend(_ reason: String, at date: Date = Date()) {
        let wasActive = suspendReasons.isEmpty
        suspendReasons.insert(reason)
        if wasActive { closeSession(at: date) }
    }

    func resume(_ reason: String) {
        guard suspendReasons.remove(reason) != nil, suspendReasons.isEmpty else { return }
        lastTitle = nil
        if let front = NSWorkspace.shared.frontmostApplication { openSession(front, at: Date()) }
    }

    func stop() { closeSession(at: Date()) }

    private func activated(_ app: NSRunningApplication) {
        let now = Date()
        closeSession(at: now)
        rec.emit(AgentEvent(type: "app_activated", timestamp: now, app: app.localizedName, bundleId: app.bundleIdentifier))
        lastTitle = nil
        pendingTitle = nil
        if suspendReasons.isEmpty { openSession(app, at: now) }
    }

    private func openSession(_ app: NSRunningApplication, at date: Date) {
        guard suspendReasons.isEmpty else { return }
        session = (app.localizedName ?? app.bundleIdentifier ?? "Unknown", app.bundleIdentifier, date)
    }

    private func closeSession(at end: Date) {
        guard let s = session else { return }
        session = nil
        let ms = Int64(end.timeIntervalSince(s.start) * 1000)
        guard ms >= 1000 else { return }
        rec.emit(AgentEvent(type: "app_session", timestamp: s.start, app: s.app, bundleId: s.bundleId,
                            durationMs: ms, detail: ["end": isoFormatter.string(from: end)]))
    }

    /// Emits `window_changed` once a new title has been stable for ~2s (avoids noise from
    /// terminals/progress titles).
    private func pollTitle() {
        guard suspendReasons.isEmpty, AXIsProcessTrusted(),
              let front = NSWorkspace.shared.frontmostApplication else { return }
        if let b = front.bundleIdentifier, Config.titleExcludedBundleIds.contains(b) { return }
        guard let title = focusedWindowTitle(pid: front.processIdentifier), title != lastTitle else {
            pendingTitle = nil
            return
        }
        let now = Date()
        if let p = pendingTitle, p.title == title {
            if now.timeIntervalSince(p.since) >= 2 {
                lastTitle = title
                pendingTitle = nil
                rec.emit(AgentEvent(type: "window_changed", timestamp: p.since, app: front.localizedName,
                                    bundleId: front.bundleIdentifier, title: title))
            }
        } else {
            pendingTitle = (title, now)
        }
    }

    private func focusedWindowTitle(pid: pid_t) -> String? {
        let axApp = AXUIElementCreateApplication(pid)
        AXUIElementSetMessagingTimeout(axApp, 0.25)
        var window: CFTypeRef?
        guard AXUIElementCopyAttributeValue(axApp, kAXFocusedWindowAttribute as CFString, &window) == .success,
              let window, CFGetTypeID(window) == AXUIElementGetTypeID() else { return nil }
        var title: CFTypeRef?
        guard AXUIElementCopyAttributeValue(window as! AXUIElement, kAXTitleAttribute as CFString, &title) == .success,
              let t = title as? String, !t.isEmpty else { return nil }
        return t
    }
}
