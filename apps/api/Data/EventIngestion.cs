using System.Text.Json;
using ActivityLogger.Api.Hubs;
using ActivityLogger.Api.Models;
using ActivityLogger.Contracts;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ActivityLogger.Api.Data;

/// <summary>Shared event-insertion used by both the agent batch endpoint and the local-source endpoints.</summary>
public static class EventIngestion
{
    /// <summary>Inserts events (skipping ids already stored) and pushes the new ones to live dashboards.</summary>
    public static async Task<(int accepted, int duplicates)> InsertAsync(
        AppDbContext db, IHubContext<ActivityHub> hub, string deviceId, IReadOnlyList<IngestEvent> events)
    {
        var now = DateTime.UtcNow;

        var ids = events.Select(e => e.Id).Distinct().ToList();
        var existing = await db.Events.Where(e => ids.Contains(e.ClientId))
            .Select(e => e.ClientId).ToListAsync();
        var seen = existing.ToHashSet();

        var fresh = new List<ActivityEvent>();
        foreach (var e in events)
        {
            if (!seen.Add(e.Id) || string.IsNullOrWhiteSpace(e.Type)) continue;
            fresh.Add(new ActivityEvent
            {
                ClientId = e.Id,
                DeviceId = deviceId,
                Type = e.Type,
                Timestamp = e.Timestamp.ToUniversalTime(),
                App = e.App,
                BundleId = e.BundleId,
                Title = e.Title,
                Path = e.Path,
                DurationMs = e.DurationMs,
                Detail = e.Detail is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } d
                    ? d.GetRawText() : null,
                ReceivedAt = now,
            });
        }

        db.Events.AddRange(fresh);
        await db.SaveChangesAsync();

        if (fresh.Count > 0)
            await hub.Clients.All.SendAsync("events", fresh.OrderBy(e => e.Timestamp).Select(EventDto.From));

        return (fresh.Count, events.Count - fresh.Count);
    }
}
