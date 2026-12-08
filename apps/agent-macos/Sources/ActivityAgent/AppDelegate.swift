import AppKit
import ApplicationServices
import ServiceManagement

final class AppDelegate: NSObject, NSApplicationDelegate, NSMenuDelegate {
    private var statusItem: NSStatusItem!
    private var store: EventStore!
    private var recorder: Recorder!
    private var syncer: Syncer!
    private var appMonitor: AppMonitor!
    private var idleMonitor: IdleMonitor!
    private var systemMonitor: SystemMonitor!
    private var fileMonitor: FileMonitor!
    private var inputMonitor: InputMonitor!
    private var clipboardMonitor: ClipboardMonitor!
    private var trustTimer: Timer?
    private var wasTrusted = AXIsProcessTrusted()

    func applicationDidFinishLaunching(_ notification: Notification) {
        do {
            store = try EventStore(url: Config.dataDirectory.appendingPathComponent("agent.db"))
        } catch {
            NSLog("[ActivityAgent] %@", error.localizedDescription)
            NSApp.terminate(nil)
            return
        }
        recorder = Recorder(store: store)
        syncer = Syncer(store: store)
        appMonitor = AppMonitor(recorder: recorder)
        idleMonitor = IdleMonitor(recorder: recorder)
        systemMonitor = SystemMonitor(recorder: recorder)
        fileMonitor = FileMonitor(recorder: recorder)
        inputMonitor = InputMonitor(recorder: recorder)
        clipboardMonitor = ClipboardMonitor(recorder: recorder)

        idleMonitor.onIdle = { [weak self] since in self?.appMonitor.suspend("idle", at: since) }
        idleMonitor.onActive = { [weak self] in self?.appMonitor.resume("idle") }
        systemMonitor.onChange = { [weak self] reason, starting in
            if starting { self?.appMonitor.suspend(reason) } else { self?.appMonitor.resume(reason) }
        }

        setupStatusItem()

        recorder.record(AgentEvent(type: "agent_started", detail: [
            "version": Config.agentVersion,
            "accessibility": AXIsProcessTrusted(),
        ]))
        appMonitor.start()
        idleMonitor.start()
        systemMonitor.start()
        fileMonitor.start(paths: Config.watchedFolders)
        inputMonitor.start()
        clipboardMonitor.start()
        syncer.start()

        // Pick up Accessibility permission without needing a restart.
        trustTimer = Timer.scheduledTimer(withTimeInterval: 3, repeats: true) { [weak self] _ in
            guard let self else { return }
            let trusted = AXIsProcessTrusted()
            if trusted != self.wasTrusted {
                self.wasTrusted = trusted
                if trusted { self.inputMonitor.installMonitors() }
                self.updateIcon()
            }
        }

        if !AXIsProcessTrusted() { requestAccessibility() }
    }

    func applicationWillTerminate(_ notification: Notification) {
        guard recorder != nil else { return }
        inputMonitor.flush()
        appMonitor.stop()
        fileMonitor.stop()
        recorder.record(AgentEvent(type: "agent_stopped"))
        syncer.flush()
    }

    // MARK: Menu bar

    private func setupStatusItem() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        let menu = NSMenu()
        menu.delegate = self
        statusItem.menu = menu
        updateIcon()
    }

    private func updateIcon() {
        let name = recorder.paused ? "pause.circle" : (AXIsProcessTrusted() ? "record.circle" : "exclamationmark.circle")
        let image = NSImage(systemSymbolName: name, accessibilityDescription: "Activity Logger")
        image?.isTemplate = true
        statusItem.button?.image = image
    }

    func menuNeedsUpdate(_ menu: NSMenu) {
        menu.removeAllItems()
        let today = Calendar.current.startOfDay(for: Date())

        menu.addItem(info("Activity Logger \(Config.agentVersion)", bold: true))
        menu.addItem(info(recorder.paused ? "⏸ Paused" : "● Recording"))
        if let app = appMonitor.currentApp { menu.addItem(info("Now: \(app)")) }
        menu.addItem(info("Events today: \(store.count(since: today))"))
        let pending = store.pendingCount()
        if let err = syncer.lastError {
            menu.addItem(info("Backend offline (\(pending) queued): \(err)"))
        } else {
            menu.addItem(info("Synced to \(Config.apiURL.host ?? "api") · \(pending) pending"))
        }
        menu.addItem(.separator())

        menu.addItem(item(recorder.paused ? "Resume Recording" : "Pause Recording", #selector(togglePause), "p"))
        menu.addItem(item("Open Dashboard", #selector(openDashboard), "d"))
        menu.addItem(item("Show Data Folder", #selector(openDataFolder), ""))
        menu.addItem(.separator())

        if AXIsProcessTrusted() {
            menu.addItem(info("Accessibility: granted ✓"))
        } else {
            menu.addItem(item("Grant Accessibility Access…", #selector(requestAccessibility), ""))
        }
        let login = item("Launch at Login", #selector(toggleLoginItem), "")
        login.state = SMAppService.mainApp.status == .enabled ? .on : .off
        menu.addItem(login)
        menu.addItem(.separator())
        menu.addItem(item("Quit Activity Logger", #selector(NSApplication.terminate(_:)), "q"))
    }

    private func info(_ title: String, bold: Bool = false) -> NSMenuItem {
        let i = NSMenuItem(title: title, action: nil, keyEquivalent: "")
        i.isEnabled = false
        if bold { i.attributedTitle = NSAttributedString(string: title, attributes: [.font: NSFont.boldSystemFont(ofSize: 13)]) }
        return i
    }

    private func item(_ title: String, _ action: Selector, _ key: String) -> NSMenuItem {
        let i = NSMenuItem(title: title, action: action, keyEquivalent: key)
        i.target = action == #selector(NSApplication.terminate(_:)) ? NSApp : self
        return i
    }

    // MARK: Actions

    @objc private func togglePause() {
        if recorder.paused {
            recorder.paused = false
            recorder.record(AgentEvent(type: "recording_resumed"))
            appMonitor.resume("paused")
        } else {
            appMonitor.suspend("paused")
            inputMonitor.flush()
            recorder.record(AgentEvent(type: "recording_paused"))
            recorder.paused = true
        }
        updateIcon()
    }

    @objc private func openDashboard() { NSWorkspace.shared.open(Config.dashboardURL) }

    @objc private func openDataFolder() { NSWorkspace.shared.open(Config.dataDirectory) }

    @objc private func requestAccessibility() {
        let key = kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String
        _ = AXIsProcessTrustedWithOptions([key: true] as CFDictionary)
    }

    @objc private func toggleLoginItem() {
        do {
            if SMAppService.mainApp.status == .enabled {
                try SMAppService.mainApp.unregister()
            } else {
                try SMAppService.mainApp.register()
            }
        } catch {
            NSLog("[ActivityAgent] Login item: %@", error.localizedDescription)
        }
    }
}
