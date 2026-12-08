using System.Diagnostics;
using System.Text.Json;

namespace ActivityLogger.Agent;

/// <summary>
/// Keeps the local API (which also serves the dashboard) running while the agent runs.
/// By default it starts the API shipped next to the agent: api\ActivityLogger.Api.exe.
/// %LOCALAPPDATA%\ActivityLogger\services.json can override this (custom/dev setups).
/// A service whose health URL already answers (e.g. you run it yourself in dev) is left alone.
/// </summary>
public sealed class LocalServices : IDisposable
{
    public sealed record ServiceSpec(
        string Name, string Command, List<string>? Args, string? WorkingDirectory,
        string? HealthUrl, Dictionary<string, string>? Env);

    private sealed record ServicesFile(List<ServiceSpec> Services);

    private readonly List<ServiceSpec> _specs = [];
    private readonly Dictionary<string, Process> _running = [];
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    private readonly System.Threading.Timer _timer;
    private readonly object _gate = new();
    private bool _disposed;

    public LocalServices(AgentConfig config)
    {
        var file = Path.Combine(AgentConfig.DataDirectory, "services.json");
        var bundledApi = Path.Combine(AppContext.BaseDirectory, "api", "ActivityLogger.Api.exe");
        var apiUri = new Uri(config.ApiUrl);
        if (!File.Exists(file) && File.Exists(bundledApi) && apiUri.IsLoopback)
        {
            _specs.Add(new ServiceSpec("api", bundledApi, [], Path.GetDirectoryName(bundledApi),
                new Uri(apiUri, "api/health").ToString(),
                new Dictionary<string, string>
                {
                    ["ASPNETCORE_ENVIRONMENT"] = "Production",
                    ["DOTNET_NOLOGO"] = "1",
                    ["Urls"] = $"http://localhost:{apiUri.Port}",
                }));
        }
        if (File.Exists(file))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<ServicesFile>(File.ReadAllText(file),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                if (parsed?.Services is { } s) _specs.AddRange(s);
            }
            catch (Exception ex) { Log.Write($"services.json: {ex.Message}"); }
        }
        _timer = new System.Threading.Timer(_ => _ = SuperviseAsync(), null, TimeSpan.Zero, TimeSpan.FromSeconds(15));
    }

    public bool HasServices => _specs.Count > 0;

    private async Task SuperviseAsync()
    {
        foreach (var spec in _specs)
        {
            lock (_gate)
            {
                if (_disposed) return;
                if (_running.TryGetValue(spec.Name, out var p) && !p.HasExited) continue;
            }
            if (await IsHealthyAsync(spec)) continue; // someone else is serving it
            Start(spec);
        }
    }

    private async Task<bool> IsHealthyAsync(ServiceSpec spec)
    {
        if (spec.HealthUrl is null) return false;
        try { using var r = await _http.GetAsync(spec.HealthUrl); return (int)r.StatusCode < 500; }
        catch { return false; }
    }

    private void Start(ServiceSpec spec)
    {
        try
        {
            var psi = new ProcessStartInfo(spec.Command)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = spec.WorkingDirectory ?? Path.GetDirectoryName(spec.Command) ?? "",
            };
            foreach (var a in spec.Args ?? []) psi.ArgumentList.Add(a);
            foreach (var (k, v) in spec.Env ?? []) psi.Environment[k] = v;

            var log = new StreamWriter(Path.Combine(AgentConfig.DataDirectory, "logs", $"{spec.Name}.log"), append: true)
                { AutoFlush = true };
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, e) => { if (e.Data is not null) lock (log) log.WriteLine(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (e.Data is not null) lock (log) log.WriteLine(e.Data); };
            p.Exited += (_, _) => { lock (log) log.Dispose(); };
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            lock (_gate) _running[spec.Name] = p;
            Log.Write($"Started {spec.Name} (pid {p.Id})");
        }
        catch (Exception ex)
        {
            Log.Write($"Could not start {spec.Name}: {ex.Message}");
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer.Dispose();
            foreach (var p in _running.Values)
            {
                try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { /* already gone */ }
                p.Dispose();
            }
            _running.Clear();
        }
        _http.Dispose();
    }
}
