import AppKit

/// Counts keystrokes, clicks and scrolls per minute. Only counts are stored — never which keys.
/// Keyboard counting requires Accessibility permission.
final class InputMonitor {
    private let rec: Recorder
    private var monitors: [Any] = []
    private var timer: Timer?
    private var keys = 0, clicks = 0, scrolls = 0
    private var windowStart = Date()

    init(recorder: Recorder) { rec = recorder }

    func start() {
        installMonitors()
        timer = Timer.scheduledTimer(withTimeInterval: 60, repeats: true) { [weak self] _ in self?.flush() }
    }

    /// Call again after Accessibility is granted so the keyboard monitor starts receiving events.
    func installMonitors() {
        monitors.forEach { NSEvent.removeMonitor($0) }
        monitors = [
            NSEvent.addGlobalMonitorForEvents(matching: .keyDown) { [weak self] _ in self?.keys += 1 },
            NSEvent.addGlobalMonitorForEvents(matching: [.leftMouseDown, .rightMouseDown, .otherMouseDown]) { [weak self] _ in
                self?.clicks += 1
            },
            NSEvent.addGlobalMonitorForEvents(matching: .scrollWheel) { [weak self] _ in self?.scrolls += 1 },
        ].compactMap { $0 }
    }

    func flush() {
        let now = Date()
        defer { keys = 0; clicks = 0; scrolls = 0; windowStart = now }
        guard keys + clicks + scrolls > 0 else { return }
        let front = NSWorkspace.shared.frontmostApplication
        rec.emit(AgentEvent(type: "input_activity", timestamp: windowStart,
                            app: front?.localizedName, bundleId: front?.bundleIdentifier,
                            durationMs: Int64(now.timeIntervalSince(windowStart) * 1000),
                            detail: ["keys": keys, "clicks": clicks, "scrolls": scrolls]))
    }
}
