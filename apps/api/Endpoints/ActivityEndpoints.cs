using System.Text.Json;
using ActivityLogger.Api.Data;
using ActivityLogger.Contracts;
using ActivityLogger.Api.Hubs;
using ActivityLogger.Api.Models;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace ActivityLogger.Api.Endpoints;

public static class ActivityEndpoints
{
    private const int MaxBatch = 1000;

    public static void MapActivityEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api");

        api.MapGet("/health", () => Results.Ok(new { status = "ok", time = DateTime.UtcNow }));

        api.MapPost("/events", Ingest);
        api.MapGet("/events", Query);
        api.MapGet("/stats", Stats);
        api.MapGet("/devices", async (AppDbContext db) =>
            await db.Devices.OrderByDescending(d => d.LastSeen).ToListAsync());
    }

    private static async Task<IResult> Ingest(
        IngestBatch batch,
        HttpRequest request,
        IConfiguration config,
        AppDbContext db,
        IHubContext<ActivityHub> hub)
    {
        var expectedKey = config["Ingest:ApiKey"];
        if (!string.IsNullOrEmpty(expectedKey) &&
            request.Headers["X-Api-Key"].ToString() != expectedKey)
            return Results.Unauthorized();

        if (string.IsNullOrWhiteSpace(batch.DeviceId))
            return Results.BadRequest(new { error = "deviceId is required" });
        if (batch.Events is null || batch.Events.Count == 0)
            return Results.Ok(new { accepted = 0 });
        if (batch.Events.Count > MaxBatch)
            return Results.BadRequest(new { error = $"max {MaxBatch} events per batch" });

        var now = DateTime.UtcNow;

        var device = await db.Devices.FindAsync(batch.DeviceId);
        if (device is null)
        {
            device = new Device { Id = batch.DeviceId, FirstSeen = now };
            db.Devices.Add(device);
        }
        device.Name = batch.DeviceName;
        device.UserName = batch.UserName;
        device.Platform = batch.Platform ?? device.Platform;
        device.OsVersion = batch.OsVersion;
        device.AgentVersion = batch.AgentVersion;
        device.LastSeen = now;

        // Skip events we already stored (agent retries after network errors).
        var ids = batch.Events.Select(e => e.Id).Distinct().ToList();
        var existing = await db.Events.Where(e => ids.Contains(e.ClientId))
            .Select(e => e.ClientId).ToListAsync();
        var seen = existing.ToHashSet();

        var fresh = new List<ActivityEvent>();
        foreach (var e in batch.Events)
        {
            if (!seen.Add(e.Id) || string.IsNullOrWhiteSpace(e.Type)) continue;
            fresh.Add(new ActivityEvent
            {
                ClientId = e.Id,
                DeviceId = batch.DeviceId,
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
        await hub.Clients.All.SendAsync("device", device);

        return Results.Ok(new { accepted = fresh.Count, duplicates = batch.Events.Count - fresh.Count });
    }

    private static async Task<IResult> Query(
        AppDbContext db,
        DateTime? from, DateTime? to, string? type, string? app, string? deviceId, string? q,
        long? beforeId, int limit = 200)
    {
        limit = Math.Clamp(limit, 1, 1000);
        var query = db.Events.AsNoTracking().AsQueryable();

        if (from is not null) query = query.Where(e => e.Timestamp >= from.Value.ToUniversalTime());
        if (to is not null) query = query.Where(e => e.Timestamp < to.Value.ToUniversalTime());
        if (!string.IsNullOrEmpty(type)) query = query.Where(e => e.Type == type);
        if (!string.IsNullOrEmpty(app)) query = query.Where(e => e.App == app);
        if (!string.IsNullOrEmpty(deviceId)) query = query.Where(e => e.DeviceId == deviceId);
        if (!string.IsNullOrEmpty(q))
            query = query.Where(e =>
                (e.App != null && EF.Functions.Like(e.App, $"%{q}%")) ||
                (e.Title != null && EF.Functions.Like(e.Title, $"%{q}%")) ||
                (e.Path != null && EF.Functions.Like(e.Path, $"%{q}%")));
        if (beforeId is not null) query = query.Where(e => e.Id < beforeId);

        var rows = await query.OrderByDescending(e => e.Timestamp).ThenByDescending(e => e.Id)
            .Take(limit).ToListAsync();
        return Results.Ok(rows.Select(EventDto.From));
    }

    private static async Task<IResult> Stats(AppDbContext db, DateTime? from, DateTime? to, string? deviceId)
    {
        var start = (from ?? DateTime.UtcNow.Date).ToUniversalTime();
        var end = (to ?? DateTime.UtcNow.AddMinutes(1)).ToUniversalTime();

        var range = db.Events.AsNoTracking().Where(e => e.Timestamp >= start && e.Timestamp < end);
        if (!string.IsNullOrEmpty(deviceId)) range = range.Where(e => e.DeviceId == deviceId);

        var byType = await range.GroupBy(e => e.Type)
            .Select(g => new TypeCount(g.Key, g.Count()))
            .ToListAsync();

        var topApps = await range.Where(e => e.Type == EventTypes.AppSession && e.App != null)
            .GroupBy(e => new { e.App, e.BundleId })
            .Select(g => new AppUsage(g.Key.App!, g.Key.BundleId, g.Sum(x => x.DurationMs ?? 0), g.Count()))
            .ToListAsync();

        // Hour bucketing is done in memory: timestamps only, so it stays cheap.
        var stamps = await range.Select(e => e.Timestamp).ToListAsync();
        var byHour = stamps
            .GroupBy(t => DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime().Hour)
            .Select(g => new HourBucket(g.Key, g.Count()))
            .OrderBy(h => h.Hour).ToList();

        return Results.Ok(new StatsDto(
            start, end,
            byType.Sum(t => t.Count),
            byType.OrderByDescending(t => t.Count).ToList(),
            topApps.OrderByDescending(a => a.TotalMs).Take(15).ToList(),
            byHour));
    }
}
