import AppKit
import WebKit

/// What the native side can do when the page asks (see apps/web/src/lib/native.ts).
struct NativeActions {
    let togglePause: () -> Void
    let toggleLaunchAtLogin: () -> Void
    let grantAccessibility: () -> Void
    let showDataFolder: () -> Void
}

/// Data-source switches shared with the monitors. Changing one posts `settingsChanged`.
enum DataSourceSettings {
    static let settingsChanged = Notification.Name("ActivityLoggerSettingsChanged")

    /// Key → default value. Keep in sync with apps/web/src/components/views/Settings.tsx.
    static let defaults: [String: Any] = [
        "collectSystemMetrics": true,
        "collectTerminal": false,
        "collectNetwork": false,
        "collectExtensions": true,
        "redactTerminal": true,
        "metricsIntervalSeconds": 10,
        "networkIntervalSeconds": 30,
    ]

    static var current: [String: Any] {
        var out: [String: Any] = [:]
        for (key, fallback) in defaults { out[key] = UserDefaults.standard.object(forKey: key) ?? fallback }
        return out
    }

    /// Stores a value from the page, but only for known keys and with the default's type.
    static func set(_ key: String, _ value: Any?) {
        guard let fallback = defaults[key] else { return }
        switch (fallback, value) {
        case (is Bool, let v as Bool): UserDefaults.standard.set(v, forKey: key)
        case (is Int, let v as NSNumber): UserDefaults.standard.set(max(1, v.intValue), forKey: key)
        default: return
        }
        NotificationCenter.default.post(name: settingsChanged, object: nil, userInfo: ["key": key])
    }
}

/// The main window: the shared Activity Logger UI (served by the bundled API) in a WKWebView,
/// with a small bridge so the page can drive the app (pause, launch at login, settings).
final class DashboardWindowController: NSObject, NSWindowDelegate, WKNavigationDelegate, WKUIDelegate {
    private var window: NSWindow?
    private var webView: WKWebView?
    private let actions: NativeActions
    private let state: () -> [String: Any]
    private var retry: DispatchWorkItem?
    private var showingPlaceholder = false

    init(actions: NativeActions, state: @escaping () -> [String: Any]) {
        self.actions = actions
        self.state = state
    }

    var isVisible: Bool { window?.isVisible ?? false }

    /// Shows the window, optionally on a page such as "updates" or "account".
    func show(page: String? = nil) {
        if window == nil { build() }
        if let page { navigate(to: page) }
        NSApp.setActivationPolicy(.regular)   // a Dock icon and ⌘-Tab while the window is open
        NSApp.activate(ignoringOtherApps: true)
        window?.makeKeyAndOrderFront(nil)
    }

    /// Sends the latest app state to the page (it listens for "native-state").
    func pushState() {
        guard let webView, isVisible, !showingPlaceholder,
              let data = try? JSONSerialization.data(withJSONObject: state()),
              let json = String(data: data, encoding: .utf8) else { return }
        webView.evaluateJavaScript("window.dispatchEvent(new CustomEvent('native-state',{detail:\(json)}))")
    }

    // MARK: Setup

