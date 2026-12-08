import AppKit

/// Notes that something was copied and what kind (text/image/file/url). Never the contents.
final class ClipboardMonitor {
    private let rec: Recorder
    private var timer: Timer?
    private var lastChange = NSPasteboard.general.changeCount

    init(recorder: Recorder) { rec = recorder }

    func start() {
        timer = Timer.scheduledTimer(withTimeInterval: 1, repeats: true) { [weak self] _ in self?.check() }
    }

    private func check() {
        let pb = NSPasteboard.general
        guard pb.changeCount != lastChange else { return }
        lastChange = pb.changeCount
        let types = (pb.types ?? []).map(\.rawValue)
        // Password managers mark secrets as concealed/transient: skip them entirely.
        if types.contains(where: { $0.contains("ConcealedType") || $0.contains("TransientType") }) { return }

        let kind: String
        if types.contains("public.file-url") { kind = "file" }
        else if types.contains(where: { $0.hasPrefix("public.png") || $0.hasPrefix("public.tiff") || $0 == "public.jpeg" }) { kind = "image" }
        else if types.contains("public.url") { kind = "url" }
        else if types.contains("public.utf8-plain-text") { kind = "text" }
        else { kind = "other" }

        let front = NSWorkspace.shared.frontmostApplication
        rec.emit(AgentEvent(type: "clipboard_copy", app: front?.localizedName, bundleId: front?.bundleIdentifier,
                            detail: ["kind": kind]))
    }
}
