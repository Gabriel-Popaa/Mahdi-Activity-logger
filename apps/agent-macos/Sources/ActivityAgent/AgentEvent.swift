import Foundation

/// One activity record. Never contains typed text or clipboard contents.
struct AgentEvent {
    var id = UUID()
    let type: String
    var timestamp = Date()
    var app: String? = nil
    var bundleId: String? = nil
    var title: String? = nil
    var path: String? = nil
    var durationMs: Int64? = nil
    var detail: [String: Any]? = nil

    var detailJSON: String? {
        guard let detail, JSONSerialization.isValidJSONObject(detail),
              let data = try? JSONSerialization.data(withJSONObject: detail) else { return nil }
        return String(data: data, encoding: .utf8)
    }
}

/// Central place every monitor reports to. Writes to the local SQLite store first.
final class Recorder {
    let store: EventStore
    var paused = false
    var onEvent: ((AgentEvent) -> Void)?

    init(store: EventStore) { self.store = store }

    func emit(_ event: AgentEvent) {
        guard !paused else { return }
        record(event)
    }

    /// Records even while paused (used for pause/resume markers).
    func record(_ event: AgentEvent) {
        store.insert(event)
        onEvent?(event)
    }
}