    private func build() {
        let config = WKWebViewConfiguration()
        config.userContentController.add(WeakMessageHandler(self), name: "native")
        config.websiteDataStore = .default()

        let web = WKWebView(frame: .zero, configuration: config)
        web.navigationDelegate = self
        web.uiDelegate = self
        web.setValue(false, forKey: "drawsBackground") // no white flash before the page paints
        web.allowsBackForwardNavigationGestures = false
        webView = web

        let w = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 1240, height: 820),
                         styleMask: [.titled, .closable, .miniaturizable, .resizable],
                         backing: .buffered, defer: false)
        w.title = "Activity Logger"
        w.titlebarAppearsTransparent = true
        w.appearance = NSAppearance(named: .darkAqua)
        w.backgroundColor = NSColor(red: 0.07, green: 0.055, blue: 0.045, alpha: 1)
        w.minSize = NSSize(width: 900, height: 600)
        w.contentView = web
        w.isReleasedWhenClosed = false
        w.delegate = self
        w.center()
        w.setFrameAutosaveName("ActivityLoggerMainWindow")
        window = w
        load(page: nil)
    }

    private func load(page: String?) {
        var comps = URLComponents(url: Config.dashboardURL, resolvingAgainstBaseURL: false)!
        comps.fragment = page
        showingPlaceholder = false
        webView?.load(URLRequest(url: comps.url!, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 10))
    }

    private func navigate(to page: String) {
        if showingPlaceholder || webView?.url == nil { load(page: page); return }
        webView?.evaluateJavaScript("window.location.hash = \(Self.jsString(page))")
    }

    /// While the bundled API is still starting, show a branded placeholder and try again.
    private func showStarting() {
        showingPlaceholder = true
        webView?.loadHTMLString("""
            <html><body style="margin:0;height:100vh;display:grid;place-items:center;background:#120e0b;color:#b3a79a;
            font:15px -apple-system,system-ui;text-align:center"><div>
            <div style="width:28px;height:28px;margin:0 auto 14px;border-radius:50%;border:3px solid #ffc94d;
            border-right-color:transparent;animation:s .8s linear infinite"></div>Starting Activity Logger…
            <style>@keyframes s{to{transform:rotate(360deg)}}</style></div></body></html>
            """, baseURL: nil)
        retry?.cancel()
        let work = DispatchWorkItem { [weak self] in self?.load(page: nil) }
        retry = work
        DispatchQueue.main.asyncAfter(deadline: .now() + 1.5, execute: work)
    }

    // MARK: NSWindowDelegate

    func windowWillClose(_ notification: Notification) {
        // Back to a menu bar-only app; recording continues.
        NSApp.setActivationPolicy(.accessory)
    }

    // MARK: WKNavigationDelegate / WKUIDelegate

    func webView(_ webView: WKWebView, didFinish navigation: WKNavigation!) {
        if !showingPlaceholder { pushState() }
    }

    func webView(_ webView: WKWebView, didFailProvisionalNavigation navigation: WKNavigation!, withError error: Error) {
        showStarting()
    }

    func webView(_ webView: WKWebView, decidePolicyFor action: WKNavigationAction,
                 decisionHandler: @escaping (WKNavigationActionPolicy) -> Void) {
        guard let url = action.request.url, url.scheme == "http" || url.scheme == "https" else {
            decisionHandler(.allow) // about:blank, the placeholder page
            return
        }
        // Stay on the dashboard; everything else (Google sign-in, GitHub, downloads) opens in the browser.
        let local = url.host == Config.dashboardURL.host && url.port == Config.dashboardURL.port
        if local && !url.path.hasPrefix("/auth/") {
            decisionHandler(.allow)
        } else {
            NSWorkspace.shared.open(url)
            decisionHandler(.cancel)
        }
    }

    func webView(_ webView: WKWebView, createWebViewWith configuration: WKWebViewConfiguration,
                 for action: WKNavigationAction, windowFeatures: WKWindowFeatures) -> WKWebView? {
        if let url = action.request.url { NSWorkspace.shared.open(url) }
        return nil
    }

    // MARK: Bridge

    fileprivate func handle(_ body: Any) {
        guard let msg = body as? [String: Any], let action = msg["action"] as? String else { return }
        switch action {
        case "getState": break
        case "togglePause": actions.togglePause()
        case "toggleLaunchAtLogin": actions.toggleLaunchAtLogin()
        case "grantAccessibility": actions.grantAccessibility()
        case "showDataFolder": actions.showDataFolder()
        case "setSetting":
            if let key = msg["key"] as? String { DataSourceSettings.set(key, msg["value"]) }
        case "openExternal":
            if let raw = msg["url"] as? String, let url = URL(string: raw), ["http", "https"].contains(url.scheme ?? "") {
                NSWorkspace.shared.open(url)
            }
        default: return
        }
        pushState()
    }

    private static func jsString(_ s: String) -> String {
        let data = try? JSONSerialization.data(withJSONObject: [s])
        let arr = data.flatMap { String(data: $0, encoding: .utf8) } ?? "[\"\"]"
        return String(arr.dropFirst().dropLast())
    }
}

/// WKUserContentController retains its handlers; this breaks the cycle.
private final class WeakMessageHandler: NSObject, WKScriptMessageHandler {
    weak var target: DashboardWindowController?
    init(_ target: DashboardWindowController) { self.target = target }

    func userContentController(_ controller: WKUserContentController, didReceive message: WKScriptMessage) {
        // Only the dashboard itself may drive the app.
        guard let url = message.frameInfo.request.url,
              url.host == Config.dashboardURL.host, url.port == Config.dashboardURL.port else { return }
        target?.handle(message.body)
    }
}
