using ActivityLogger.Agent.Interop;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent.Monitors;

/// <summary>
/// Foreground app switches (WinEvent hook), how long each app stays in front (<c>app_session</c>),
/// and the foreground window title (polled, emitted once stable for ~2s). Runs on the UI thread.
/// </summary>
public sealed class ForegroundMonitor : IDisposable
{
    private readonly Recorder _rec;
    private readonly Native.WinEventDelegate _hookProc; // keep alive: called from native code
    private readonly System.Windows.Forms.Timer _titleTimer = new() { Interval = 1000 };
    private readonly HashSet<string> _suspendReasons = [];
    private IntPtr _hook;

    private (AppIdentity App, uint Pid, DateTime Start)? _session;
    private uint _currentPid;
    private string? _lastTitle;
    private (string Title, DateTime Since)? _pendingTitle;

    public string? CurrentApp => _session?.App.Name;

    public ForegroundMonitor(Recorder rec)
    {
        _rec = rec;
        _hookProc = (_, _, hwnd, _, _, _, _) => OnForeground(hwnd);
        _titleTimer.Tick += (_, _) => PollTitle();
    }

    public void Start()
    {
        _hook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND, IntPtr.Zero,
            _hookProc, 0, 0, Native.WINEVENT_OUTOFCONTEXT | Native.WINEVENT_SKIPOWNPROCESS);
        var (app, pid) = AppIdentity.FromWindow(Native.GetForegroundWindow());
        if (app is not null) { _currentPid = pid; OpenSession(app, pid, DateTime.UtcNow); }
        _titleTimer.Start();
    }

    /// <summary>Ends the running session (idle, locked, asleep, paused). Resumes when every reason clears.</summary>
    public void Suspend(string reason, DateTime? at = null)
    {
        var wasActive = _suspendReasons.Count == 0;
        _suspendReasons.Add(reason);
        if (wasActive) CloseSession(at ?? DateTime.UtcNow);
    }

    public void Resume(string reason)
    {
        if (!_suspendReasons.Remove(reason) || _suspendReasons.Count > 0) return;
        _lastTitle = null;
        var (app, pid) = AppIdentity.FromWindow(Native.GetForegroundWindow());
        if (app is not null) OpenSession(app, pid, DateTime.UtcNow);
    }

    public void Stop() => CloseSession(DateTime.UtcNow);

    private void OnForeground(IntPtr hwnd)
    {
        var (app, pid) = AppIdentity.FromWindow(hwnd);
        if (app is null || pid == _currentPid) return; // focus moved between windows of the same app
        _currentPid = pid;
        var now = DateTime.UtcNow;
        CloseSession(now);
        _rec.Emit(new AgentEvent(EventTypes.AppActivated) { Timestamp = now, App = app.Name, BundleId = app.Exe });
        _lastTitle = null;
        _pendingTitle = null;
        OpenSession(app, pid, now);
        PollTitle();
    }

    private void OpenSession(AppIdentity app, uint pid, DateTime at)
    {
        if (_suspendReasons.Count > 0) return;
        _session = (app, pid, at);
    }

    private void CloseSession(DateTime end)
    {
        if (_session is not { } s) return;
        _session = null;
        var ms = (long)(end - s.Start).TotalMilliseconds;
        if (ms < 1000) return;
        _rec.Emit(new AgentEvent(EventTypes.AppSession)
        {
            Timestamp = s.Start, App = s.App.Name, BundleId = s.App.Exe, DurationMs = ms,
            Detail = new() { ["end"] = end.ToString("O") },
        });
    }

    private void PollTitle()
    {
        if (_suspendReasons.Count > 0) return;
        var hwnd = Native.GetForegroundWindow();
        var (app, _) = AppIdentity.FromWindow(hwnd);
        if (app is null || AgentConfig.TitleExcludedExes.Contains(app.Exe)) return;

        var title = Native.WindowTitle(hwnd);
        if (string.IsNullOrWhiteSpace(title) || title == _lastTitle) { _pendingTitle = null; return; }

        var now = DateTime.UtcNow;
        if (_pendingTitle is { } p && p.Title == title)
        {
            if ((now - p.Since).TotalSeconds >= 2)
            {
                _lastTitle = title;
                _pendingTitle = null;
                _rec.Emit(new AgentEvent(EventTypes.WindowChanged)
                    { Timestamp = p.Since, App = app.Name, BundleId = app.Exe, Title = title });
            }
        }
        else _pendingTitle = (title, now);
    }

    public void Dispose()
    {
        _titleTimer.Dispose();
        if (_hook != IntPtr.Zero) Native.UnhookWinEvent(_hook);
    }
}
