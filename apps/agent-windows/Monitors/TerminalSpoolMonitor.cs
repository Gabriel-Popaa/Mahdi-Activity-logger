using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent.Monitors;

/// <summary>
/// Reads terminal commands the PowerShell integration appends to a spool file (one JSON object per line)
/// and emits <c>terminal_command</c> events. It only reads newly-appended lines (never old history).
/// Opt-in via config.CollectTerminal. Spool line: {"cmd","cwd","exit","durationMs","shell","vscode","ts"}.
/// </summary>
public sealed class TerminalSpoolMonitor(Recorder rec, AgentConfig config) : IDisposable
{
    private readonly string _path = AgentConfig.TerminalSpool;
    private System.Threading.Timer? _timer;
    private long _offset;
    private readonly StringBuilder _buffer = new();

    public void Start()
    {
        try { _offset = File.Exists(_path) ? new FileInfo(_path).Length : 0; } catch { _offset = 0; }
        _timer = new System.Threading.Timer(_ => Poll(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
    }

    private void Poll()
    {
        try
        {
            if (!File.Exists(_path)) return;
            using var fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            if (fs.Length < _offset) { _offset = 0; _buffer.Clear(); } // rotated/truncated
            if (fs.Length <= _offset) return;
            fs.Seek(_offset, SeekOrigin.Begin);
            using var reader = new StreamReader(fs, Encoding.UTF8);
            _buffer.Append(reader.ReadToEnd());
            _offset = fs.Length;

            var text = _buffer.ToString();
            int nl;
            while ((nl = text.IndexOf('\n')) >= 0)
            {
                HandleLine(text[..nl]);
                text = text[(nl + 1)..];
            }
            _buffer.Clear();
            _buffer.Append(text);
            if (_buffer.Length > 1_000_000) _buffer.Clear();
        }
        catch (Exception ex) { Log.Write($"terminal: {ex.Message}"); }
    }

    private void HandleLine(string line)
    {
        line = line.Trim();
        if (line.Length == 0) return;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            var cmd = root.TryGetProperty("cmd", out var c) ? c.GetString() : null;
            if (string.IsNullOrWhiteSpace(cmd)) return;
            if (config.RedactTerminal) cmd = Redaction.Scrub(cmd);

            var detail = new Dictionary<string, object?>();
            if (root.TryGetProperty("exit", out var e) && e.TryGetInt32(out var ex)) detail["exit"] = ex;
            if (root.TryGetProperty("shell", out var sh) && sh.GetString() is { } shell) detail["shell"] = shell;
            if (root.TryGetProperty("vscode", out var vs) && (vs.ValueKind == JsonValueKind.True ||
                (vs.ValueKind == JsonValueKind.Number && vs.GetInt32() == 1))) detail["source"] = "vscode";

            long? durationMs = root.TryGetProperty("durationMs", out var dm) && dm.TryGetInt64(out var ms) ? ms : null;
            var ts = root.TryGetProperty("ts", out var t) && t.TryGetInt64(out var epoch)
                ? DateTimeOffset.FromUnixTimeSeconds(epoch).UtcDateTime : DateTime.UtcNow;

            rec.Emit(new AgentEvent(EventTypes.TerminalCommand)
            {
                Timestamp = ts,
                App = detail.TryGetValue("shell", out var s) ? s as string ?? "shell" : "shell",
                Title = cmd,
                Path = root.TryGetProperty("cwd", out var cw) ? cw.GetString() : null,
                DurationMs = durationMs,
                Detail = detail.Count > 0 ? detail : null,
            });
        }
        catch { /* skip malformed line */ }
    }

    public void Dispose() => _timer?.Dispose();
}

/// <summary>Masks values that look like secrets in a command line, so tokens/passwords are not stored.</summary>
public static partial class Redaction
{
    [GeneratedRegex(@"(?i)(--?(?:password|passwd|pwd|token|secret|api[-_]?key|access[-_]?key|auth)[ =:]+)(\S+)")]
    private static partial Regex Flagged();
    [GeneratedRegex(@"(?i)\b([A-Z0-9_]*(?:TOKEN|SECRET|PASSWORD|APIKEY|API_KEY|ACCESS_KEY|PRIVATE_KEY)[A-Z0-9_]*=)(\S+)")]
    private static partial Regex KeyValue();
    [GeneratedRegex(@"(?i)(bearer )([A-Za-z0-9._\-]{12,})")]
    private static partial Regex Bearer();
    [GeneratedRegex(@"\b(gh[pousr]_[A-Za-z0-9]{10,})")]
    private static partial Regex GitHubToken();
    [GeneratedRegex(@"\b(sk-[A-Za-z0-9]{16,})")]
    private static partial Regex ApiKeyToken();

    public static string Scrub(string s)
    {
        s = Flagged().Replace(s, "$1«redacted»");
        s = KeyValue().Replace(s, "$1«redacted»");
        s = Bearer().Replace(s, "$1«redacted»");
        s = GitHubToken().Replace(s, "«redacted»");
        s = ApiKeyToken().Replace(s, "«redacted»");
        return s;
    }
}
