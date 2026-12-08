import Foundation

/// Pushes unsynced local events to the backend API in batches. Safe to retry:
/// the API de-duplicates by event id.
final class Syncer {
    private let store: EventStore
    private var timer: Timer?
    private var inFlight = false
    private let batchSize = 500

    private(set) var lastError: String?
    private(set) var lastSuccess: Date?
    var onStatusChange: (() -> Void)?

    init(store: EventStore) { self.store = store }

    func start() {
        timer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in self?.flush() }
        flush()
    }

    func flush() {
        guard !inFlight else { return }
        let batch = store.unsynced(limit: batchSize)
        guard !batch.isEmpty else { return }

        let payload: [String: Any] = [
            "deviceId": Config.deviceId,
            "deviceName": Host.current().localizedName ?? "Mac",
            "userName": NSUserName(),
            "osVersion": ProcessInfo.processInfo.operatingSystemVersionString,
            "agentVersion": Config.agentVersion,
            "platform": "macos",
            "events": batch.map(\.json),
        ]
        guard let body = try? JSONSerialization.data(withJSONObject: payload) else { return }

        var req = URLRequest(url: Config.apiURL.appendingPathComponent("api/events"))
        req.httpMethod = "POST"
        req.timeoutInterval = 10
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.setValue(Config.apiKey, forHTTPHeaderField: "X-Api-Key")
        req.httpBody = body

        inFlight = true
        URLSession.shared.dataTask(with: req) { [weak self] _, response, error in
            DispatchQueue.main.async {
                guard let self else { return }
                self.inFlight = false
                let status = (response as? HTTPURLResponse)?.statusCode ?? 0
                if (200..<300).contains(status) {
                    self.store.markSynced(batch.map(\.id))
                    self.lastError = nil
                    self.lastSuccess = Date()
                    if batch.count == self.batchSize { self.flush() }
                } else {
                    self.lastError = error?.localizedDescription ?? "HTTP \(status)"
                }
                self.onStatusChange?()
            }
        }.resume()
    }
}
