using System.Collections.Concurrent;
using System.Diagnostics;
using ActivityLogger.Agent.Interop;

namespace ActivityLogger.Agent.Monitors;

/// <summary>Friendly app name ("Google Chrome") + executable ("chrome.exe") for a process.</summary>
public sealed record AppIdentity(string Name, string Exe, string? Path)
{
    private static readonly ConcurrentDictionary<string, string> NameByPath = new(StringComparer.OrdinalIgnoreCase);

    public static AppIdentity? FromPid(uint pid)
    {
        if (pid == 0) return null;
        var path = Native.ProcessPath(pid);
        if (path is null)
        {
            try { using var p = Process.GetProcessById((int)pid); return new AppIdentity(p.ProcessName, p.ProcessName + ".exe", null); }
            catch { return null; }
        }
        var exe = System.IO.Path.GetFileName(path);
        var name = NameByPath.GetOrAdd(path, static p =>
        {
            try
            {
                var desc = FileVersionInfo.GetVersionInfo(p).FileDescription;
                if (!string.IsNullOrWhiteSpace(desc)) return desc.Trim();
            }
            catch { /* fall through */ }
            return System.IO.Path.GetFileNameWithoutExtension(p);
        });
        return new AppIdentity(name, exe, path);
    }

    /// <summary>
    /// Resolves the real app behind a window. UWP/Store apps are hosted by ApplicationFrameHost.exe,
    /// so look for a child window that belongs to another process.
    /// </summary>
    public static (AppIdentity? App, uint Pid) FromWindow(IntPtr hwnd)
    {
        Native.GetWindowThreadProcessId(hwnd, out var pid);
        var app = FromPid(pid);
        if (app?.Exe.Equals("ApplicationFrameHost.exe", StringComparison.OrdinalIgnoreCase) == true)
        {
            uint childPid = 0;
            Native.EnumChildWindows(hwnd, (child, _) =>
            {
                Native.GetWindowThreadProcessId(child, out var cp);
                if (cp != pid) { childPid = cp; return false; }
                return true;
            }, IntPtr.Zero);
            if (childPid != 0 && FromPid(childPid) is { } real) return (real, childPid);
        }
        return (app, pid);
    }
}
