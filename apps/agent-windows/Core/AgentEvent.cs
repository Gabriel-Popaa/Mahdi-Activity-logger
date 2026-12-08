using System.Text.Json;

namespace ActivityLogger.Agent;

/// <summary>One activity record. Never contains typed text or clipboard contents.</summary>
public sealed record AgentEvent(string Type)
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public DateTime Timestamp { get; init; } = DateTime.UtcNow;
    public string? App { get; init; }
    public string? BundleId { get; init; }
    public string? Title { get; init; }
    public string? Path { get; init; }
    public long? DurationMs { get; init; }
    public Dictionary<string, object?>? Detail { get; init; }

    public string? DetailJson => Detail is null ? null : JsonSerializer.Serialize(Detail);
}

/// <summary>Every monitor reports here. Writes to the local SQLite store first. Thread-safe.</summary>
public sealed class Recorder(EventStore store)
{
    public volatile bool Paused;
    public event Action<AgentEvent>? Recorded;

    public void Emit(AgentEvent e)
    {
        if (Paused) return;
        Record(e);
    }

    /// <summary>Records even while paused (pause/resume markers).</summary>
    public void Record(AgentEvent e)
    {
        store.Insert(e);
        Recorded?.Invoke(e);
    }
}
