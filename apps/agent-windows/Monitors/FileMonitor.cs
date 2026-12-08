using ActivityLogger.Contracts;

namespace ActivityLogger.Agent.Monitors;

/// <summary>Created / modified / deleted / renamed files under the watched folders.</summary>
public sealed class FileMonitor(Recorder rec, Func<string?> frontApp) : IDisposable
{
    private static readonly string[] IgnoredSuffixes =
        [".tmp", ".temp", ".crdownload", ".partial", ".part", ".download", ".swp", ".lock", "~"];
    private static readonly HashSet<string> IgnoredNames = new(StringComparer.OrdinalIgnoreCase)
        { "desktop.ini", "Thumbs.db", "~$" };

    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly Dictionary<string, DateTime> _recent = [];
    private readonly object _gate = new();

    public void Start(IEnumerable<string> folders)
    {
        foreach (var folder in folders.Where(Directory.Exists))
        {
            var w = new FileSystemWatcher(folder)
            {
                IncludeSubdirectories = true,
                InternalBufferSize = 64 * 1024,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            };
            w.Created += (_, e) => Report(EventTypes.FileCreated, e.FullPath);
            w.Changed += (_, e) => { if (!Directory.Exists(e.FullPath)) Report(EventTypes.FileModified, e.FullPath); };
            w.Deleted += (_, e) => Report(EventTypes.FileDeleted, e.FullPath);
            w.Renamed += (_, e) => Report(EventTypes.FileRenamed, e.FullPath, e.OldFullPath);
            w.Error += (_, e) => Log.Write($"FileSystemWatcher {folder}: {e.GetException().Message}");
            w.EnableRaisingEvents = true;
            _watchers.Add(w);
        }
    }

    private void Report(string type, string path, string? oldPath = null)
    {
        var name = Path.GetFileName(path);
        if (ShouldIgnore(path, name)) return;

        var now = DateTime.UtcNow;
        lock (_gate)
        {
            foreach (var k in _recent.Where(kv => (now - kv.Value).TotalSeconds > 10).Select(kv => kv.Key).ToList())
                _recent.Remove(k);
            var key = type + path;
            if (_recent.TryGetValue(key, out var last) && (now - last).TotalSeconds < 3) return;
            // A just-created file also fires "changed": don't double-report it.
            if (type == EventTypes.FileModified && _recent.TryGetValue(EventTypes.FileCreated + path, out var c)
                && (now - c).TotalSeconds < 3) return;
            _recent[key] = now;
        }

        var detail = new Dictionary<string, object?>
        {
            ["kind"] = Directory.Exists(path) ? "folder" : "file",
            ["frontApp"] = frontApp() ?? "",
        };
        if (oldPath is not null) detail["oldPath"] = oldPath;
        rec.Emit(new AgentEvent(type) { Title = name, Path = path, Detail = detail });
    }

    private static bool ShouldIgnore(string path, string name)
    {
        if (name.StartsWith('.') || name.StartsWith("~$") || IgnoredNames.Contains(name)) return true;
        if (path.Contains(@"\.") || path.Contains(@"\node_modules\", StringComparison.OrdinalIgnoreCase)) return true;
        return IgnoredSuffixes.Any(s => name.EndsWith(s, StringComparison.OrdinalIgnoreCase));
    }

    public void Dispose()
    {
        foreach (var w in _watchers) w.Dispose();
        _watchers.Clear();
    }
}
