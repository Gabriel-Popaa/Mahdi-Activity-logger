import AppKit
import CoreServices

/// File created / modified / deleted / renamed under the watched folders (FSEvents).
final class FileMonitor {
    private let rec: Recorder
    private var stream: FSEventStreamRef?
    private var recent: [String: Date] = [:]
    private var reportedCreated: Set<String> = []

    private static let ignoredSuffixes = [".tmp", ".crdownload", ".download", ".part", ".swp", ".lock", "~"]

    init(recorder: Recorder) { rec = recorder }

    func start(paths: [String]) {
        let existing = paths.filter { FileManager.default.fileExists(atPath: $0) }
        guard !existing.isEmpty else { return }

        var context = FSEventStreamContext(version: 0, info: Unmanaged.passUnretained(self).toOpaque(),
                                           retain: nil, release: nil, copyDescription: nil)
        let flags = UInt32(kFSEventStreamCreateFlagFileEvents | kFSEventStreamCreateFlagUseCFTypes
                           | kFSEventStreamCreateFlagIgnoreSelf)
        let callback: FSEventStreamCallback = { _, info, count, paths, flags, _ in
            guard let info else { return }
            let me = Unmanaged<FileMonitor>.fromOpaque(info).takeUnretainedValue()
            let list = Unmanaged<CFArray>.fromOpaque(paths).takeUnretainedValue() as? [String] ?? []
            let flagList = Array(UnsafeBufferPointer(start: flags, count: count))
            me.handle(list, flagList)
        }
        guard let s = FSEventStreamCreate(nil, callback, &context, existing as CFArray,
                                          FSEventStreamEventId(kFSEventStreamEventIdSinceNow), 1.0, flags) else { return }
        FSEventStreamSetDispatchQueue(s, .main)
        FSEventStreamStart(s)
        stream = s
    }

    func stop() {
        guard let s = stream else { return }
        FSEventStreamStop(s)
        FSEventStreamInvalidate(s)
        FSEventStreamRelease(s)
        stream = nil
    }

    private func has(_ f: FSEventStreamEventFlags, _ flag: Int) -> Bool { f & UInt32(flag) != 0 }

    private func handle(_ paths: [String], _ flags: [FSEventStreamEventFlags]) {
        let now = Date()
        recent = recent.filter { now.timeIntervalSince($0.value) < 10 }

        for (path, f) in zip(paths, flags) {
            let name = (path as NSString).lastPathComponent
            if shouldIgnore(path: path, name: name) { continue }
            let exists = FileManager.default.fileExists(atPath: path)

            let type: String
            if has(f, kFSEventStreamEventFlagItemRemoved) && !exists {
                type = "file_deleted"
                reportedCreated.remove(path)
            } else if has(f, kFSEventStreamEventFlagItemRenamed) {
                guard exists else { continue }  // the old name of a rename/move
                type = "file_renamed"
            } else if has(f, kFSEventStreamEventFlagItemCreated) && exists && !reportedCreated.contains(path) {
                type = "file_created"
                reportedCreated.insert(path)
                if reportedCreated.count > 5000 { reportedCreated.removeAll() }
            } else if (has(f, kFSEventStreamEventFlagItemModified) || has(f, kFSEventStreamEventFlagItemCreated)) && exists {
                type = "file_modified"
            } else {
                continue
            }

            let key = type + path
            if let last = recent[key], now.timeIntervalSince(last) < 3 { continue }
            recent[key] = now

            let front = NSWorkspace.shared.frontmostApplication
            rec.emit(AgentEvent(type: type, title: name, path: path, detail: [
                "kind": has(f, kFSEventStreamEventFlagItemIsDir) ? "folder" : "file",
                "frontApp": front?.localizedName ?? "",
            ]))
        }
    }

    private func shouldIgnore(path: String, name: String) -> Bool {
        if name.hasPrefix(".") || name.hasPrefix("~$") { return true }
        if path.contains("/.") { return true }  // inside hidden folders (.git, .cache, ...)
        if path.contains("/node_modules/") { return true }
        return Self.ignoredSuffixes.contains { name.hasSuffix($0) }
    }
}
