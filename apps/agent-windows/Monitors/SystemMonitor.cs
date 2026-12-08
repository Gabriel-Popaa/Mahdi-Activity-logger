using ActivityLogger.Contracts;
using Microsoft.Win32;

namespace ActivityLogger.Agent.Monitors;

/// <summary>Lock/unlock, sleep/resume, remote/console session switches.</summary>
public sealed class SystemMonitor(Recorder rec, SynchronizationContext ui) : IDisposable
{
    /// <summary>(reason, starting): e.g. ("locked", true) when the workstation locks.</summary>
    public event Action<string, bool>? Changed;

    public void Start()
    {
        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    private void OnSessionSwitch(object? sender, SessionSwitchEventArgs e)
    {
        switch (e.Reason)
        {
            case SessionSwitchReason.SessionLock: Raise(EventTypes.ScreenLocked, "locked", true); break;
            case SessionSwitchReason.SessionUnlock: Raise(EventTypes.ScreenUnlocked, "locked", false); break;
            case SessionSwitchReason.ConsoleDisconnect or SessionSwitchReason.RemoteDisconnect:
                Raise(EventTypes.SessionInactive, "session", true); break;
            case SessionSwitchReason.ConsoleConnect or SessionSwitchReason.RemoteConnect:
                Raise(EventTypes.SessionActive, "session", false); break;
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) Raise(EventTypes.SystemSleep, "asleep", true);
        else if (e.Mode == PowerModes.Resume) Raise(EventTypes.SystemWake, "asleep", false);
    }

    // SystemEvents fire on their own thread; hop to the UI thread like every other monitor.
    private void Raise(string type, string reason, bool starting) => ui.Post(_ =>
    {
        rec.Emit(new AgentEvent(type));
        Changed?.Invoke(reason, starting);
    }, null);

    public void Dispose()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
    }
}
