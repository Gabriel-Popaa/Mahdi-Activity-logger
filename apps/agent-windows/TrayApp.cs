using System.Diagnostics;
using System.Text.Json;
using ActivityLogger.Agent.Monitors;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent;

/// <summary>The tray icon + menu, and the owner of every monitor. Everything here runs on the UI thread.</summary>
public sealed class TrayApp : ApplicationContext
{
    private AgentConfig _config = AgentConfig.Load();
    private readonly EventStore _store;
    private SystemMetricsMonitor? _metrics;
    private TerminalSpoolMonitor? _terminal;
    private NetworkMonitor? _network;
    private System.Threading.Timer? _registerTimer;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };
    private readonly Recorder _recorder;
    private readonly Syncer _syncer;
    private readonly LocalServices? _services;
    private readonly ForegroundMonitor _foreground;
    private readonly ProcessMonitor _processes;
    private readonly IdleMonitor _idle;
    private readonly SystemMonitor _system;
    private readonly FileMonitor _files;
    private readonly InputMonitor _input;
    private readonly ClipboardMonitor _clipboard;
    private readonly NotifyIcon _tray;
    private readonly ContextMenuStrip _menu = new();
    private readonly System.Windows.Forms.Timer _iconTimer = new() { Interval = 5000 };
    private readonly System.Windows.Forms.Timer _stateTimer = new() { Interval = 2000 };
    private readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 6 * 3600 * 1000 };
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(20) };
    private readonly SynchronizationContext _ui;
    private readonly RegisteredWaitHandle _showWait;
    private MainWindow? _window;
    /// <summary>Newer version on GitHub Releases, if the last check found one.</summary>
    private string? _availableUpdate;

    public TrayApp(EventWaitHandle showSignal, bool showWindow)
    {
        var ui = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(ui);
        _ui = ui;

        _store = new EventStore(Path.Combine(AgentConfig.DataDirectory, "agent.db"));
        _recorder = new Recorder(_store);
        _syncer = new Syncer(_store, _config);
        if (_config.ManageLocalServices) _services = new LocalServices(_config);

        _foreground = new ForegroundMonitor(_recorder);
        _processes = new ProcessMonitor(_recorder);
        _idle = new IdleMonitor(_recorder, _config.IdleThresholdSeconds);
        _system = new SystemMonitor(_recorder, ui);
        _files = new FileMonitor(_recorder, () => _foreground.CurrentApp);
        _input = new InputMonitor(_recorder, () => (_foreground.CurrentApp, null));
        _clipboard = new ClipboardMonitor(_recorder);

        _idle.Idle += since => _foreground.Suspend("idle", since);
        _idle.Active += () => _foreground.Resume("idle");
        _system.Changed += (reason, starting) =>
        {
            if (starting) _foreground.Suspend(reason); else _foreground.Resume(reason);
        };

        _recorder.Record(new AgentEvent(EventTypes.AgentStarted)
            { Detail = new() { ["version"] = AgentConfig.Version, ["platform"] = Platforms.Windows } });
        _foreground.Start();
        _processes.Start();
        _idle.Start();
        _system.Start();
        _files.Start(_config.Folders);
        _input.Start();
        _clipboard.Start();
        ApplyDataSourceSettings();
        AgentConfig.SettingsChanged += OnSettingsChanged;
        StartLocalDeviceRegistration();

        _menu.Opening += (_, _) => BuildMenu();
        BuildMenu();
        _tray = new NotifyIcon
        {
            Icon = TrayIcons.Recording,
            Text = "Activity Logger: recording",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => ShowWindow(null);
        _tray.BalloonTipClicked += (_, _) => ShowWindow(_availableUpdate is null ? null : "updates");
        _iconTimer.Tick += (_, _) => UpdateIcon();
        _iconTimer.Start();
        _stateTimer.Tick += (_, _) => _window?.PushState();
        _stateTimer.Start();

        // Another launch of ActivityLogger.exe asks us to show the window.
        _showWait = ThreadPool.RegisterWaitForSingleObject(showSignal,
            (_, _) => _ui.Post(_ => ShowWindow(null), null), null, Timeout.Infinite, executeOnlyOnce: false);

        // Look for a newer release shortly after start, then every 6 hours.
        _updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync();
        _updateTimer.Start();
        _ = Task.Delay(TimeSpan.FromSeconds(60)).ContinueWith(_ => _ui.Post(async _ => await CheckForUpdatesAsync(), null));

        Autostart.Refresh();
        if (showWindow) ShowWindow(null);
        if (!File.Exists(Path.Combine(AgentConfig.DataDirectory, ".welcomed")))
        {
            File.WriteAllText(Path.Combine(AgentConfig.DataDirectory, ".welcomed"), "");
            _tray.ShowBalloonTip(5000, "Activity Logger is recording",
                "It keeps running in the system tray when you close the window. Double-click the tray icon to open it.", ToolTipIcon.Info);
        }

        Application.ApplicationExit += (_, _) => Shutdown();
    }

    private void BuildMenu()
    {
        _menu.Items.Clear();
        Info($"Activity Logger {AgentConfig.Version}", bold: true);
        Info(_recorder.Paused ? "⏸ Paused" : "● Recording");
        if (_foreground.CurrentApp is { } app) Info($"Now: {app}");
        Info($"Events today: {_store.CountSince(DateTime.Today.ToUniversalTime()):N0}");
        var pending = _store.PendingCount();
        Info(_syncer.LastError is { } err
            ? $"API offline ({pending} queued): {err}"
            : $"Synced to {new Uri(_config.ApiUrl).Host} · {pending} pending");
        _menu.Items.Add(new ToolStripSeparator());

        if (_availableUpdate is { } update)
        {
            var u = Item($"⬆ Update available: {update}…", () => ShowWindow("updates"));
            u.Font = new Font(u.Font, FontStyle.Bold);
            _menu.Items.Add(new ToolStripSeparator());
        }
        Item(_recorder.Paused ? "Resume Recording" : "Pause Recording", TogglePause);
        var open = Item("Open Activity Logger", () => ShowWindow(null));
        open.Font = new Font(open.Font, FontStyle.Bold);
        Item("Open in Browser", OpenDashboard);
        Item("Check for Updates…", () => { ShowWindow("updates"); _ = CheckForUpdatesAsync(); });
        Item("Show Data Folder", () => Process.Start("explorer.exe", AgentConfig.DataDirectory));
        _menu.Items.Add(new ToolStripSeparator());

        var autostart = Item("Start with Windows", () => Autostart.Set(!Autostart.IsEnabled));
        autostart.Checked = Autostart.IsEnabled;

        var sources = new ToolStripMenuItem("Data Sources");
        sources.DropDownItems.Add(new ToolStripMenuItem("What to record — stored locally only") { Enabled = false });
        sources.DropDownItems.Add(Check("System stats (CPU, RAM, disk, GPU)", _config.CollectSystemMetrics,
            () => SetFlag("collectSystemMetrics", !_config.CollectSystemMetrics)));
        sources.DropDownItems.Add(Check("Terminal commands (needs shell setup)", _config.CollectTerminal,
            ToggleTerminal));
        sources.DropDownItems.Add(Check("Network connections (which apps/hosts)", _config.CollectNetwork,
            () => SetFlag("collectNetwork", !_config.CollectNetwork)));
        sources.DropDownItems.Add(Check("Browser & VS Code (needs extensions)", _config.CollectExtensions,
            () => SetFlag("collectExtensions", !_config.CollectExtensions)));
        sources.DropDownItems.Add(new ToolStripSeparator());
        sources.DropDownItems.Add(Check("Hide secrets in terminal commands", _config.RedactTerminal,
            () => SetFlag("redactTerminal", !_config.RedactTerminal)));
        sources.DropDownItems.Add(new ToolStripSeparator());
        var installTerm = new ToolStripMenuItem("Install Terminal Integration…");
        installTerm.Click += (_, _) => InstallTerminal();
        sources.DropDownItems.Add(installTerm);
        var extHelp = new ToolStripMenuItem("Get the Browser / VS Code extensions…");
        extHelp.Click += (_, _) => Process.Start(new ProcessStartInfo(
            "https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/tree/main/extensions") { UseShellExecute = true });
        sources.DropDownItems.Add(extHelp);
        _menu.Items.Add(sources);

        _menu.Items.Add(new ToolStripSeparator());
        Item("Quit Activity Logger", () => { _tray.Visible = false; Application.Exit(); });
    }

    private void Info(string text, bool bold = false)
    {
        var i = new ToolStripMenuItem(text) { Enabled = false };
        if (bold) i.Font = new Font(i.Font, FontStyle.Bold);
        _menu.Items.Add(i);
    }

    private ToolStripMenuItem Item(string text, Action onClick)
    {
        var i = new ToolStripMenuItem(text);
        i.Click += (_, _) => onClick();
        _menu.Items.Add(i);
        return i;
    }

    private static ToolStripMenuItem Check(string text, bool @checked, Action onClick)
    {
        var i = new ToolStripMenuItem(text) { Checked = @checked, CheckOnClick = true };
        i.Click += (_, _) => onClick();
        return i;
    }

    // MARK: Data sources

    /// <summary>Starts/stops the optional monitors to match current settings (idempotent).</summary>
    private void ApplyDataSourceSettings()
    {
        _config = AgentConfig.Load();
        if (_config.CollectSystemMetrics && _metrics is null) { _metrics = new SystemMetricsMonitor(_recorder, _config); _metrics.Start(); }
        else if (!_config.CollectSystemMetrics && _metrics is not null) { _metrics.Dispose(); _metrics = null; }

        if (_config.CollectTerminal && _terminal is null) { _terminal = new TerminalSpoolMonitor(_recorder, _config); _terminal.Start(); }
        else if (!_config.CollectTerminal && _terminal is not null) { _terminal.Dispose(); _terminal = null; }

        if (_config.CollectNetwork && _network is null) { _network = new NetworkMonitor(_recorder, _config); _network.Start(); }
        else if (!_config.CollectNetwork && _network is not null) { _network.Dispose(); _network = null; }
    }

    private void OnSettingsChanged()
    {
        if (_menu.InvokeRequired) { _menu.BeginInvoke(ApplyDataSourceSettings); return; }
        ApplyDataSourceSettings();
    }

    /// <summary>Writes one key into agent-settings.json (keeping the others), then re-applies live.</summary>
    private void SetFlag(string key, bool value)
    {
        try
        {
            var path = Path.Combine(AgentConfig.DataDirectory, "agent-settings.json");
            var obj = File.Exists(path)
                ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))?.AsObject() ?? new()
                : new System.Text.Json.Nodes.JsonObject();
            obj[key] = value;
            File.WriteAllText(path, obj.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Write($"settings: {ex.Message}"); }
        AgentConfig.RaiseSettingsChanged();
    }

    private void ToggleTerminal()
    {
        var enabling = !_config.CollectTerminal;
        SetFlag("collectTerminal", enabling);
        if (enabling && !WindowsShellIntegration.IsInstalled) InstallTerminal();
    }

    private void InstallTerminal()
    {
        var (ok, message) = WindowsShellIntegration.Install();
        if (ok && !_config.CollectTerminal) SetFlag("collectTerminal", true);
        MessageBox.Show(message, ok ? "Terminal integration installed" : "Couldn't finish setup",
            MessageBoxButtons.OK, ok ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }

    private void StartLocalDeviceRegistration()
    {
        RegisterLocalDevice();
        _registerTimer = new System.Threading.Timer(_ => RegisterLocalDevice(), null,
            TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(10));
    }

    private async void RegisterLocalDevice()
    {
        try
        {
            var url = _config.ApiUrl.TrimEnd('/') + "/api/local/device";
            var body = new StringContent($"{{\"deviceId\":\"{AgentConfig.DeviceId}\"}}",
                System.Text.Encoding.UTF8, "application/json");
            var resp = await Http.PostAsync(url, body);
            if (resp.IsSuccessStatusCode) { _registerTimer?.Dispose(); _registerTimer = null; }
        }
        catch { /* API not up yet; the timer retries */ }
    }

    private void TogglePause()
    {
        if (_recorder.Paused)
        {
            _recorder.Paused = false;
            _recorder.Record(new AgentEvent(EventTypes.RecordingResumed));
            _foreground.Resume("paused");
        }
        else
        {
            _foreground.Suspend("paused");
            _input.Flush();
            _recorder.Record(new AgentEvent(EventTypes.RecordingPaused));
            _recorder.Paused = true;
        }
        UpdateIcon();
        _window?.PushState();
    }

    private void ShowWindow(string? page)
    {
        if (_window is null || _window.IsDisposed)
            _window = new MainWindow(_config.DashboardUrl, NativeState, OnWindowAction);
        _window.ShowPage(page);
    }

    /// <summary>What the page shows for "this device" (NativeState in apps/web/src/lib/native.ts).</summary>
    private object NativeState() => new Dictionary<string, object?>
    {
        ["platform"] = Platforms.Windows,
        ["agentVersion"] = AgentConfig.Version,
        ["recording"] = !_recorder.Paused,
        ["currentApp"] = _foreground.CurrentApp,
        ["eventsToday"] = _store.CountSince(DateTime.Today.ToUniversalTime()),
        ["pending"] = _store.PendingCount(),
        ["syncError"] = _syncer.LastError,
        ["launchAtLogin"] = Autostart.IsEnabled,
        ["settings"] = DataSourceSettings.Current(),
    };

    private void OnWindowAction(string action, JsonElement msg)
    {
        switch (action)
        {
            case "togglePause": TogglePause(); break;
            case "toggleLaunchAtLogin": Autostart.Set(!Autostart.IsEnabled); break;
            case "showDataFolder": Process.Start("explorer.exe", AgentConfig.DataDirectory); break;
            case "setSetting":
                if (msg.TryGetProperty("key", out var k) && k.GetString() is { } key && msg.TryGetProperty("value", out var v))
                    DataSourceSettings.Set(key, v);
                break;
        }
    }

    /// <summary>Asks the bundled API (which asks GitHub Releases) whether a newer version exists; notifies once per version.</summary>
    private async Task CheckForUpdatesAsync()
    {
        try
        {
            using var doc = JsonDocument.Parse(await _http.GetStringAsync(new Uri(new Uri(_config.ApiUrl), "api/updates")));
            var r = doc.RootElement;
            _availableUpdate = r.TryGetProperty("updateAvailable", out var a) && a.ValueKind == JsonValueKind.True
                ? r.GetProperty("latestVersion").GetString() : null;
            if (_availableUpdate is null) return;

            var marker = Path.Combine(AgentConfig.DataDirectory, ".update-notified");
            if (File.Exists(marker) && File.ReadAllText(marker).Trim() == _availableUpdate) return;
            File.WriteAllText(marker, _availableUpdate);
            _tray.ShowBalloonTip(8000, $"Activity Logger {_availableUpdate} is available",
                "Click to see what's new and download the update.", ToolTipIcon.Info);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException)
        {
            Log.Write($"Update check: {ex.Message}");
        }
    }

    private void UpdateIcon()
    {
        (_tray.Icon, _tray.Text) =
            _recorder.Paused ? (TrayIcons.Paused, "Activity Logger: paused") :
            _syncer.LastError is not null ? (TrayIcons.Warning, "Activity Logger: recording (API offline)") :
            (TrayIcons.Recording, "Activity Logger: recording");
    }

    private void OpenDashboard() =>
        Process.Start(new ProcessStartInfo(_config.DashboardUrl) { UseShellExecute = true });

    private void Shutdown()
    {
        _input.Flush();
        _foreground.Stop();
        _recorder.Record(new AgentEvent(EventTypes.AgentStopped));
        _syncer.FlushAsync().Wait(TimeSpan.FromSeconds(3));

        _showWait.Unregister(null);
        AgentConfig.SettingsChanged -= OnSettingsChanged;
        _registerTimer?.Dispose();
        _metrics?.Dispose();
        _terminal?.Dispose();
        _network?.Dispose();
        _iconTimer.Dispose();
        _stateTimer.Dispose();
        _updateTimer.Dispose();
        _window?.Dispose();
        _http.Dispose();
        _clipboard.Dispose();
        _input.Dispose();
        _files.Dispose();
        _system.Dispose();
        _idle.Dispose();
        _processes.Dispose();
        _foreground.Dispose();
        _syncer.Dispose();
        _services?.Dispose();
        _store.Dispose();
        _tray.Dispose();
    }
}
