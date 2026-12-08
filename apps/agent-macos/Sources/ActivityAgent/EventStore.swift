import Foundation
import SQLite3

private let SQLITE_TRANSIENT = unsafeBitCast(-1, to: sqlite3_destructor_type.self)

struct StoredEvent {
    let id: String
    let type: String
    let timestamp: Date
    let app: String?
    let bundleId: String?
    let title: String?
    let path: String?
    let durationMs: Int64?
    let detail: String?

    var json: [String: Any] {
        var d: [String: Any] = ["id": id, "type": type, "timestamp": isoFormatter.string(from: timestamp)]
        if let app { d["app"] = app }
        if let bundleId { d["bundleId"] = bundleId }
        if let title { d["title"] = title }
        if let path { d["path"] = path }
        if let durationMs { d["durationMs"] = durationMs }
        if let detail, let data = detail.data(using: .utf8),
           let obj = try? JSONSerialization.jsonObject(with: data) { d["detail"] = obj }
        return d
    }
}

/// Local, offline-first SQLite store. Every event lands here; `synced` marks what the API has.
/// Used from the main thread only.
final class EventStore {
    private var db: OpaquePointer?
    let url: URL

    init(url: URL) throws {
        self.url = url
        guard sqlite3_open(url.path, &db) == SQLITE_OK else {
            throw NSError(domain: "EventStore", code: 1,
                          userInfo: [NSLocalizedDescriptionKey: "Cannot open \(url.path)"])
        }
        exec("PRAGMA journal_mode=WAL;")
        exec("""
            CREATE TABLE IF NOT EXISTS events (
                id TEXT PRIMARY KEY,
                type TEXT NOT NULL,
                ts REAL NOT NULL,
                app TEXT, bundle_id TEXT, title TEXT, path TEXT,
                duration_ms INTEGER,
                detail TEXT,
                synced INTEGER NOT NULL DEFAULT 0
            );
            CREATE INDEX IF NOT EXISTS idx_events_sync ON events(synced, ts);
            CREATE INDEX IF NOT EXISTS idx_events_ts ON events(ts);
            """)
    }

    deinit { sqlite3_close(db) }

    func insert(_ e: AgentEvent) {
        let sql = """
            INSERT OR IGNORE INTO events (id, type, ts, app, bundle_id, title, path, duration_ms, detail)
            VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)
            """
        withStatement(sql) { s in
            bind(s, 1, e.id.uuidString)
            bind(s, 2, e.type)
            sqlite3_bind_double(s, 3, e.timestamp.timeIntervalSince1970)
            bind(s, 4, e.app)
            bind(s, 5, e.bundleId)
            bind(s, 6, e.title)
            bind(s, 7, e.path)
            if let d = e.durationMs { sqlite3_bind_int64(s, 8, d) } else { sqlite3_bind_null(s, 8) }
            bind(s, 9, e.detailJSON)
            if sqlite3_step(s) != SQLITE_DONE { logError("insert") }
        }
    }

    func unsynced(limit: Int) -> [StoredEvent] {
        var rows: [StoredEvent] = []
        withStatement("""
            SELECT id, type, ts, app, bundle_id, title, path, duration_ms, detail
            FROM events WHERE synced = 0 ORDER BY ts LIMIT ?
            """) { s in
            sqlite3_bind_int(s, 1, Int32(limit))
            while sqlite3_step(s) == SQLITE_ROW {
                rows.append(StoredEvent(
                    id: text(s, 0) ?? "",
                    type: text(s, 1) ?? "",
                    timestamp: Date(timeIntervalSince1970: sqlite3_column_double(s, 2)),
                    app: text(s, 3), bundleId: text(s, 4), title: text(s, 5), path: text(s, 6),
                    durationMs: sqlite3_column_type(s, 7) == SQLITE_NULL ? nil : sqlite3_column_int64(s, 7),
                    detail: text(s, 8)))
            }
        }
        return rows
    }

    func markSynced(_ ids: [String]) {
        exec("BEGIN;")
        withStatement("UPDATE events SET synced = 1 WHERE id = ?") { s in
            for id in ids {
                sqlite3_reset(s)
                bind(s, 1, id)
                sqlite3_step(s)
            }
        }
        exec("COMMIT;")
    }

    func count(since: Date) -> Int {
        scalar("SELECT COUNT(*) FROM events WHERE ts >= ?") { sqlite3_bind_double($0, 1, since.timeIntervalSince1970) }
    }

    func pendingCount() -> Int {
        scalar("SELECT COUNT(*) FROM events WHERE synced = 0") { _ in }
    }

    // MARK: helpers

    private func scalar(_ sql: String, _ bindArgs: (OpaquePointer) -> Void) -> Int {
        var result = 0
        withStatement(sql) { s in
            bindArgs(s)
            if sqlite3_step(s) == SQLITE_ROW { result = Int(sqlite3_column_int64(s, 0)) }
        }
        return result
    }

    private func exec(_ sql: String) {
        if sqlite3_exec(db, sql, nil, nil, nil) != SQLITE_OK { logError("exec") }
    }

    private func withStatement(_ sql: String, _ body: (OpaquePointer) -> Void) {
        var stmt: OpaquePointer?
        guard sqlite3_prepare_v2(db, sql, -1, &stmt, nil) == SQLITE_OK, let stmt else {
            logError("prepare")
            return
        }
        body(stmt)
        sqlite3_finalize(stmt)
    }

    private func bind(_ s: OpaquePointer, _ i: Int32, _ v: String?) {
        if let v { sqlite3_bind_text(s, i, v, -1, SQLITE_TRANSIENT) } else { sqlite3_bind_null(s, i) }
    }

    private func text(_ s: OpaquePointer, _ i: Int32) -> String? {
        sqlite3_column_text(s, i).map { String(cString: $0) }
    }

    private func logError(_ op: String) {
        NSLog("[ActivityAgent] SQLite %@ failed: %@", op, String(cString: sqlite3_errmsg(db)))
    }
}
