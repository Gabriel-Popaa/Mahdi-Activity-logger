using System.Text.Json;

namespace ActivityLogger.Api.Models;

public record IngestBatch(
    string DeviceId,
    string DeviceName,
    string UserName,
    string? OsVersion,
    string? AgentVersion,
    List<IngestEvent> Events);

public record IngestEvent(
    Guid Id,
    string Type,
    DateTime Timestamp,
    string? App,
    string? BundleId,
    string? Title,
    string? Path,
    long? DurationMs,
    JsonElement? Detail);

public record EventDto(
    long Id,
    Guid ClientId,
    string DeviceId,
    string Type,
    DateTime Timestamp,
    string? App,
    string? BundleId,
    string? Title,
    string? Path,
    long? DurationMs,
    JsonElement? Detail)
{
    public static EventDto From(ActivityEvent e) => new(
        e.Id, e.ClientId, e.DeviceId, e.Type,
        DateTime.SpecifyKind(e.Timestamp, DateTimeKind.Utc),
        e.App, e.BundleId, e.Title, e.Path, e.DurationMs,
        string.IsNullOrEmpty(e.Detail) ? null : JsonSerializer.Deserialize<JsonElement>(e.Detail));
}

public record AppUsage(string App, string? BundleId, long TotalMs, int Sessions);
public record TypeCount(string Type, int Count);
public record HourBucket(int Hour, int Count);

public record StatsDto(
    DateTime From,
    DateTime To,
    int TotalEvents,
    List<TypeCount> ByType,
    List<AppUsage> TopApps,
    List<HourBucket> ByHour);
