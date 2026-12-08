using System.Text.Json;

namespace ActivityLogger.Agent;

/// <summary>
/// Settings from %LOCALAPPDATA%\ActivityLogger\agent-settings.json (all optional),
/// with ACTIVITY_API_URL / ACTIVITY_API_KEY environment overrides.
/// </summary>
public sealed class AgentConfig
{
    public static readonly string Version =
        typeof(AgentConfig).Assembly.GetName().Version?.ToString(3) ?? "dev";

    public string ApiUrl { get; init; } = "http://localhost:5080";
    public string ApiKey { get; init; } = "local-dev-key";
    /// <summary>The bundled API serves the dashboard.</summary>
    public string DashboardUrl { get; init; } = "http://localhost:5080";
    public double IdleThresholdSeconds { get; init; } = 120;
    public List<string>? WatchedFolders { get; init; }
    /// <summary>Start and keep alive the local API (bundled next to the agent, or as listed in services.json).</summary>
    public bool ManageLocalServices { get; init; } = true;

    // Optional data sources. System stats on by default (no privacy concern); the rest opt-in.
    public bool CollectSystemMetrics { get; init; } = true;
    public bool CollectTerminal { get; init; }
    public bool CollectNetwork { get; init; }
    public bool CollectExtensions { get; init; } = true;
    public bool RedactTerminal { get; init; } = true;
    public double MetricsIntervalSeconds { get; init; } = 10;
    public double NetworkIntervalSeconds { get; init; } = 30;

    public static string TerminalSpool => Path.Combine(DataDirectory, "terminal-spool.jsonl");

    /// <summary>Raised when settings are changed from the app's UI, so monitors re-apply without a restart.</summary>
    public static event Action? SettingsChanged;
    public static void RaiseSettingsChanged() => SettingsChanged?.Invoke();
    /// <summary>Alias kept so the shared-UI session's DataSourceSettings can trigger live re-apply too.</summary>
    public static void NotifySettingsChanged() => SettingsChanged?.Invoke();

    public static string DataDirectory { get; } = CreateDataDirectory();

    public IReadOnlyList<string> Folders => WatchedFolders is { Count: > 0 } f ? f :
    [
        Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
    ];

    /// <summary>Executables whose window titles are never recorded.</summary>
    public static readonly HashSet<string> TitleExcludedExes = new(StringComparer.OrdinalIgnoreCase)
    {
        "KeePass.exe", "KeePassXC.exe", "1Password.exe", "Bitwarden.exe", "CredentialUIBroker.exe", "LockApp.exe",
    };

    public static AgentConfig Load()
    {
        var path = Path.Combine(DataDirectory, "agent-settings.json");
        AgentConfig cfg = new();
        if (File.Exists(path))
        {
            try
            {
                cfg = JsonSerializer.Deserialize<AgentConfig>(File.ReadAllText(path),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip }) ?? cfg;
            }
            catch (Exception ex) { Log.Write($"Ignoring invalid {path}: {ex.Message}"); }
        }
        return new AgentConfig
        {
            ApiUrl = Environment.GetEnvironmentVariable("ACTIVITY_API_URL") ?? cfg.ApiUrl,
            ApiKey = Environment.GetEnvironmentVariable("ACTIVITY_API_KEY") ?? cfg.ApiKey,
            DashboardUrl = cfg.DashboardUrl,
            IdleThresholdSeconds = cfg.IdleThresholdSeconds > 0 ? cfg.IdleThresholdSeconds : 120,
            WatchedFolders = cfg.WatchedFolders,
            ManageLocalServices = cfg.ManageLocalServices,
            CollectSystemMetrics = cfg.CollectSystemMetrics,
            CollectTerminal = cfg.CollectTerminal,
            CollectNetwork = cfg.CollectNetwork,
            CollectExtensions = cfg.CollectExtensions,
            RedactTerminal = cfg.RedactTerminal,
            MetricsIntervalSeconds = cfg.MetricsIntervalSeconds > 0 ? cfg.MetricsIntervalSeconds : 10,
            NetworkIntervalSeconds = cfg.NetworkIntervalSeconds > 0 ? cfg.NetworkIntervalSeconds : 30,
        };
    }

    public static string DeviceId
    {
        get
        {
            var file = Path.Combine(DataDirectory, "device-id");
            if (File.Exists(file)) return File.ReadAllText(file).Trim();
            var id = Guid.NewGuid().ToString().ToUpperInvariant();
            File.WriteAllText(file, id);
            return id;
        }
    }

    private static string CreateDataDirectory()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ActivityLogger");
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(Path.Combine(dir, "logs"));
        return dir;
    }
}

internal static class Log
{
    private static readonly object Gate = new();
    private static readonly string File_ = Path.Combine(AgentConfig.DataDirectory, "logs", "agent.log");

    public static void Write(string message)
    {
        lock (Gate)
        {
            try { File.AppendAllText(File_, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}"); }
            catch { /* logging must never crash the agent */ }
        }
    }
}
