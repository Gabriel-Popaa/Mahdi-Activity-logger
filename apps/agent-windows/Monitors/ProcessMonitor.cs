using System.Diagnostics;
using ActivityLogger.Agent.Interop;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent.Monitors;

/// <summary>
/// App launched / quit, for apps that show a window (not background processes).
/// Polls visible top-level windows every 3s; needs no admin rights (unlike WMI process traces).
/// </summary>
public sealed class ProcessMonitor(Recorder rec) : IDisposable
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 3000 };
    private Dictionary<uint, AppIdentity>? _known;

    public void Start()
    {
        _timer.Tick += (_, _) => Poll();
        Poll();
        _timer.Start();
    }

    private void Poll()
    {
        var current = new Dictionary<uint, AppIdentity>();
        Native.EnumWindows((hwnd, _) =>
        {
            if (!Native.IsWindowVisible(hwnd) || Native.GetWindow(hwnd, Native.GW_OWNER) != IntPtr.Zero) return true;
            if (Native.GetWindowTextLength(hwnd) == 0) return true;
            var (app, pid) = AppIdentity.FromWindow(hwnd);
            if (app is not null && pid != Environment.ProcessId) current.TryAdd(pid, app);
            return true;
        }, IntPtr.Zero);

        if (_known is null) { _known = current; return; } // first pass: baseline only

        foreach (var (pid, app) in current)
            if (!_known.ContainsKey(pid))
                rec.Emit(new AgentEvent(EventTypes.AppLaunched)
                    { App = app.Name, BundleId = app.Exe, Detail = new() { ["pid"] = pid } });

        foreach (var (pid, app) in _known)
        {
            if (current.ContainsKey(pid)) continue;
            if (IsRunning(pid)) { current[pid] = app; continue; } // window hidden (e.g. minimized to tray), still running
            rec.Emit(new AgentEvent(EventTypes.AppTerminated)
                { App = app.Name, BundleId = app.Exe, Detail = new() { ["pid"] = pid } });
        }
        _known = current;
    }

    private static bool IsRunning(uint pid)
    {
        try { using var p = Process.GetProcessById((int)pid); return !p.HasExited; }
        catch { return false; }
    }

    public void Dispose() => _timer.Dispose();
}
