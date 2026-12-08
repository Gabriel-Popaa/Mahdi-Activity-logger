using ActivityLogger.Agent.Interop;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent.Monitors;

/// <summary>No keyboard/mouse input for <see cref="AgentConfig.IdleThresholdSeconds"/> → idle.</summary>
public sealed class IdleMonitor(Recorder rec, double thresholdSeconds) : IDisposable
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 5000 };
    private DateTime? _idleSince;

    public event Action<DateTime>? Idle;
    public event Action? Active;

    public void Start()
    {
        _timer.Tick += (_, _) => Check();
        _timer.Start();
    }

    private void Check()
    {
        var idle = Native.IdleTime();
        if (_idleSince is null && idle.TotalSeconds >= thresholdSeconds)
        {
            var start = DateTime.UtcNow - idle;
            _idleSince = start;
            rec.Emit(new AgentEvent(EventTypes.IdleStart)
                { Timestamp = start, Detail = new() { ["thresholdSeconds"] = thresholdSeconds } });
            Idle?.Invoke(start);
        }
        else if (_idleSince is { } since && idle.TotalSeconds < 5)
        {
            _idleSince = null;
            rec.Emit(new AgentEvent(EventTypes.IdleEnd) { DurationMs = (long)(DateTime.UtcNow - since).TotalMilliseconds });
            Active?.Invoke();
        }
    }

    public void Dispose() => _timer.Dispose();
}
