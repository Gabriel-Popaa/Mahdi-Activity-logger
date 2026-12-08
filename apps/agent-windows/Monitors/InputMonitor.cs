using ActivityLogger.Agent.Interop;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent.Monitors;

/// <summary>
/// Counts keystrokes, clicks and scrolls per minute with low-level hooks.
/// The hook callbacks only increment counters: no key codes, characters or positions are read or stored.
/// </summary>
public sealed class InputMonitor(Recorder rec, Func<(string? Name, string? Exe)> frontApp) : IDisposable
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 60_000 };
    private Native.LowLevelProc? _keyProc, _mouseProc; // keep alive: called from native code
    private IntPtr _keyHook, _mouseHook;
    private int _keys, _clicks, _scrolls;
    private DateTime _windowStart = DateTime.UtcNow;

    public void Start()
    {
        _keyProc = (code, wParam, lParam) =>
        {
            if (code >= 0 && (wParam == Native.WM_KEYDOWN || wParam == Native.WM_SYSKEYDOWN)) _keys++;
            return Native.CallNextHookEx(_keyHook, code, wParam, lParam);
        };
        _mouseProc = (code, wParam, lParam) =>
        {
            if (code >= 0)
            {
                var msg = (int)wParam;
                if (msg is Native.WM_LBUTTONDOWN or Native.WM_RBUTTONDOWN or Native.WM_MBUTTONDOWN or Native.WM_XBUTTONDOWN) _clicks++;
                else if (msg is Native.WM_MOUSEWHEEL or Native.WM_MOUSEHWHEEL) _scrolls++;
            }
            return Native.CallNextHookEx(_mouseHook, code, wParam, lParam);
        };
        var module = Native.GetModuleHandle(null);
        _keyHook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, _keyProc, module, 0);
        _mouseHook = Native.SetWindowsHookEx(Native.WH_MOUSE_LL, _mouseProc, module, 0);
        if (_keyHook == IntPtr.Zero || _mouseHook == IntPtr.Zero) Log.Write("Input hooks unavailable; input counts disabled.");

        _timer.Tick += (_, _) => Flush();
        _timer.Start();
    }

    public void Flush()
    {
        var now = DateTime.UtcNow;
        var (keys, clicks, scrolls) = (_keys, _clicks, _scrolls);
        var start = _windowStart;
        _keys = _clicks = _scrolls = 0;
        _windowStart = now;
        if (keys + clicks + scrolls == 0) return;

        var (name, exe) = frontApp();
        rec.Emit(new AgentEvent(EventTypes.InputActivity)
        {
            Timestamp = start, App = name, BundleId = exe,
            DurationMs = (long)(now - start).TotalMilliseconds,
            Detail = new() { ["keys"] = keys, ["clicks"] = clicks, ["scrolls"] = scrolls },
        });
    }

    public void Dispose()
    {
        _timer.Dispose();
        if (_keyHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_keyHook);
        if (_mouseHook != IntPtr.Zero) Native.UnhookWindowsHookEx(_mouseHook);
    }
}
