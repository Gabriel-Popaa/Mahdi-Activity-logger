import AppKit
import SwiftUI

/// Live values shown in the status window. Updated by AppDelegate.
final class StatusModel: ObservableObject {
    @Published var recording = true
    @Published var currentApp: String?
    @Published var eventsToday = 0
    @Published var pending = 0
    @Published var syncError: String?
    @Published var accessibility = false
    @Published var launchAtLogin = false
}

struct StatusActions {
    let togglePause: () -> Void
    let openDashboard: () -> Void
    let grantAccessibility: () -> Void
    let toggleLaunchAtLogin: () -> Void
    let showDataFolder: () -> Void
    let quit: () -> Void
}

/// The window shown when you open the app yourself. The menu bar icon can be hidden
/// (e.g. behind the notch on a full menu bar), so the app must stay reachable without it.
struct StatusView: View {
    @ObservedObject var model: StatusModel
    let actions: StatusActions

    var body: some View {
        VStack(alignment: .leading, spacing: 16) {
            HStack(spacing: 10) {
                Circle()
                    .fill(model.recording ? Color.red : Color.gray)
                    .frame(width: 12, height: 12)
                Text("Activity Logger").font(.title2.bold())
                Spacer()
                Text(model.recording ? "Recording" : "Paused")
                    .font(.callout.weight(.medium))
                    .foregroundStyle(model.recording ? Color.red : Color.secondary)
            }

            Grid(alignment: .leading, horizontalSpacing: 18, verticalSpacing: 8) {
                row("Now", model.currentApp ?? "—")
                row("Events today", model.eventsToday.formatted())
                row("Sync", model.syncError.map { "API offline · \(model.pending) queued (\($0))" }
                    ?? "Connected · \(model.pending) pending")
                row("Accessibility", model.accessibility ? "Granted ✓" : "Not granted: no window titles or key counts")
            }
            .font(.callout)

            if !model.accessibility {
                Button("Grant Accessibility Access…", action: actions.grantAccessibility)
            }

            Toggle("Launch at login", isOn: Binding(
                get: { model.launchAtLogin },
                set: { _ in actions.toggleLaunchAtLogin() }))

            HStack {
                Button(model.recording ? "Pause Recording" : "Resume Recording", action: actions.togglePause)
                Button("Show Data Folder", action: actions.showDataFolder)
                Spacer()
                Button("Open Dashboard", action: actions.openDashboard)
                    .keyboardShortcut(.defaultAction)
            }

            Divider()

            HStack(alignment: .top) {
                Text("Activity Logger keeps running in the menu bar (●) after you close this window. If you can't see the icon, your menu bar is full: on MacBooks with a notch, extra icons are hidden behind it. Open the app again from Finder or Spotlight to show this window.")
                    .font(.footnote)
                    .foregroundStyle(.secondary)
                    .fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: 12)
                Button("Quit", action: actions.quit)
            }
        }
        .padding(20)
        .frame(width: 460)
    }

    private func row(_ label: String, _ value: String) -> some View {
        GridRow {
            Text(label).foregroundStyle(.secondary)
            Text(value).lineLimit(1).truncationMode(.middle)
        }
    }
}

final class StatusWindowController {
    private var window: NSWindow?
    private let model: StatusModel
    private let actions: StatusActions

    init(model: StatusModel, actions: StatusActions) {
        self.model = model
        self.actions = actions
    }

    var isVisible: Bool { window?.isVisible ?? false }

    func show() {
        if window == nil {
            let w = NSWindow(contentViewController: NSHostingController(rootView: StatusView(model: model, actions: actions)))
            w.title = "Activity Logger"
            w.styleMask = [.titled, .closable, .miniaturizable]
            w.isReleasedWhenClosed = false
            w.center()
            window = w
        }
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }
}
