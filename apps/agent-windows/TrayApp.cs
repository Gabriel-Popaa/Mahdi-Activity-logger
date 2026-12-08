using System.Diagnostics;
using ActivityLogger.Agent.Monitors;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent;

/// <summary>The tray icon + menu, and the owner of every monitor. Everything here runs on the UI thread.</summary>
public sealed class TrayApp : ApplicationContext
{
    private readonly AgentConfig _config = AgentConfig.Load();
    private readonly EventStore _store;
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

    public TrayApp()
    {
        var ui = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(ui);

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

        _menu.Opening += (_, _) => BuildMenu();
        BuildMenu();
        _tray = new NotifyIcon
        {
            Icon = TrayIcons.Recording,
            Text = "Activity Logger: recording",
            ContextMenuStrip = _menu,
            Visible = true,
        };
        _tray.DoubleClick += (_, _) => OpenDashboard();
        _iconTimer.Tick += (_, _) => UpdateIcon();
        _iconTimer.Start();

        if (!File.Exists(Path.Combine(AgentConfig.DataDirectory, ".welcomed")))
        {
            File.WriteAllText(Path.Combine(AgentConfig.DataDirectory, ".welcomed"), "");
            _tray.ShowBalloonTip(5000, "Activity Logger is recording",
                "Right-click the tray icon to pause, open the dashboard, or start with Windows.", ToolTipIcon.Info);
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

        Item(_recorder.Paused ? "Resume Recording" : "Pause Recording", TogglePause);
        Item("Open Dashboard", OpenDashboard);
        Item("Show Data Folder", () => Process.Start("explorer.exe", AgentConfig.DataDirectory));
        _menu.Items.Add(new ToolStripSeparator());

        var autostart = Item("Start with Windows", () => Autostart.Set(!Autostart.IsEnabled));
        autostart.Checked = Autostart.IsEnabled;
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

        _iconTimer.Dispose();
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
