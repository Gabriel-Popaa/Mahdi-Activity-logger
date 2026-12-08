namespace ActivityLogger.Contracts;

/// <summary>Event type names, identical on every platform.</summary>
public static class EventTypes
{
    // Apps & windows
    public const string AppActivated = "app_activated";
    public const string AppLaunched = "app_launched";
    public const string AppTerminated = "app_terminated";
    public const string AppSession = "app_session";
    public const string WindowChanged = "window_changed";

    // Files
    public const string FileCreated = "file_created";
    public const string FileModified = "file_modified";
    public const string FileDeleted = "file_deleted";
    public const string FileRenamed = "file_renamed";

    // Input & clipboard (counts / kinds only, never content)
    public const string InputActivity = "input_activity";
    public const string ClipboardCopy = "clipboard_copy";

    // Presence & system
    public const string IdleStart = "idle_start";
    public const string IdleEnd = "idle_end";
    public const string ScreenLocked = "screen_locked";
    public const string ScreenUnlocked = "screen_unlocked";
    public const string SystemSleep = "system_sleep";
    public const string SystemWake = "system_wake";
    public const string DisplaySleep = "display_sleep";
    public const string DisplayWake = "display_wake";
    public const string SessionInactive = "session_inactive";
    public const string SessionActive = "session_active";

    // Terminal (opt-in shell integration; commands may be redacted)
    public const string TerminalCommand = "terminal_command";

    // Browser (opt-in extension; active tab URL + title)
    public const string BrowserNavigation = "browser_navigation";

    // Editor (opt-in VS Code extension; active file / language / project)
    public const string EditorActivity = "editor_activity";

    // System hardware metrics (periodic sample: cpu/ram/disk/gpu/temp/net)
    public const string SystemMetrics = "system_metrics";

    // Network connection metadata (which host/app; never content)
    public const string NetworkConnection = "network_connection";

    // Agent lifecycle
    public const string AgentStarted = "agent_started";
    public const string AgentStopped = "agent_stopped";
    public const string RecordingPaused = "recording_paused";
    public const string RecordingResumed = "recording_resumed";

    /// <summary>High-frequency telemetry kept out of the main live feed (shown on their own tabs).</summary>
    public static readonly HashSet<string> HighFrequency = new() { SystemMetrics };
}
