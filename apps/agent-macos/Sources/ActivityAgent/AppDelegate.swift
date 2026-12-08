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
    private var metricsMonitor: SystemMetricsMonitor!
    private var terminalMonitor: TerminalSpoolMonitor!
    private var networkMonitor: NetworkMonitor!
    private var metricsRunning = false, terminalRunning = false, networkRunning = false
    private var registerTimer: Timer?
    private var trustTimer: Timer?
    private let apiSupervisor = ApiSupervisor()
    private var wasTrusted = AXIsProcessTrusted()
    private var mainWindow: DashboardWindowController!
    private var refreshTimer: Timer?
    private var updateTimer: Timer?
    /// Newer version on GitHub Releases, if the last check found one.
    private var availableUpdate: String?

    /// True when macOS started us at login (then we stay quietly in the menu bar).
    private var launchedAsLoginItem: Bool {
        guard let event = NSAppleEventManager.shared().currentAppleEvent else { return false }
        return event.eventID == kAEOpenApplication &&
            event.paramDescriptor(forKeyword: keyAEPropData)?.enumCodeValue == keyAELaunchedAsLogInItem
    }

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
        metricsMonitor = SystemMetricsMonitor(recorder: recorder)
        terminalMonitor = TerminalSpoolMonitor(recorder: recorder)
        networkMonitor = NetworkMonitor(recorder: recorder)

        idleMonitor.onIdle = { [weak self] since in self?.appMonitor.suspend("idle", at: since) }
        idleMonitor.onActive = { [weak self] in self?.appMonitor.resume("idle") }
        systemMonitor.onChange = { [weak self] reason, starting in
            if starting { self?.appMonitor.suspend(reason) } else { self?.appMonitor.resume(reason) }
        }

        setupStatusItem()
        apiSupervisor.start()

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
        applyDataSourceSettings()
        syncer.start()
        startLocalDeviceRegistration()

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

        mainWindow = DashboardWindowController(actions: NativeActions(
            togglePause: { [weak self] in self?.togglePause() },
            toggleLaunchAtLogin: { [weak self] in self?.toggleLoginItem() },
            grantAccessibility: { [weak self] in self?.requestAccessibility() },
            showDataFolder: { [weak self] in self?.openDataFolder() }),
            state: { [weak self] in self?.nativeState() ?? [:] })
        refreshTimer = Timer.scheduledTimer(withTimeInterval: 2, repeats: true) { [weak self] _ in
            self?.mainWindow.pushState()
        }
        // Look for a newer release shortly after launch, then every 6 hours.
        DispatchQueue.main.asyncAfter(deadline: .now() + 60) { [weak self] in self?.checkForUpdates() }
        updateTimer = Timer.scheduledTimer(withTimeInterval: 6 * 3600, repeats: true) { [weak self] _ in
            self?.checkForUpdates()
        }

        // Apply data-source toggles live when changed from the app's settings UI.
        NotificationCenter.default.addObserver(forName: Self.settingsChanged, object: nil, queue: .main) { [weak self] _ in
            self?.applyDataSourceSettings()
            self?.mainWindow?.pushState()
        }

        let atLogin = launchedAsLoginItem
        if !atLogin { showMainWindow() }
        if !AXIsProcessTrusted() && !atLogin { requestAccessibility() }
    }

    static let settingsChanged = Notification.Name("ActivityLoggerSettingsChanged")

    /// Starts/stops the optional monitors to match the current settings (idempotent).
    private func applyDataSourceSettings() {
        if Config.collectSystemMetrics != metricsRunning {
            metricsRunning = Config.collectSystemMetrics
            metricsRunning ? metricsMonitor.start() : metricsMonitor.stop()
        }
        if Config.collectTerminal != terminalRunning {
            terminalRunning = Config.collectTerminal
            terminalRunning ? terminalMonitor.start() : terminalMonitor.stop()
        }
        if Config.collectNetwork != networkRunning {
            networkRunning = Config.collectNetwork
            networkRunning ? networkMonitor.start() : networkMonitor.stop()
        }
    }

    /// Tells the local API which device is "this machine", so the browser/VS Code extensions
    /// (which cannot know a device id) attribute their events correctly. Retries until the API is up.
    private func startLocalDeviceRegistration() {
        registerLocalDevice(nil)
        registerTimer = Timer.scheduledTimer(withTimeInterval: 10, repeats: true) { [weak self] t in
            self?.registerLocalDevice(t)
        }
    }

    private func registerLocalDevice(_ timer: Timer?) {
        var req = URLRequest(url: Config.apiURL.appendingPathComponent("api/local/device"))
        req.httpMethod = "POST"
        req.timeoutInterval = 5
        req.setValue("application/json", forHTTPHeaderField: "Content-Type")
        req.httpBody = try? JSONSerialization.data(withJSONObject: ["deviceId": Config.deviceId])
        URLSession.shared.dataTask(with: req) { _, resp, _ in
            if (resp as? HTTPURLResponse)?.statusCode == 200 {
                DispatchQueue.main.async { timer?.invalidate(); self.registerTimer = nil }
            }
        }.resume()
    }

    /// Opening the app again (Finder, Spotlight, Launchpad, Dock) while it runs shows the main window.
    /// The menu bar icon can be hidden (e.g. behind the notch), so the app must stay reachable without it.
    func applicationShouldHandleReopen(_ sender: NSApplication, hasVisibleWindows flag: Bool) -> Bool {
        showMainWindow()
        return true
    }

    private func showMainWindow(page: String? = nil) {
        mainWindow.show(page: page)
    }

    /// What the page shows for "this device" (NativeState in apps/web/src/lib/native.ts).
    private func nativeState() -> [String: Any] {
        var s: [String: Any] = [
            "platform": "macos",
            "agentVersion": Config.agentVersion,
            "recording": !recorder.paused,
            "eventsToday": store.count(since: Calendar.current.startOfDay(for: Date())),
            "pending": store.pendingCount(),
            "accessibility": AXIsProcessTrusted(),
            "launchAtLogin": SMAppService.mainApp.status == .enabled,
            "settings": DataSourceSettings.current,
        ]
        if let app = appMonitor.currentApp { s["currentApp"] = app }
        if let err = syncer.lastError { s["syncError"] = err }
        return s
    }

    /// Asks the bundled API (which asks GitHub Releases) whether a newer version exists.
    private func checkForUpdates() {
        var req = URLRequest(url: Config.apiURL.appendingPathComponent("api/updates"))
        req.timeoutInterval = 15
        URLSession.shared.dataTask(with: req) { [weak self] data, _, _ in
            guard let data, let obj = try? JSONSerialization.jsonObject(with: data) as? [String: Any] else { return }
            let latest = (obj["updateAvailable"] as? Bool == true) ? obj["latestVersion"] as? String : nil
            DispatchQueue.main.async { self?.availableUpdate = latest }
        }.resume()
    }

    func applicationWillTerminate(_ notification: Notification) {
        guard recorder != nil else { return }
        inputMonitor.flush()
        appMonitor.stop()
        fileMonitor.stop()
        recorder.record(AgentEvent(type: "agent_stopped"))
        syncer.flush()
        metricsMonitor?.stop()
        terminalMonitor?.stop()
        networkMonitor?.stop()
        registerTimer?.invalidate()
        apiSupervisor.stop()
    }

    // MARK: Menu bar

    private func setupStatusItem() {
        statusItem = NSStatusBar.system.statusItem(withLength: NSStatusItem.squareLength)
        statusItem.autosaveName = "ActivityLoggerStatusItem"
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

        if let version = availableUpdate {
            menu.addItem(item("⬆ Update Available: \(version)…", #selector(showUpdates), ""))
            menu.addItem(.separator())
        }
        menu.addItem(item(recorder.paused ? "Resume Recording" : "Pause Recording", #selector(togglePause), "p"))
        menu.addItem(item("Open Activity Logger", #selector(showMainWindowAction), "o"))
        menu.addItem(item("Open in Browser", #selector(openDashboard), "d"))
        menu.addItem(item("Check for Updates…", #selector(showUpdates), "u"))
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
        let sources = NSMenu()
        sources.addItem(info("What to record — stored locally only", bold: true))
        sources.addItem(toggle("System stats (CPU, RAM, disk, network)", Config.collectSystemMetrics, #selector(toggleMetrics)))
        sources.addItem(toggle("Terminal commands (needs shell setup)", Config.collectTerminal, #selector(toggleTerminal)))
        sources.addItem(toggle("Network connections (which apps/hosts)", Config.collectNetwork, #selector(toggleNetwork)))
        sources.addItem(toggle("Browser & VS Code (needs extensions)", Config.collectExtensions, #selector(toggleExtensions)))
        sources.addItem(.separator())
        sources.addItem(toggle("Hide secrets in terminal commands", Config.redactTerminal, #selector(toggleRedact)))
        sources.addItem(.separator())
        sources.addItem(item("Install Terminal Integration…", #selector(installTerminalIntegration), ""))
        sources.addItem(item("Get the Browser / VS Code extensions…", #selector(openExtensionsHelp), ""))
        let sourcesItem = NSMenuItem(title: "Data Sources", action: nil, keyEquivalent: "")
        sourcesItem.submenu = sources
        menu.addItem(sourcesItem)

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

    private func toggle(_ title: String, _ on: Bool, _ action: Selector) -> NSMenuItem {
        let i = NSMenuItem(title: title, action: action, keyEquivalent: "")
        i.target = self
        i.state = on ? .on : .off
        return i
    }

    private func setFlag(_ key: String, _ value: Bool) {
        UserDefaults.standard.set(value, forKey: key)
        applyDataSourceSettings()
        NotificationCenter.default.post(name: Self.settingsChanged, object: nil)
        mainWindow?.pushState()
    }

    @objc private func toggleMetrics() { setFlag("collectSystemMetrics", !Config.collectSystemMetrics) }
    @objc private func toggleNetwork() { setFlag("collectNetwork", !Config.collectNetwork) }
    @objc private func toggleExtensions() {
        setFlag("collectExtensions", !Config.collectExtensions)
        if Config.collectExtensions { openExtensionsHelp() }
    }
    @objc private func toggleRedact() { setFlag("redactTerminal", !Config.redactTerminal) }
    @objc private func toggleTerminal() {
        let newValue = !Config.collectTerminal
        setFlag("collectTerminal", newValue)
        if newValue && !ShellIntegration.isInstalled { installTerminalIntegration() }
    }

    @objc private func installTerminalIntegration() {
        let result = ShellIntegration.install()
        if !Config.collectTerminal { setFlag("collectTerminal", true) }
        let alert = NSAlert()
        alert.messageText = result.ok ? "Terminal integration installed" : "Couldn't finish setup"
        alert.informativeText = result.message
        alert.addButton(withTitle: "OK")
        if result.ok { alert.addButton(withTitle: "Remove") }
        NSApp.activate(ignoringOtherApps: true)
        if alert.runModal() == .alertSecondButtonReturn { _ = ShellIntegration.uninstall() }
    }

    @objc private func openExtensionsHelp() {
        NSWorkspace.shared.open(URL(string: "https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/tree/main/extensions")!)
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
        mainWindow?.pushState()
    }

    @objc private func showMainWindowAction() { showMainWindow() }

    @objc private func showUpdates() {
        showMainWindow(page: "updates")
        checkForUpdates()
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
        mainWindow?.pushState()
    }
}
