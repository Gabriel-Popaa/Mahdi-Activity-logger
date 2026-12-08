import CoreGraphics
import Foundation

/// Detects when there has been no keyboard/mouse input for `Config.idleThreshold` seconds.
final class IdleMonitor {
    private let rec: Recorder
    private var timer: Timer?
    private var idleSince: Date?
    var onIdle: ((Date) -> Void)?
    var onActive: (() -> Void)?

    var isIdle: Bool { idleSince != nil }

    init(recorder: Recorder) { rec = recorder }

    func start() {
        timer = Timer.scheduledTimer(withTimeInterval: 5, repeats: true) { [weak self] _ in self?.check() }
    }

    private func check() {
        let anyInput = CGEventType(rawValue: ~0)!
        let seconds = CGEventSource.secondsSinceLastEventType(.combinedSessionState, eventType: anyInput)

        if idleSince == nil, seconds >= Config.idleThreshold {
            let start = Date().addingTimeInterval(-seconds)
            idleSince = start
            rec.emit(AgentEvent(type: "idle_start", timestamp: start, detail: ["thresholdSeconds": Config.idleThreshold]))
            onIdle?(start)
        } else if let start = idleSince, seconds < 5 {
            idleSince = nil
            rec.emit(AgentEvent(type: "idle_end", durationMs: Int64(Date().timeIntervalSince(start) * 1000)))
            onActive?()
        }
    }
}
