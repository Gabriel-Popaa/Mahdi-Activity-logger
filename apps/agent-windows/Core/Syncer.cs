using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Text.Json;
using ActivityLogger.Contracts;

namespace ActivityLogger.Agent;

/// <summary>Uploads unsynced local events to the API in batches. Retries are safe (the API de-duplicates by id).</summary>
public sealed class Syncer : IDisposable
{
    private const int BatchSize = 500;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly EventStore _store;
    private readonly AgentConfig _config;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly System.Threading.Timer _timer;
    private readonly string _deviceId = AgentConfig.DeviceId;
    private int _busy;

    public string? LastError { get; private set; }
    public DateTime? LastSuccess { get; private set; }

    public Syncer(EventStore store, AgentConfig config)
    {
        _store = store;
        _config = config;
        _http.DefaultRequestHeaders.Add("X-Api-Key", config.ApiKey);
        _timer = new System.Threading.Timer(_ => _ = FlushAsync(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
    }

    public async Task FlushAsync()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return;
        try
        {
            while (true)
            {
                var batch = _store.Unsynced(BatchSize);
                if (batch.Count == 0) return;

                var payload = new IngestBatch(
                    _deviceId, Environment.MachineName, Environment.UserName,
                    RuntimeInformation.OSDescription, AgentConfig.Version, batch, Platforms.Windows);

                using var res = await _http.PostAsJsonAsync(new Uri(new Uri(_config.ApiUrl), "api/events"), payload, Json);
                if (!res.IsSuccessStatusCode)
                {
                    LastError = $"HTTP {(int)res.StatusCode}";
                    return;
                }
                _store.MarkSynced(batch.Select(e => e.Id));
                LastError = null;
                LastSuccess = DateTime.Now;
                if (batch.Count < BatchSize) return;
            }
        }
        catch (Exception ex)
        {
            LastError = ex is HttpRequestException or TaskCanceledException ? "API unreachable" : ex.Message;
        }
        finally
        {
            Interlocked.Exchange(ref _busy, 0);
        }
    }

    public void Dispose()
    {
        _timer.Dispose();
        _http.Dispose();
    }
}
