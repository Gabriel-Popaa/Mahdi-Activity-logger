import AppKit

/// Sleep/wake, display sleep, screen lock/unlock and fast-user-switching.
final class SystemMonitor {
    private let rec: Recorder
    /// (reason, isStarting) — e.g. ("locked", true) when the screen locks.
    var onChange: ((String, Bool) -> Void)?

    init(recorder: Recorder) { rec = recorder }

    func start() {
        let ws = NSWorkspace.shared.notificationCenter
        observe(ws, NSWorkspace.willSleepNotification, "system_sleep", reason: "asleep", starting: true)
        observe(ws, NSWorkspace.didWakeNotification, "system_wake", reason: "asleep", starting: false)
        observe(ws, NSWorkspace.screensDidSleepNotification, "display_sleep", reason: "display", starting: true)
        observe(ws, NSWorkspace.screensDidWakeNotification, "display_wake", reason: "display", starting: false)
        observe(ws, NSWorkspace.sessionDidResignActiveNotification, "session_inactive", reason: "session", starting: true)
        observe(ws, NSWorkspace.sessionDidBecomeActiveNotification, "session_active", reason: "session", starting: false)

        let dnc = DistributedNotificationCenter.default()
        observe(dnc, Notification.Name("com.apple.screenIsLocked"), "screen_locked", reason: "locked", starting: true)
        observe(dnc, Notification.Name("com.apple.screenIsUnlocked"), "screen_unlocked", reason: "locked", starting: false)
    }

    private func observe(_ center: NotificationCenter, _ name: Notification.Name, _ type: String,
                         reason: String, starting: Bool) {
        center.addObserver(forName: name, object: nil, queue: .main) { [weak self] _ in
            self?.rec.emit(AgentEvent(type: type))
            self?.onChange?(reason, starting)
        }
    }
}
