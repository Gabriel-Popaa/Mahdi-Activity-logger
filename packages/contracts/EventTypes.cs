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

    // Agent lifecycle
    public const string AgentStarted = "agent_started";
    public const string AgentStopped = "agent_stopped";
    public const string RecordingPaused = "recording_paused";
    public const string RecordingResumed = "recording_resumed";
}
