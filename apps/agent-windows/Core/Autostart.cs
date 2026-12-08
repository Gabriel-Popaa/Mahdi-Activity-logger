using Microsoft.Win32;

namespace ActivityLogger.Agent;

/// <summary>
/// "Start with Windows" via HKCU\Software\Microsoft\Windows\CurrentVersion\Run (no admin needed).
/// Started that way, the agent stays in the tray (<see cref="BackgroundArg"/>); started by you, it opens its window.
/// </summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "ActivityLogger";
    public const string BackgroundArg = "--background";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is string;
        }
    }

    /// <summary>Rewrites an existing entry (older versions didn't pass <see cref="BackgroundArg"/>, or the app moved).</summary>
    public static void Refresh()
    {
        try { if (IsEnabled) Set(true); }
        catch (Exception ex) { Log.Write($"Autostart refresh: {ex.Message}"); }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(Name, $"\"{Environment.ProcessPath}\" {BackgroundArg}");
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
